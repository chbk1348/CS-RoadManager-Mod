using System;
using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Roads;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Traffic
{
    /// <summary>소통 상태. None = 차가 적어 알 수 없음(자료 부족).</summary>
    internal enum Flow : byte { None, Good, Slow, Jam }

    /// <summary>이어진 막힌 구간 하나.</summary>
    internal sealed class Queue
    {
        public string Name;
        public Flow Flow;
        /// <summary>길이(m) · 평균 속도(km/h) · 가운데 자리.</summary>
        public float Length, Speed;
        public Vector3 At;
        /// <summary>지나는 버스 노선 수(대중교통 모드가 있을 때).</summary>
        public int Buses;
    }

    /// <summary>노선 하나의 상태별 길이(m).</summary>
    internal struct LineFlow { public Line Line; public float Total, Slow, Jam; }

    /// <summary>
    /// 잰 값으로 소통 상태를 정리함: 구간 · 방향마다 상태, 막히는 길 순위, 노선별 소통. 지도 색은 Layer. 상황판이 열린 동안 몇 초마다, 프레임에 나눠서.
    /// </summary>
    internal static class Flows
    {
        /// <summary>
        /// 제 속도의 60% 위 = 원활, 30% 아래 = 정체. 느리다고 보려면 차가 이만큼은 있어야 함(차로 1km 에 몇 대):
        /// 신호 앞에 한두 대 선 것을 정체로 보지 않게. 처음 값이라 게임에서 보고 맞출 것.
        /// </summary>
        const float GoodAt = 0.6f, JamAt = 0.3f, SlowCars = 12f, JamCars = 25f;
        /// <summary>순위에 넣는 가장 짧은 길이(m) · 다시 정리하는 시간(초) · 프레임마다 보는 구간 수.</summary>
        const float Shortest = 100f, Again = 3f;
        const int Slice = 2048, Top = 8;

        /// <summary>칸마다 Flow + 차가 다니는 방향이면 Has.</summary>
        static byte[] state, next;
        const byte Has = 4;
        static readonly List<int> bad = new();
        static int at = -1;
        static float doneAt = -100f, road, jam;

        internal static bool Ready { get; private set; }
        /// <summary>정리를 마칠 때마다 1씩 늚(0 = 아직).</summary>
        internal static int Stamp { get; private set; }
        internal static Flow State(int slot) => (Flow)(state[slot] & 3);
        internal static bool Runs(int slot) => (state[slot] & Has) != 0;
        internal static Queue[] Queues = new Queue[0];
        internal static LineFlow[] ByLine = new LineFlow[0];
        /// <summary>정체 구간 길이(m, 방향마다 셈)와 전체 도로에서 차지하는 몫.</summary>
        internal static float JamLength, JamShare;

        /// <summary>상황판을 닫음: 정리하던 것은 버림(다시 열 때 그 사이 없앤 도로가 섞이지 않게).</summary>
        internal static void Pause()
        {
            Layer.Free();
            at = -1;
        }

        internal static void Clear()
        {
            state = next = null;
            bad.Clear();
            Layer.Free();
            at = -1;
            doneAt = -100f;
            Ready = false;
            Queues = new Queue[0];
            ByLine = new LineFlow[0];
            JamLength = JamShare = 0f;
        }

        /// <summary>늘 있는 차 수 · 제 속도에 견준 값 · 차로 길이(km, 차로 수를 곱함)로 상태를 정함.</summary>
        internal static Flow Judge(float cars, float share, float laneKm)
        {
            if (share >= GoodAt) return cars >= 0.02f ? Flow.Good : Flow.None;
            float dense = cars / Mathf.Max(0.001f, laneKm);
            if (share < JamAt && cars >= 2f && dense >= JamCars) return Flow.Jam;
            return cars >= 1f && dense >= SlowCars ? Flow.Slow : Flow.None;
        }

        internal static void Tick()
        {
            try
            {
                Step();
            }
            catch (Exception e)
            {
                at = -1;
                doneAt = Time.realtimeSinceStartup + 60f;
                CSModernLog.Exception(e, "소통 상태 정리 · 1분 뒤에 다시");
            }
        }

        static void Step()
        {
            if (at < 0)
            {
                if (Time.realtimeSinceStartup - doneAt < Again) return;
                at = 1;
                int n = (int)Singleton<NetManager>.instance.m_segments.m_size;
                if (state == null)
                {
                    state = new byte[n * 2];
                    next = new byte[n * 2];
                }
                bad.Clear();
                road = jam = 0f;
            }
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            for (int end = Mathf.Min(state.Length / 2, at + Slice); at < end; at++) Look(at, ref b[at]);
            if (at < state.Length / 2) return;
            at = -1;
            doneAt = Time.realtimeSinceStartup;
            var t = state;
            state = next;
            next = t;
            Stamp++;
            JamLength = jam;
            JamShare = road > 0f ? jam / road : 0f;
            Queues = Rank();
            ByLine = Split();
            Ready = true;
        }

        /// <summary>차가 다니는 도로인가.</summary>
        internal static bool Road(ref NetSegment s) => (s.m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) == NetSegment.Flags.Created && s.Info is { } info && info.m_netAI is RoadBaseAI && info.m_lanes != null;

        static void Look(int id, ref NetSegment s)
        {
            next[id * 2] = next[id * 2 + 1] = 0;
            if (!Road(ref s)) return;
            Lanes(s.Info, (s.m_flags & NetSegment.Flags.Invert) != 0, out int ahead, out int back);
            for (int k = 0; k < 2; k++)
            {
                int lanes = k == 0 ? ahead : back;
                if (lanes == 0) continue;
                road += s.m_averageLength;
                int slot = id * 2 + k;
                next[slot] = Has;
                float cars = Speeds.Read(slot, out float share, out _);
                var f = Judge(cars, share, s.m_averageLength * lanes / 1000f);
                next[slot] |= (byte)f;
                if (f >= Flow.Slow) bad.Add(slot);
                if (f == Flow.Jam) jam += s.m_averageLength;
            }
        }

        /// <summary>끝 쪽 · 시작 쪽으로 가는 차로 수.</summary>
        static void Lanes(NetInfo info, bool inverted, out int ahead, out int back)
        {
            ahead = back = 0;
            foreach (var l in info.m_lanes)
            {
                if (!SignTool.Car(l)) continue;
                if ((l.m_finalDirection & NetInfo.Direction.Forward) != 0 != inverted) ahead++;
                else back++;
            }
        }

        /// <summary>구간 하나의 지금 상태(상황판이 닫혀 있어도).</summary>
        internal static Flow Now(ushort id, bool toEnd)
        {
            ref var s = ref Singleton<NetManager>.instance.m_segments.m_buffer[id];
            if (s.Info?.m_lanes == null) return Flow.None;
            Lanes(s.Info, (s.m_flags & NetSegment.Flags.Invert) != 0, out int ahead, out int back);
            float cars = Speeds.Read(Speeds.Slot(id, toEnd), out float share, out _);
            return Judge(cars, share, s.m_averageLength * (toEnd ? ahead : back) / 1000f);
        }

        // ---------------- 막히는 길

        /// <summary>이어진 것끼리 묶음. next = 이 칸 다음에 이어지는 칸들을 목록에 담음.</summary>
        internal static List<List<int>> Group(List<int> all, Action<int, List<int>> next)
        {
            var index = new Dictionary<int, int>();
            for (int i = 0; i < all.Count; i++) index[all[i]] = i;
            var up = new int[all.Count];
            for (int i = 0; i < up.Length; i++) up[i] = i;
            int Root(int i)
            {
                while (up[i] != i) i = up[i] = up[up[i]];
                return i;
            }
            var near = new List<int>();
            for (int i = 0; i < all.Count; i++)
            {
                near.Clear();
                next(all[i], near);
                foreach (int n in near)
                    if (index.TryGetValue(n, out int k)) up[Root(k)] = Root(i);
            }
            var groups = new Dictionary<int, List<int>>();
            var list = new List<List<int>>();
            for (int i = 0; i < all.Count; i++)
            {
                int r = Root(i);
                if (!groups.TryGetValue(r, out var g))
                {
                    groups[r] = g = new List<int>();
                    list.Add(g);
                }
                g.Add(all[i]);
            }
            return list;
        }

        static Queue[] Rank()
        {
            var net = Singleton<NetManager>.instance;
            var segs = net.m_segments.m_buffer;
            var nodes = net.m_nodes.m_buffer;
            var names = new Dictionary<int, string>();
            string Name(int seg)
            {
                if (!names.TryGetValue(seg, out string n)) names[seg] = n = net.GetSegmentName((ushort)seg) ?? "";
                return n;
            }
            ushort Head(int slot) => (slot & 1) == 0 ? segs[slot >> 1].m_endNode : segs[slot >> 1].m_startNode;
            ushort Tail(int slot) => (slot & 1) == 0 ? segs[slot >> 1].m_startNode : segs[slot >> 1].m_endNode;
            var groups = Group(bad, (slot, near) =>
            {
                ushort node = Head(slot);
                for (int k = 0; k < 8; k++)
                {
                    ushort s = nodes[node].GetSegment(k);
                    if (s == 0 || s == slot >> 1) continue;
                    int to = Speeds.Slot(s, segs[s].m_startNode == node);
                    if (state[to] == state[slot] && Name(s) == Name(slot >> 1)) near.Add(to);
                }
            });
            var list = new List<Queue>();
            var buses = new HashSet<int>();
            foreach (var g in groups)
            {
                float length = 0f, cars = 0f, speed = 0f;
                Vector3 mid = Vector3.zero, go = Vector3.zero;
                foreach (int slot in g)
                {
                    float len = segs[slot >> 1].m_averageLength, n = Speeds.Read(slot, out _, out float kmh);
                    length += len;
                    cars += n;
                    speed += kmh * n;
                    mid += segs[slot >> 1].m_middlePosition * len;
                    go += nodes[Head(slot)].m_position - nodes[Tail(slot)].m_position;
                }
                if (length < Shortest) continue;
                mid /= length;
                // 굽은 길이면 가운데가 길 밖이라 가장 가까운 구간 위로
                int best = g[0];
                foreach (int slot in g)
                    if ((segs[slot >> 1].m_middlePosition - mid).sqrMagnitude < (segs[best >> 1].m_middlePosition - mid).sqrMagnitude) best = slot;
                buses.Clear();
                foreach (int slot in g)
                    for (int i = 0, line; (line = Transit.Bus(slot >> 1, (slot & 1) == 0, i)) != 0; i++) buses.Add(line);
                string name = Name(g[0] >> 1);
                list.Add(new Queue { Name = (name.Length > 0 ? name : "이름 없는 길") + Heading(go, length), Flow = State(g[0]), Length = length, Speed = speed / Mathf.Max(0.01f, cars), At = segs[best >> 1].m_middlePosition, Buses = buses.Count });
            }
            list.Sort((a, b) => a.Flow != b.Flow ? b.Flow.CompareTo(a.Flow) : b.Length.CompareTo(a.Length));
            if (list.Count > Top) list.RemoveRange(Top, list.Count - Top);
            return list.ToArray();
        }

        /// <summary>차가 가는 쪽. 돌아 나오는 길이면 안 적음.</summary>
        internal static string Heading(Vector3 go, float length)
        {
            go.y = 0f;
            if (go.magnitude < length * 0.3f) return "";
            return Mathf.Abs(go.x) > Mathf.Abs(go.z) ? go.x > 0f ? " 동쪽" : " 서쪽" : go.z > 0f ? " 북쪽" : " 남쪽";
        }

        static LineFlow[] Split()
        {
            var all = new List<LineFlow>();
            foreach (var l in Lines.All)
            {
                var f = new LineFlow { Line = l };
                foreach (var p in new[] { l.There, l.Back })
                    for (int i = 0; i < p.Steps.Length; i++)
                    {
                        float len = p.Lengths[i]; // 구간의 일부만 지나기도 함
                        var now = State(Speeds.Slot(p.Steps[i].Seg, p.Steps[i].ToEnd));
                        f.Total += len;
                        if (now == Flow.Jam) f.Jam += len;
                        else if (now == Flow.Slow) f.Slow += len;
                    }
                if (f.Total > 0f) all.Add(f);
            }
            return all.ToArray();
        }
    }
}
