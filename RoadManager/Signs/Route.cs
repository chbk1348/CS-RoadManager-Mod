using System;
using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;

namespace RoadManager.Signs
{
    /// <summary>
    /// 목적지까지 도로를 따라 잰 가장 짧은 거리(일방통행을 지킴). 목적지에서 거꾸로 퍼져 나가며 한 번만 재 두면 어느 자리에서든 바로 읽음.
    /// 큰 도시에서 멈칫하지 않게 프레임마다 조금씩 나아감. 메인 스레드 전용.
    /// shortcut: 교차로의 회전 금지는 보지 않음, 거리가 틀리다는 말이 나오면 차로 연결까지 볼 것.
    /// </summary>
    internal sealed class Route
    {
        struct Item { public float Far; public ushort Node; }

        readonly NetNode[] nodes;
        readonly NetSegment[] segs;
        /// <summary>구간이 열린 쪽: 1 = 시작 → 끝, 2 = 끝 → 시작.</summary>
        readonly Func<ushort, int> ways;
        readonly float[] far;
        /// <summary>그 교차로에서 목적지로 가려고 들어서는 구간.</summary>
        readonly ushort[] next;
        readonly List<Item> heap = new();
        ushort goal;
        float goalAt;
        Vector3 to;
        int used;

        /// <summary>goal 구간의 goalAt(0 = 시작, 1 = 끝) 자리가 목적지.</summary>
        internal Route(NetNode[] nodes, NetSegment[] segs, Func<ushort, int> ways, ushort goal, float goalAt)
        {
            this.nodes = nodes;
            this.segs = segs;
            this.ways = ways;
            far = new float[nodes.Length];
            next = new ushort[nodes.Length];
            Restart(goal, goalAt);
        }

        /// <summary>목적지를 바꿔 처음부터 다시 잼(배열을 다시 씀).</summary>
        internal void Restart(ushort goal, float goalAt)
        {
            this.goal = goal;
            this.goalAt = goalAt;
            heap.Clear();
            for (int i = 0; i < far.Length; i++) far[i] = float.MaxValue;
            int w = ways(goal);
            if ((w & 1) != 0) Reach(segs[goal].m_startNode, goalAt * segs[goal].m_averageLength, goal);
            if ((w & 2) != 0) Reach(segs[goal].m_endNode, (1f - goalAt) * segs[goal].m_averageLength, goal);
        }

        void Reach(ushort node, float d, ushort by)
        {
            if (node == 0 || d >= far[node]) return;
            far[node] = d;
            next[node] = by;
            int i = heap.Count;
            heap.Add(default);
            for (int up; i > 0 && heap[up = (i - 1) / 2].Far > d; i = up) heap[i] = heap[up];
            heap[i] = new Item { Far = d, Node = node };
        }

        Item Pop()
        {
            var top = heap[0];
            var last = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);
            int n = heap.Count, i = 0;
            if (n == 0) return top;
            for (int k; (k = i * 2 + 1) < n; i = k)
            {
                if (k + 1 < n && heap[k + 1].Far < heap[k].Far) k++;
                if (heap[k].Far >= last.Far) break;
                heap[i] = heap[k];
            }
            heap[i] = last;
            return top;
        }

        internal bool Done => heap.Count == 0;

        /// <summary>교차로를 많아야 budget 곳 더 잼. 돌려주는 값 = 남은 몫.</summary>
        internal int Step(int budget)
        {
            for (; budget > 0 && heap.Count > 0; budget--)
            {
                var it = Pop();
                if (it.Far > far[it.Node]) continue;
                for (int k = 0; k < 8; k++)
                {
                    ushort s = nodes[it.Node].GetSegment(k);
                    if (s == 0) continue;
                    bool end = segs[s].m_endNode == it.Node;
                    if ((ways(s) & (end ? 1 : 2)) != 0) Reach(end ? segs[s].m_startNode : segs[s].m_endNode, it.Far + segs[s].m_averageLength, s);
                }
            }
            return budget;
        }

        /// <summary>이 구간의 at 자리에서 toEnd 쪽으로 갈 때 목적지까지(m). 0 = 이어지지 않거나 되돌아가야 함, −1 = 아직 재는 중.</summary>
        internal float From(ushort seg, float at, bool toEnd)
        {
            float len = segs[seg].m_averageLength, ahead = toEnd ? goalAt - at : at - goalAt;
            if (seg == goal && ahead >= 0f) return Mathf.Max(1f, ahead * len);
            ushort node = toEnd ? segs[seg].m_endNode : segs[seg].m_startNode;
            // 남은 것이 모두 더 멀면 이 값은 이미 굳음
            if (!Done && heap[0].Far < far[node]) return -1f;
            return far[node] == float.MaxValue || next[node] == seg ? 0f : (toEnd ? 1f - at : at) * len + far[node];
        }

        /// <summary>열린 쪽(ways) 가운데 가까운 쪽으로 목적지까지. 돌려주는 값은 From 과 같음.</summary>
        internal float Best(ushort seg, float at, int ways, out bool toEnd)
        {
            float a = (ways & 1) != 0 ? From(seg, at, true) : 0f, b = (ways & 2) != 0 ? From(seg, at, false) : 0f;
            toEnd = a > 0f && (b <= 0f || a <= b);
            // 같은 구간에서 바로 앞이면 다른 쪽은 볼 것도 없음
            if (seg == goal && (toEnd ? goalAt >= at : b > 0f && at >= goalAt)) return toEnd ? a : b;
            return a < 0f || b < 0f ? -1f : toEnd ? a : b;
        }

        /// <summary>From 이 0 보다 큰 자리에서 목적지까지 지나는 구간들(첫 구간과 목적지 구간 포함).</summary>
        internal List<Step> Path(ushort seg, float at, bool toEnd)
        {
            var path = new List<Step> { new Step { Seg = seg, ToEnd = toEnd } };
            if (seg == goal && (toEnd ? goalAt - at : at - goalAt) >= 0f) return path;
            ushort node = toEnd ? segs[seg].m_endNode : segs[seg].m_startNode;
            for (int i = 0; i < nodes.Length; i++)
            {
                // 재는 사이에 길이 없어지면 여기서 끊김
                if (node == 0 || next[node] == 0) break;
                ushort s = next[node];
                bool on = segs[s].m_startNode == node;
                path.Add(new Step { Seg = s, ToEnd = on });
                if (s == goal) break;
                node = on ? segs[s].m_endNode : segs[s].m_startNode;
            }
            return path;
        }

        // ---------------- 도시의 도로로 재기

        const int Budget = 1500, Keep = 8;
        /// <summary>도로를 고친 뒤 이만큼(초) 잠잠하면 다시 잼.</summary>
        const float Calm = 5f;

        static readonly List<Route> known = new();
        /// <summary>다 쓴 것(배열이 하나에 200KB 라 버리지 않고 다시 씀).</summary>
        static readonly Stack<Route> spare = new();
        static readonly List<Sign> jobs = new();
        static int roads = -1;
        static float changedAt = -1f;

        /// <summary>자동차가 이 구간을 지나는 쪽: 1 = 시작 → 끝, 2 = 끝 → 시작.</summary>
        internal static int Ways(ushort id)
        {
            ref var s = ref Singleton<NetManager>.instance.m_segments.m_buffer[id];
            var info = s.Info;
            if ((s.m_flags & NetSegment.Flags.Created) == 0 || info == null || info.m_netAI is not RoadBaseAI || info.m_lanes == null) return 0;
            int w = 0;
            foreach (var l in info.m_lanes)
            {
                if (!SignTool.Car(l)) continue;
                if ((l.m_finalDirection & NetInfo.Direction.Forward) != 0) w |= 1;
                if ((l.m_finalDirection & NetInfo.Direction.Backward) != 0) w |= 2;
            }
            return (s.m_flags & NetSegment.Flags.Invert) == 0 ? w : (w & 1) << 1 | w >> 1;
        }

        internal static float Along(ushort seg, Vector3 p)
        {
            var net = Singleton<NetManager>.instance;
            ref var s = ref net.m_segments.m_buffer[seg];
            float a = SignTool.Flat(net.m_nodes.m_buffer[s.m_startNode].m_position, p), b = SignTool.Flat(net.m_nodes.m_buffer[s.m_endNode].m_position, p);
            return a + b < 0.01f ? 0f : a / (a + b);
        }

        /// <summary>이 자리를 지나는 구간(가운데 선이 가장 가까운 것). 나란한 길 사이에서도 찍은 길을 그대로 찾음. 없으면 0.</summary>
        internal static ushort On(Vector3 p)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            ushort best = 0;
            float min = float.MaxValue;
            SignTool.Around(p);
            foreach (ushort id in SignTool.around)
            {
                float d = Vector3.Distance(b[id].GetClosestPosition(p), p);
                if (d >= min || d > b[id].Info.m_halfWidth + 12f || Ways(id) == 0) continue;
                min = d;
                best = id;
            }
            return best;
        }

        static Route To(Vector3 to)
        {
            Route r = null, old = null;
            foreach (var k in known)
            {
                if (k.to == to) r = k;
                if (old == null || k.used < old.used) old = k;
            }
            if (r == null)
            {
                ushort seg = On(to);
                if (seg == 0) return null;
                if (known.Count >= Keep)
                {
                    known.Remove(old);
                    spare.Push(old);
                }
                var net = Singleton<NetManager>.instance;
                if (spare.Count > 0) (r = spare.Pop()).Restart(seg, Along(seg, to));
                else r = new Route(net.m_nodes.m_buffer, net.m_segments.m_buffer, Ways, seg, Along(seg, to));
                r.to = to;
                known.Add(r);
            }
            r.used = Time.frameCount;
            return r;
        }

        /// <summary>Goal 까지 잰 거리(d, 0 = 길이 끊김)를 판에 적을 값으로. 갈라지는 곳 바로 앞의 판에는 안 적음(출구점). 보조판은 가까워도 적고, 표지를 잰 자리보다 앞으로(ahead) 옮긴 만큼 덞.</summary>
        internal static int Told(Sign s, float d, float ahead = 0f) => s.Sub != 0 ? d > 0f ? SignTool.Round(Mathf.Max(1f, d - ahead)) : 0 : d < 100f ? 0 : SignTool.Round(d);

        static readonly Dest[] one = new Dest[1], none = new Dest[0];

        /// <summary>지도에서 찍은 목적지들(이정표의 줄 · 보조판이 재는 곳). 다음에 부를 때까지만 씀.</summary>
        internal static Dest[] Ends(Sign s)
        {
            if (!Faces.Notice(s.Kind)) return s.To;
            if (s.Sub == 0 || !s.Goal.Set) return none;
            one[0] = s.Goal;
            one[0].Distance = s.Distance;
            return one;
        }

        /// <summary>목적지마다 거리를 적음. 아직 재는 중인 것이 있으면 false.</summary>
        internal static bool Fill(Sign s, ushort seg, Vector3 at, bool toEnd, float ahead = 0f)
        {
            bool all = true;
            if (s.Goal.Set && (Faces.Exit(s.Kind) || Faces.Stop(s.Kind) || s.Ahead || s.Sub != 0))
            {
                float d = To(s.Goal.At)?.From(seg, Along(seg, at), toEnd) ?? 0f;
                if (d < 0f) all = false;
                else
                {
                    s.Distance = Told(s, d, ahead);
                    s.Waiting = false;
                }
            }
            for (int i = 0; i < s.To.Length; i++)
            {
                if (!s.To[i].Set) continue;
                float d = To(s.To[i].At)?.From(seg, Along(seg, at), toEnd) ?? 0f;
                if (d < 0f) all = false;
                else s.To[i].Distance = d > 0f ? SignTool.Round(d) : 0;
            }
            return all;
        }

        static readonly ColossalFramework.Math.Bezier3[] nothing = new ColossalFramework.Math.Bezier3[0];
        static ColossalFramework.Math.Bezier3[] shown = nothing;
        static Sign shownOf;
        static float shownNext;

        /// <summary>고른 이정표에서 목적지들까지 지나는 길(지도에 그릴 것). 대어 보는 판은 마우스를 따라 움직이고 도로와 목적지도 바뀌므로 0.3초마다 다시 구하고, 덜 쟀으면 앞의 것을 둠.</summary>
        internal static ColossalFramework.Math.Bezier3[] Shown(Sign s)
        {
            if (shownOf == s && Time.realtimeSinceStartup < shownNext) return shown;
            shownNext = Time.realtimeSinceStartup + 0.3f;
            if (shownOf != s) shown = nothing;
            shownOf = s;
            if (!Stand(s, out ushort seg, out var mid, out bool toEnd, out _)) return shown = nothing;
            float at = Along(seg, mid);
            var ends = Ends(s);
            foreach (var t in ends)
                if (t.Set && To(t.At)?.From(seg, at, toEnd) < 0f) return shown;
            var all = new List<ColossalFramework.Math.Bezier3>();
            var drawn = new HashSet<ushort>();
            bool begun = false;
            foreach (var t in ends)
            {
                var way = t.Set ? To(t.At) : null;
                if (way == null || way.From(seg, at, toEnd) <= 0f) continue;
                var path = way.Path(seg, at, toEnd);
                for (int i = 0; i < path.Count; i++)
                {
                    bool last = i == path.Count - 1;
                    // 가는 길은 거의 겹침: 통째로 지나는 구간은 한 번만, 첫 구간도 한 번만, 끝 구간은 저마다 잘라 그림
                    if (i == 0 && !last)
                    {
                        if (begun) continue;
                        begun = true;
                    }
                    else if (last ? drawn.Contains(path[i].Seg) : !drawn.Add(path[i].Seg)) continue;
                    Part(path[i].ToEnd, i == 0 ? at : -1f, last ? way.goalAt : -1f, out float a, out float b);
                    if (b > a) all.Add(MapStroke.Road(path[i].Seg).Cut(a, b));
                }
            }
            return shown = all.ToArray();
        }

        /// <summary>한 구간에서 지나는 곳(0 = 시작, 1 = 끝). from · to = 들어선 자리와 멈추는 자리(−1 = 끝까지).</summary>
        internal static void Part(bool toEnd, float from, float to, out float a, out float b)
        {
            a = toEnd ? from < 0f ? 0f : from : to < 0f ? 0f : to;
            b = toEnd ? to < 0f ? 1f : to : from < 0f ? 1f : from;
        }

        /// <summary>놓은 안내판의 거리를 다시 잼(차례가 오면).</summary>
        internal static void Again(Sign s)
        {
            // 지금 거리가 0 이어도(길이 끊긴 동안 잼) 거리를 적는 종류면 다시 잼
            if ((s.To.Length > 0 || s.Sub != 0 && s.Goal.Set || s.Ahead || Faces.Exit(s.Kind) || Faces.Stop(s.Kind) || Faces.Sided(s.Kind) && s.Kind != Kind.KrOut || s.Kind == Kind.KrGuide) && !jobs.Contains(s)) jobs.Add(s);
        }

        /// <summary>거리를 잴 차례를 기다리거나 재는 중.</summary>
        internal static bool Pending(Sign s) => jobs.Contains(s);

        /// <summary>모두 다시 잼: 도구를 열 때 · 도로가 바뀌었을 때.</summary>
        internal static void AgainAll()
        {
            foreach (var r in known) spare.Push(r);
            known.Clear();
            foreach (var s in SignSave.All) Again(s);
        }

        internal static void Clear()
        {
            known.Clear();
            spare.Clear();
            jobs.Clear();
            shown = nothing;
            shownOf = null;
            loaded = false;
            fails = 0;
            scan = 0;
            sum = last = 0;
            roads = -1;
            changedAt = -1f;
        }

        static bool loaded;
        static int fails;
        static int scan;
        static uint sum, last;

        /// <summary>수는 그대로인데 도로만 바뀐 것(업그레이드 · 방향 뒤집기 · 교차로 옮기기)을 알아봄: 구간을 조금씩 훑어 한 바퀴의 합을 견줌.</summary>
        static bool Swapped(NetSegment[] b)
        {
            for (int end = Mathf.Min(b.Length, scan + 1024); scan < end; scan++)
                if ((b[scan].m_flags & NetSegment.Flags.Created) != 0) sum += (uint)(scan + 1) * (b[scan].m_infoIndex * 2u + ((b[scan].m_flags & NetSegment.Flags.Invert) != 0 ? 2u : 1u) + (uint)b[scan].m_averageLength * 524309u);
            if (scan < b.Length) return false;
            bool other = last != 0 && last != sum;
            last = sum;
            sum = 0;
            scan = 0;
            return other;
        }

        /// <summary>프레임마다: 도로가 바뀌었는지 보고, 재던 것을 조금 더 잼.</summary>
        internal static void Tick()
        {
            try
            {
                if (!loaded)
                {
                    // 도로를 고치고 다시 재기 전에 저장했을 수 있음
                    loaded = true;
                    foreach (var s in SignSave.All)
                        if (s.Sub != 0) Again(s);
                }
                var net = Singleton<NetManager>.instance;
                int now = net.m_segmentCount * 31 + net.m_nodeCount;
                if (Swapped(net.m_segments.m_buffer)) changedAt = Time.realtimeSinceStartup;
                if (now != roads)
                {
                    if (roads != -1) changedAt = Time.realtimeSinceStartup;
                    roads = now;
                }
                if (changedAt >= 0f && Time.realtimeSinceStartup - changedAt > Calm)
                {
                    changedAt = -1f;
                    AgainAll();
                    Lines.SolveAll();
                }
                int left = Budget;
                foreach (var r in known) left = r.Step(left);
                if (jobs.Count > 0 && (Array.IndexOf(SignSave.All, jobs[0]) < 0 || Measure(jobs[0]))) jobs.RemoveAt(0);
            }
            catch (Exception e)
            {
                int times = fails + 1;
                Clear();
                loaded = true; // 되풀이하지 않게
                fails = times;
                if (times < 5) changedAt = Time.realtimeSinceStartup; // 도로를 고치는 순간과 겹쳤을 수 있음: 잠깐 뒤 모두 다시
                CSModernLog.Exception(e, "안내판 거리 재기 · 적힌 거리를 그대로 둠");
            }
        }

        /// <summary>세워 둔 자리의 도로를 찾아 다시 잼. 도로가 없어졌으면 적힌 거리를 그대로 둠(보조판은 비움).</summary>
        internal static bool Measure(Sign s)
        {
            if (!Stand(s, out ushort seg, out var mid, out bool toEnd, out float ahead))
            {
                if (s.Sub == 0 || !s.Goal.Set) return true;
                s.Distance = 0; // 어디서 재는지 모르는 거리를 판에 남기지 않음
                s.Waiting = false;
                Editor.Reshoot(s);
                return true;
            }
            s.Distance = SignTool.Ahead(s, seg, mid, toEnd);
            if (Faces.Sided(s.Kind)) s.ExitLeft = Bundle.LeftExit(s, seg, toEnd);
            bool done = Fill(s, seg, mid, toEnd, ahead);
            if (done) Editor.Reshoot(s);
            return done;
        }

        /// <summary>거리를 재기 시작할 자리. 보조판은 손으로 길 앞뒤로 옮긴 자리에서 재고, 거기서 길을 못 찾으면(굽은 길) 처음 자리에서 재어 옮긴 만큼(ahead) 덞.</summary>
        static bool Stand(Sign s, out ushort seg, out Vector3 mid, out bool toEnd, out float ahead)
        {
            ahead = 0f;
            bool moved = s.Sub != 0 && s.Goal.Set && s.Shift.z != 0f;
            if (moved && Road(s, s.At + Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.forward * s.Shift.z, out seg, out mid, out toEnd)) return true;
            if (moved) ahead = s.Shift.z;
            return Road(s, out seg, out mid, out toEnd);
        }

        /// <summary>세워 둔 안내판이 보는 도로와 그 자리 · 차가 가는 쪽.</summary>
        internal static bool Road(Sign s, out ushort best, out Vector3 mid, out bool toEnd) => Road(s, s.At, out best, out mid, out toEnd);

        static bool Road(Sign s, Vector3 at, out ushort best, out Vector3 mid, out bool toEnd)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            var go = Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.forward;
            best = 0;
            float min = float.MaxValue;
            toEnd = false;
            mid = Vector3.zero;
            SignTool.Around(at);
            foreach (ushort id in SignTool.around)
            {
                b[id].GetClosestPositionAndDirection(at, out var q, out var dir);
                float along = Vector3.Dot(dir, go), d = SignTool.Flat(q, at);
                if (d >= min || d > b[id].Info.m_halfWidth + 3f || Mathf.Abs(q.y - at.y) > 6f || Mathf.Abs(along) < 0.9f || (Ways(id) & (along > 0f ? 1 : 2)) == 0) continue;
                min = d;
                best = id;
                toEnd = along > 0f;
                mid = q;
            }
            return best != 0;
        }
    }
}
