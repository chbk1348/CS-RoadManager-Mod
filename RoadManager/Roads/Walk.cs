using System;
using System.Collections.Generic;
using ColossalFramework.Math;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>
    /// 도로를 한 구간씩 따라 걷기: 앞으로는 곧고 넓은 쪽, 거슬러 올라갈 때는 합쳐지는 길 가운데 곧고 넓은 쪽.
    /// 게임 자료를 받아 읽기만 하므로 게임 밖에서도 검사할 수 있음.
    /// </summary>
    internal sealed class Walk
    {
        /// <summary>길 위의 자리: 구간과 가는 쪽 끝 교차로, 그 교차로까지 남은 거리(m).</summary>
        public struct Spot { public ushort Seg, Node; public float Left; }

        /// <summary>고속도로 입구: 일반도로에서 들어서는 곳(Node 에서 From → Ramp), 들어간 뒤 두 쪽으로 갈라지는 곳(없으면 0).</summary>
        public struct Gate { public ushort Node, From, Ramp, ForkNode, ForkSeg; }

        const int Most = 128;

        readonly NetNode[] nodes;
        readonly NetSegment[] segs;
        readonly Func<ushort, int> ways, lanes;
        readonly Func<ushort, bool> fast;

        /// <param name="ways">1 = 시작 → 끝, 2 = 끝 → 시작(Route.Ways).</param>
        /// <param name="lanes">차로 수.</param>
        /// <param name="fast">고속도로.</param>
        public Walk(NetNode[] nodes, NetSegment[] segs, Func<ushort, int> ways, Func<ushort, int> lanes, Func<ushort, bool> fast)
        {
            this.nodes = nodes;
            this.segs = segs;
            this.ways = ways;
            this.lanes = lanes;
            this.fast = fast;
        }

        public ushort Other(ushort seg, ushort node) => segs[seg].m_startNode == node ? segs[seg].m_endNode : segs[seg].m_startNode;

        bool Enters(ushort seg, ushort node) => (ways(seg) & (segs[seg].m_endNode == node ? 1 : 2)) != 0;

        public bool Leaves(ushort seg, ushort node) => (ways(seg) & (segs[seg].m_startNode == node ? 1 : 2)) != 0;

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            float m = v.magnitude;
            return m > 1e-4f ? v / m : Vector3.zero;
        }

        public ushort At(ushort node, int k) => nodes[node].GetSegment(k);

        public bool Fast(ushort seg) => fast(seg);

        /// <summary>이 쪽으로 갈 때 닿는 교차로 · 교차로의 자리.</summary>
        public ushort Head(ushort seg, bool toEnd) => toEnd ? segs[seg].m_endNode : segs[seg].m_startNode;

        public Vector3 Pos(ushort node) => nodes[node].m_position;

        // 분기나 합류에서는 다른 노선으로 넘어가지 않도록 멈춘다.
        internal Vector3 HighwayEnd(ushort seed, bool forward)
        {
            ushort seg = seed, node = Head(seed, ((ways(seed) & 1) != 0) == forward);
            while (true)
            {
                ushort next = 0;
                for (int i = 0; i < 8; i++)
                {
                    ushort s = At(node, i);
                    if (s == 0 || s == seg || ways(s) == 0) continue;
                    if (next != 0) { next = 0; break; }
                    next = s;
                }
                if (next == 0 || next == seed || !Fast(next) ||
                    !(forward ? Leaves(next, node) : Enters(next, node)))
                    return Pos(node) + Out(seg, node) * Mathf.Min(4f, Length(seg) * 0.2f);
                seg = next;
                node = Other(seg, node);
            }
        }

        public float Length(ushort seg) => segs[seg].m_averageLength;

        /// <summary>차가 가는 쪽으로 두 끝(왕복이면 시작 → 끝).</summary>
        public void Ends(ushort seg, out Vector3 from, out Vector3 to)
        {
            bool on = (ways(seg) & 1) != 0;
            from = nodes[on ? segs[seg].m_startNode : segs[seg].m_endNode].m_position;
            to = nodes[on ? segs[seg].m_endNode : segs[seg].m_startNode].m_position;
        }

        /// <summary>교차로에서 구간 안쪽으로 가는 방향 · 반대쪽 교차로를 보는 방향.</summary>
        Vector3 Out(ushort seg, ushort node) => Flat(segs[seg].m_startNode == node ? segs[seg].m_startDirection : segs[seg].m_endDirection);

        Vector3 Chord(ushort seg, ushort node) => Flat(nodes[Other(seg, node)].m_position - nodes[node].m_position);

        /// <summary>교차로에서 구간을 따라 reach(m) 간 자리를 보는 방향.</summary>
        Vector3 After(ushort seg, ushort node, float reach)
        {
            if (seg == 0) return Vector3.zero;
            float len = Length(seg);
            if (len <= reach) return Chord(seg, node);
            ushort other = Other(seg, node);
            Vector3 from = nodes[node].m_position, to = nodes[other].m_position;
            NetSegment.CalculateMiddlePoints(from, Out(seg, node), to, Out(seg, other), (nodes[node].m_flags & NetNode.Flags.Middle) != 0, (nodes[other].m_flags & NetNode.Flags.Middle) != 0, out var b, out var c);
            var way = new Bezier3(from, b, c, to);
            return Flat(way.Position(way.Travel(0f, reach)) - from);
        }

        /// <summary>from 으로 와서 나갈 수 있는 길의 수(되돌아가기 빼고).</summary>
        public int Exits(ushort node, ushort from)
        {
            int n = 0;
            for (int k = 0; k < 8; k++)
            {
                ushort s = nodes[node].GetSegment(k);
                if (s != 0 && s != from && Leaves(s, node)) n++;
            }
            return n;
        }

        /// <summary>known 과 가장 곧게 이어지고 차로가 많은 길. leave = 나가는 길 가운데서, 아니면 들어오는 길 가운데서. 없으면 0.</summary>
        ushort Best(ushort node, ushort known, bool leave, ushort skip = 0)
        {
            ushort best = 0;
            float max = float.MinValue;
            for (int k = 0; k < 8; k++)
            {
                ushort s = nodes[node].GetSegment(k);
                if (s == 0 || s == known || s == skip || !(leave ? Leaves(s, node) : Enters(s, node))) continue;
                float score = -Vector3.Dot(Out(known, node), Out(s, node)) - 0.2f * Vector3.Dot(Chord(known, node), Chord(s, node)) + 0.15f * lanes(s);
                if (score <= max) continue;
                max = score;
                best = s;
            }
            return best;
        }

        public ushort Next(ushort node, ushort from, ushort skip = 0) => Best(node, from, true, skip);

        public ushort Before(ushort node, ushort to) => Best(node, to, false);

        /// <summary>가는 쪽에서 오른쪽(+) · 왼쪽(−)으로 꺾는 각도.</summary>
        public float Turn(ushort node, ushort from, ushort to)
        {
            Vector3 a = -Out(from, node), b = Out(to, node);
            float cross = b.x * a.z - b.z * a.x;
            return Mathf.Atan2(cross, Vector3.Dot(a, b)) * Mathf.Rad2Deg;
        }

        /// <summary>나가는 길이 곧은 길의 오른쪽인지(나란히 벌어지기 시작해도 알 수 있게, 짧은 쪽의 다음 교차로만큼 간 자리로 봄).</summary>
        public bool Right(ushort node, ushort through, ushort exit)
        {
            // 뒤에서 굽는 긴 길의 끝까지 보면 좌우가 뒤집힘
            float reach = Mathf.Min(Length(through), Length(exit));
            Vector3 a = After(through, node, reach), b = After(exit, node, reach);
            return b.x * a.z - b.z * a.x >= 0f;
        }

        /// <summary>이 교차로에서 고속도로가 갈라지면 들어오는 구간(차로가 많은 것, like 가 맞으면 그것), 아니면 0.</summary>
        public ushort Fork(ushort node, ushort like)
        {
            ushort best = 0;
            for (int k = 0; k < 8; k++)
            {
                ushort s = nodes[node].GetSegment(k);
                if (s == 0 || !Enters(s, node) || !fast(s) || Exits(node, s) < 2 || !Onward(node, s)) continue;
                if (s == like) return s;
                if (best == 0 || lanes(s) > lanes(best)) best = s;
            }
            return best;
        }

        /// <summary>seg 로 node 에 닿은 뒤 본선을 따라 처음 갈라지는 곳(goal 이 있으면 그 자리의 것, 그 앞의 다른 출구는 지나침)까지 seg · node 를 옮김. 8km 안에 없으면 false.</summary>
        public bool Ahead(ref ushort seg, ref ushort node, Signs.Dest goal)
        {
            float far = 0f;
            for (int i = 0; i < 400 && far < 8000f; i++)
            {
                if (Fork(node, seg) == seg && (!goal.Set || Signs.SignTool.Flat(Pos(node), goal.At) < 10f)) return true;
                ushort next = Next(node, seg);
                if (next == 0) return false;
                seg = next;
                node = Other(seg, node);
                far += Length(seg);
            }
            return false;
        }

        /// <summary>나가는 길 가운데 고속도로가 있음(연결로가 일반도로 교차로에서 끝나는 곳이 아님).</summary>
        bool Onward(ushort node, ushort from)
        {
            for (int k = 0; k < 8; k++)
            {
                ushort s = nodes[node].GetSegment(k);
                if (s != 0 && s != from && Leaves(s, node) && fast(s)) return true;
            }
            return false;
        }

        /// <summary>seg 로 node 에 닿기 d(m) 전의 자리. 길이 모자라거나 고속도로(only)가 끝나면 false.</summary>
        public bool Back(ushort node, ushort seg, float d, bool only, out Spot at)
        {
            at = default;
            for (int i = 0; i < Most; i++)
            {
                float len = segs[seg].m_averageLength;
                if (d <= len)
                {
                    at = new Spot { Seg = seg, Node = node, Left = d };
                    return true;
                }
                d -= len;
                node = Other(seg, node);
                seg = Before(node, seg);
                if (seg == 0 || only && !fast(seg)) return false;
            }
            return false;
        }

        /// <summary>누른 연결로에서 입구 찾기. 까닭(못 찾음) 또는 null.</summary>
        public string Enter(ushort seg, out Gate gate)
        {
            string why = null;
            gate = default;
            for (int w = 1; w <= 2; w++)
            {
                if ((ways(seg) & w) == 0) continue;
                string bad = Enter(seg, w == 1 ? segs[seg].m_endNode : segs[seg].m_startNode, out gate);
                if (bad == null) return null;
                why ??= bad;
            }
            return why ?? "차가 다니지 않는 길이에요";
        }

        string Enter(ushort seg, ushort head, out Gate g)
        {
            g = default;
            bool reach = false;
            ushort node = head, cur = seg;
            for (int i = 0; i < Most; i++)
            {
                reach |= fast(cur);
                if (Merged(node, cur)) break;
                int exits = Exits(node, cur);
                if (exits > 1 && reach) { g.ForkNode = node; g.ForkSeg = cur; }
                if (exits != 1) break;
                cur = Next(node, cur);
                node = Other(cur, node);
            }
            if (!reach) return "고속도로로 들어가는 길이 아니에요";
            node = Other(seg, head);
            cur = seg;
            float far = 0f;
            for (int i = 0; i < Most && far < 3000f; i++)
            {
                ushort p = Before(node, cur);
                if (p == 0) break;
                if (Exits(node, p) > 1)
                {
                    if (!fast(p))
                    {
                        g.Node = node;
                        g.From = p;
                        g.Ramp = cur;
                        return null;
                    }
                    g.ForkNode = node;
                    g.ForkSeg = p;
                }
                far += segs[p].m_averageLength;
                cur = p;
                node = Other(p, node);
            }
            return "일반도로에서 들어서는 곳을 못 찾았어요";
        }

        /// <summary>본선(두 차로가 넘고 이 길보다 좁지 않은 고속도로)에 합쳐지는 곳.</summary>
        bool Merged(ushort node, ushort cur) => Merged(node, cur, out _);

        public bool Merged(ushort node, ushort cur, out ushort trunk)
        {
            for (int k = 0; k < 8; k++)
            {
                ushort s = nodes[node].GetSegment(k);
                if (s != 0 && s != cur && Enters(s, node) && fast(s) && lanes(s) >= Mathf.Max(2, lanes(cur)))
                {
                    trunk = s;
                    return true;
                }
            }
            trunk = 0;
            return false;
        }

        /// <summary>
        /// 방향 안내판 자리: 입구로 가는 길에서 500m 안의 앞 교차로 60m 전, 교차로가 없으면 입구 300m 전(짧으면 120m).
        /// arm = 그 교차로에서 고속도로 쪽(−1 왼쪽 · 0 곧은 쪽 · 1 오른쪽).
        /// </summary>
        public bool Guide(Gate g, out Spot at, out int arm)
        {
            ushort node = Other(g.From, g.Node), cur = g.From;
            float far = segs[cur].m_averageLength;
            for (int i = 0; i < Most && far < 500f; i++)
            {
                ushort p = Before(node, cur);
                if (p == 0) break;
                if (Exits(node, p) > 1)
                {
                    arm = Arm(Turn(node, p, cur));
                    return Back(node, p, Mathf.Min(60f, segs[p].m_averageLength * 0.7f), false, out at);
                }
                far += segs[p].m_averageLength;
                cur = p;
                node = Other(p, node);
            }
            arm = Arm(Turn(g.Node, g.From, g.Ramp));
            return Back(g.Node, g.From, 300f, false, out at) || Back(g.Node, g.From, 120f, false, out at);
        }

        static int Arm(float deg) => deg > 30f ? 1 : deg < -30f ? -1 : 0;

        static readonly HashSet<ushort> passed = new();

        /// <summary>
        /// 앞으로 곧은 길을 따라가며 첫 막힌 곳까지 거리(at)와 막힌 길이. left = 지금 구간에서 node 까지 남은 거리.
        /// 막힌 사이의 짧은 틈(150m)은 이어진 것으로 봄. 막힌 곳이 없으면 false.
        /// </summary>
        public bool Queue(ushort seg, ushort node, float left, float reach, Func<ushort, bool, bool> jam, out float at, out float length, out ushort where)
        {
            float done = 0f, gap = 0f;
            passed.Clear();
            at = length = 0f;
            where = 0;
            for (int i = 0; i < Most && (done < reach || where != 0); i++)
            {
                float len = i == 0 ? left : segs[seg].m_averageLength;
                if (jam(seg, segs[seg].m_endNode == node))
                {
                    if (where == 0) { where = seg; at = done; }
                    length += gap + len;
                    gap = 0f;
                }
                else if (where != 0 && (gap += len) > 150f) break;
                done += len;
                seg = Next(node, seg);
                // 고리 길을 한 바퀴 돌면 끝
                if (seg == 0 || !passed.Add(seg)) break;
                node = Other(seg, node);
            }
            return where != 0;
        }

        /// <summary>구간 끝에서 d(m) 전, 구간이 짧으면 가운데.</summary>
        public Spot Near(ushort node, ushort seg, float d) => new() { Seg = seg, Node = node, Left = Mathf.Min(d, segs[seg].m_averageLength * 0.5f) };
    }
}
