using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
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
    }

    /// <summary>노선 하나의 상태별 길이(m).</summary>
    internal struct LineFlow { public Line Line; public float Total, Slow, Jam; }

    /// <summary>
    /// 잰 값으로 소통 상태를 정리함: 구간 · 방향마다 상태, 막히는 길 순위, 노선별 소통, 지도에 칠할 선. 상황판이 열린 동안 몇 초마다, 프레임에 나눠서.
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

        internal struct Paint { public Bezier3 Curve; public Bounds Box; public Flow Flow; }

        static byte[] state, next;
        static readonly List<int> bad = new();
        static List<Paint> paint = new(), nextPaint = new();
        static int at = -1;
        static float doneAt = -100f, road, jam;

        internal static bool Ready { get; private set; }
        internal static List<Paint> Paints => paint;
        internal static Queue[] Queues = new Queue[0];
        internal static LineFlow[] ByLine = new LineFlow[0];
        /// <summary>정체 구간 길이(m, 방향마다 셈)와 전체 도로에서 차지하는 몫.</summary>
        internal static float JamLength, JamShare;

        internal static void Clear()
        {
            state = next = null;
            bad.Clear();
            paint.Clear();
            nextPaint.Clear();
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
                nextPaint.Clear();
                road = jam = 0f;
            }
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            bool left = Singleton<SimulationManager>.instance.m_metaData.m_invertTraffic == SimulationMetaData.MetaBool.True;
            for (int end = Mathf.Min(state.Length / 2, at + Slice); at < end; at++) Look((ushort)at, ref b[at], left);
            if (at < state.Length / 2) return;
            at = -1;
            doneAt = Time.realtimeSinceStartup;
            var t = state;
            state = next;
            next = t;
            var p = paint;
            paint = nextPaint;
            nextPaint = p;
            JamLength = jam;
            JamShare = road > 0f ? jam / road : 0f;
            Queues = Rank();
            ByLine = Split();
            Ready = true;
        }

        static void Look(ushort id, ref NetSegment s, bool left)
        {
            next[id * 2] = next[id * 2 + 1] = 0;
            var info = s.Info;
            if ((s.m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) != NetSegment.Flags.Created || info == null || info.m_netAI is not RoadBaseAI || info.m_lanes == null) return;
            Lanes(info, (s.m_flags & NetSegment.Flags.Invert) != 0, out int ahead, out int back);
            bool both = ahead > 0 && back > 0, seen = !info.m_netAI.IsUnderground();
            for (int k = 0; k < 2; k++)
            {
                int lanes = k == 0 ? ahead : back;
                if (lanes == 0) continue;
                road += s.m_averageLength;
                int slot = id * 2 + k;
                float cars = Speeds.Read(slot, out float share, out _);
                var f = Judge(cars, share, s.m_averageLength * lanes / 1000f);
                if (f == Flow.None) continue;
                next[slot] = (byte)f;
                if (f != Flow.Good) bad.Add(slot);
                if (f == Flow.Jam) jam += s.m_averageLength;
                // 왕복 도로는 방향마다 제 쪽에 나란히
                if (seen) nextPaint.Add(Stroke(MapStroke.Road(id), both ? info.m_halfWidth * 0.35f * (k == 0 != left ? 1f : -1f) : 0f, f));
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

        static Paint Stroke(Bezier3 c, float right, Flow f)
        {
            if (right != 0f)
            {
                Vector3 a = Side(c.b - c.a) * right, d = Side(c.d - c.c) * right;
                c.a += a;
                c.b += a;
                c.c += d;
                c.d += d;
            }
            return new Paint { Curve = c, Box = c.GetBounds(), Flow = f };
        }

        static Vector3 Side(Vector3 go) => new Vector3(go.z, 0f, -go.x).normalized;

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
                string name = Name(g[0] >> 1);
                list.Add(new Queue { Name = (name.Length > 0 ? name : "이름 없는 길") + Heading(go, length), Flow = (Flow)state[g[0]], Length = length, Speed = speed / Mathf.Max(0.01f, cars), At = segs[best >> 1].m_middlePosition });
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
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            var all = new List<LineFlow>();
            foreach (var l in Lines.All)
            {
                var f = new LineFlow { Line = l };
                foreach (var p in new[] { l.There, l.Back })
                    foreach (var s in p.Steps)
                    {
                        float len = b[s.Seg].m_averageLength;
                        var now = (Flow)state[Speeds.Slot(s.Seg, s.ToEnd)];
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
