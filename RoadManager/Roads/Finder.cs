using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using CSModernUX;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>
    /// 노선 하나의 길을 여러 프레임에 나눠 찾음. 찍은 차례로 가는 길과 거꾸로 가는 길을 따로 찾고,
    /// 상행 · 하행이 따로 깔린 길이면 점마다 맞은편 길도 후보로 넣어 전체가 가장 짧은 쪽을 고름(어느 쪽 길을 찍었는지 몰라도 됨).
    /// </summary>
    internal sealed class Finder
    {
        struct Stop { public ushort Seg; public float At; public Vector3 P; }

        /// <summary>점에서 다음 점까지. Far = 0 이면 이어지지 않음, −1 이면 아직 모름.</summary>
        struct Leg { public float Far; public List<Step> Steps; }

        /// <summary>맞은편 길을 찾는 거리(m) · 프레임마다 재는 교차로 수.</summary>
        const float TwinNear = 60f;
        const int Budget = 3000;
        const float Cut = 1e6f;

        /// <summary>계산 자리는 하나를 돌려 씀(한 번에 한 목적지만 잼).</summary>
        static Route way;

        public readonly Line Line;
        readonly Stop[][] at;
        /// <summary>[방향 0 · 1][몇째 사이][출발 후보, 도착 후보].</summary>
        readonly Leg[][][,] legs = new Leg[2][][,];
        int dir, gap, goal;
        bool begun;

        public static void Clear() => way = null;

        public Finder(Line line)
        {
            Line = line;
            int n = Mathf.Max(0, line.Points.Length - 1);
            at = System.Array.ConvertAll(line.Points, p => Places(p));
            for (int d = 0; d < 2; d++)
            {
                legs[d] = new Leg[n][,];
                for (int i = 0; i < n; i++) legs[d][i] = new Leg[From(d, i).Length, To(d, i).Length];
            }
        }

        Stop[] From(int d, int i) => at[d == 0 ? i : at.Length - 1 - i];
        Stop[] To(int d, int i) => at[d == 0 ? i + 1 : at.Length - 2 - i];

        /// <summary>찍은 자리와(일방통행이면) 맞은편 자리. 길이 없어졌으면 빈 칸 하나.</summary>
        static Stop[] Places(Vector3 p)
        {
            ushort s = Route.On(p);
            var one = new Stop { Seg = s, At = s == 0 ? 0f : Route.Along(s, p), P = p };
            var two = s == 0 || Route.Ways(s) == 3 ? default : Twin(one);
            return two.Seg == 0 ? new[] { one } : new[] { one, two };
        }

        /// <summary>반대로 가는 나란한 일방통행 길에서 가장 가까운 자리.</summary>
        static Stop Twin(Stop s)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            b[s.Seg].GetClosestPositionAndDirection(s.P, out _, out var dir);
            if (Route.Ways(s.Seg) == 2) dir = -dir;
            bool fast = ((RoadBaseAI)b[s.Seg].Info.m_netAI).m_highwayRules;
            var best = default(Stop);
            float min = TwinNear;
            SignTool.Around(s.P);
            foreach (ushort id in SignTool.around)
            {
                if (id == s.Seg || ((RoadBaseAI)b[id].Info.m_netAI).m_highwayRules != fast) continue;
                b[id].GetClosestPositionAndDirection(s.P, out var q, out var d);
                float along = Vector3.Dot(d, dir), far = SignTool.Flat(q, s.P);
                if (far >= min || Mathf.Abs(q.y - s.P.y) > 12f || Mathf.Abs(along) < 0.8f || Route.Ways(id) != (along < 0f ? 1 : 2)) continue;
                min = far;
                best = new Stop { Seg = id, At = Route.Along(id, q), P = q };
            }
            return best;
        }

        /// <summary>조금 더 찾음. 다 찾아 노선에 적었으면 true.</summary>
        public bool Tick()
        {
            for (int left = Budget; dir < 2;)
            {
                if (gap >= legs[dir].Length) { dir++; gap = 0; continue; }
                if (!Measure(ref left)) return false;
                begun = false;
                if (++goal < To(dir, gap).Length) continue;
                goal = 0;
                gap++;
            }
            Finish();
            return true;
        }

        /// <summary>지금 도착 후보까지, 출발 후보마다.</summary>
        bool Measure(ref int left)
        {
            var all = legs[dir][gap];
            var from = From(dir, gap);
            var to = To(dir, gap)[goal];
            if (to.Seg == 0) return true;
            if (!begun)
            {
                begun = true;
                var net = Singleton<NetManager>.instance;
                if (way == null) way = new Route(net.m_nodes.m_buffer, net.m_segments.m_buffer, Route.Ways, to.Seg, to.At);
                else way.Restart(to.Seg, to.At);
                for (int i = 0; i < from.Length; i++) all[i, goal].Far = from[i].Seg == 0 ? 0f : -1f;
            }
            for (; ; )
            {
                bool wait = false;
                for (int i = 0; i < from.Length; i++)
                {
                    ref var l = ref all[i, goal];
                    if (l.Far >= 0f) continue;
                    l.Far = way.Best(from[i].Seg, from[i].At, Route.Ways(from[i].Seg), out bool toEnd);
                    if (l.Far > 0f) l.Steps = way.Path(from[i].Seg, from[i].At, toEnd);
                    wait |= l.Far < 0f;
                }
                if (!wait) return true;
                if (left <= 0) return false;
                int part = Mathf.Min(200, left);
                left -= Mathf.Max(1, part - way.Step(part));
            }
        }

        /// <summary>점마다 후보를 골라 전체를 가장 짧게. cost[사이][출발 후보, 도착 후보].</summary>
        internal static int[] Choose(float[][,] cost, out float total)
        {
            int n = cost.Length;
            var pick = new int[n + 1];
            total = 0f;
            if (n == 0) return pick;
            var sum = new float[cost[0].GetLength(0)];
            var by = new int[n][];
            for (int i = 0; i < n; i++)
            {
                var next = new float[cost[i].GetLength(1)];
                by[i] = new int[next.Length];
                for (int b = 0; b < next.Length; b++)
                {
                    next[b] = float.MaxValue;
                    for (int a = 0; a < sum.Length; a++)
                        if (sum[a] + cost[i][a, b] < next[b]) { next[b] = sum[a] + cost[i][a, b]; by[i][b] = a; }
                }
                sum = next;
            }
            for (int b = 1; b < sum.Length; b++)
                if (sum[b] < sum[pick[n]]) pick[n] = b;
            total = sum[pick[n]];
            for (int i = n - 1; i >= 0; i--) pick[i] = by[i][pick[i + 1]];
            return pick;
        }

        void Finish()
        {
            var picks = new int[2][];
            var sums = new float[2];
            for (int d = 0; d < 2; d++)
            {
                var cost = new float[legs[d].Length][,];
                for (int i = 0; i < cost.Length; i++)
                {
                    var l = legs[d][i];
                    cost[i] = new float[l.GetLength(0), l.GetLength(1)];
                    for (int a = 0; a < l.GetLength(0); a++)
                        for (int b = 0; b < l.GetLength(1); b++) cost[i][a, b] = l[a, b].Far > 0f ? l[a, b].Far : Cut;
                }
                picks[d] = Choose(cost, out sums[d]);
            }
            int main = sums[0] <= sums[1] ? 0 : 1, n = legs[main].Length;
            Line.Broken = false;
            Line.Length = 0f;
            Line.Legs = new float[n];
            for (int i = 0; i < n; i++)
            {
                float far = legs[main][i][picks[main][i], picks[main][i + 1]].Far;
                Line.Broken |= far <= 0f;
                Line.Length += far;
                Line.Legs[main == 0 ? i : n - 1 - i] = far;
            }
            var one = Build(main, picks[main]);
            // 반대 방향이 크게 돌아가면(맞은편 길이 없음) 한 방향 노선으로 봄
            var two = n > 0 && sums[1 - main] < sums[main] * 1.5f + 300f ? Build(1 - main, picks[1 - main]) : Path.None;
            Line.There = main == 0 ? one : two;
            Line.Back = main == 0 ? two : one;
            Line.Show();
            Line.Solved = true;
        }

        Path Build(int d, int[] pick)
        {
            var steps = new List<Step>();
            var curves = new List<Bezier3>();
            var lengths = new List<float>();
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            for (int k = 0; k < legs[d].Length; k++)
            {
                var p = legs[d][k][pick[k], pick[k + 1]].Steps;
                if (p == null) continue;
                float start = From(d, k)[pick[k]].At, end = To(d, k)[pick[k + 1]].At;
                for (int i = 0; i < p.Count; i++)
                {
                    // 구간 안에서 지나는 부분(시작 0 → 끝 1), 가는 쪽으로 뒤집음
                    float from = i == 0 ? start : p[i].ToEnd ? 0f : 1f, to = i == p.Count - 1 ? end : p[i].ToEnd ? 1f : 0f;
                    var c = MapStroke.Road(p[i].Seg);
                    steps.Add(p[i]);
                    curves.Add(from <= to ? c.Cut(from, to) : c.Cut(to, from).Invert());
                    lengths.Add(Mathf.Abs(to - from) * b[p[i].Seg].m_averageLength);
                }
            }
            return new Path { Steps = steps.ToArray(), Curves = curves.ToArray(), Lengths = lengths.ToArray() };
        }
    }
}
