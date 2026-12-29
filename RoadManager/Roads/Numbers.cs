using System;
using System.Collections.Generic;
using ColossalFramework;
using RoadManager.Signs;

namespace RoadManager.Roads
{
    /// <summary>
    /// 안내판의 노선 칸을 길에 맞게 저절로 채움: 곧은 쪽은 서 있는 길의 노선, 갈라지는 쪽은 앞 갈림목의 연결로를 따라가 닿는 노선.
    /// 보기 글이 그대로인 칸과 저절로 채운 칸만 바꾸고, 손으로 적거나 고른 칸은 두고 감. 메인 스레드 전용.
    /// </summary>
    internal static class Numbers
    {
        /// <summary>이 판에서 보이는 쪽마다의 노선(없으면 null).</summary>
        internal struct Found { public Line Through, Exit, Left, Right, Fast; public Place Place; }

        /// <summary>구간마다 앞선 노선(고속도로 → 국도 → 지방도, 같으면 먼저 그은 것). 도로 이름과 같은 차례.</summary>
        static readonly Dictionary<ushort, Line> on = new();
        static readonly Func<ushort, Line> look = On;
        static Sign last;
        static ushort lastSeg;
        static Kind lastKind;
        static float lastYaw;

        static Line On(ushort seg) => on.TryGetValue(seg, out var l) ? l : null;

        internal static void Clear()
        {
            on.Clear();
            last = null;
        }

        /// <summary>노선들이 자리를 다 찾은 뒤: 구간 표를 다시 만들고, 보기 글로 남은 안내판을 채움.</summary>
        internal static void Sync()
        {
            Clear();
            for (var k = LineKind.Highway; k <= LineKind.Local; k++)
                foreach (var l in Lines.All)
                {
                    if (l.Kind != k || l.No.Trim().Length == 0) continue;
                    foreach (var p in new[] { l.There, l.Back })
                        foreach (var s in p.Steps)
                            if (!on.ContainsKey(s.Seg)) on.Add(s.Seg, l);
                }
            if (on.Count == 0 && Places.All.Length == 0) return;
            Sign[] all = null;
            var was = SignSave.All;
            for (int i = 0; i < was.Length; i++)
            {
                if (was[i] == Editor.Moving) continue;
                var made = was[i].Copy();
                if (!Fill(made, false, false)) continue;
                // 저장(시뮬레이션 스레드)이 번호와 이름이 어긋난 것을 쓰지 않게 통째로 갈아 끼움
                (all ??= (Sign[])was.Clone())[i] = made;
                if (Editor.Picked == was[i]) Editor.Picked = made;
                World.Free(was[i]);
            }
            if (all == null) return;
            SignSave.All = all;
            foreach (var s in all)
                if (Faces.Stop(s.Kind)) Route.Again(s); // 재는 곳이 달라졌을 수 있음
        }

        /// <summary>대어 보는 안내판이 다른 길로 옮겨 갔으면 다시 채움. 글이 바뀌면 true.</summary>
        internal static bool Follow(Sign s, ushort seg)
        {
            if (s == last && seg == lastSeg && s.Kind == lastKind && UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(s.Yaw, lastYaw)) < 90f) return false;
            last = s;
            lastSeg = seg;
            lastKind = s.Kind;
            lastYaw = s.Yaw;
            return Fill(s, true, false);
        }

        /// <summary>draft = 노선이 없는 길에서는 보기 글로 되돌림, force = 손으로 적은 칸도 채움.</summary>
        internal static bool Fill(Sign s, bool draft, bool force)
        {
            if (!Any(s.Kind) && !Faces.Stop(s.Kind) || !Route.Road(s, out ushort seg, out _, out bool toEnd)) return false;
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            var w = Bundle.Roads();
            ushort node = toEnd ? b[seg].m_endNode : b[seg].m_startNode;
            if (Faces.Stop(s.Kind)) return Places.Aim(w, s, seg, node, draft, force);
            Found f;
            if (Faces.Twin(s.Kind) || s.Kind == Kind.KrOut)
            {
                bool found = Bundle.Into(w, ref seg, out node);
                f = found ? Fork(w, look, seg, node) : default;
                f.Place = found ? Places.Of(node) : null;
            }
            else if (s.Kind is Kind.KrGuide or Kind.JpGuide or Kind.KrEntry or Kind.JpEnter)
            {
                f = Cross(w, look, seg, node);
                if (Places.Has(s.Kind)) f.Place = Places.Near(s.At, 1500f, PlaceKind.Ic);
            }
            else
            {
                var here = On(seg);
                float far = 0f;
                bool found = false;
                for (int i = 0; i < 64 && far < 5200f; i++)
                {
                    // 한 벌의 판은 가리키는 갈림목까지, 그 앞의 다른 출구는 지나침
                    if (w.Fork(node, seg) == seg && (!s.Goal.Set || SignTool.Flat(Singleton<NetManager>.instance.m_nodes.m_buffer[node].m_position, s.Goal.At) < 10f)) { found = true; break; }
                    ushort next = w.Next(node, seg);
                    if (next == 0) break;
                    seg = next;
                    node = w.Other(seg, node);
                    far += b[seg].m_averageLength;
                }
                f = found ? Fork(w, look, seg, node) : default;
                f.Through ??= here;
                f.Place = found ? Places.Of(node) : null;
            }
            return Put(s, f, draft, force);
        }

        /// <summary>한 벌에 넣을 글: 누른 갈림목이나 입구의 노선으로.</summary>
        internal static void Fill(Sign form, bool gate, ushort seg, UnityEngine.Vector3 at)
        {
            var w = Bundle.Roads();
            Found f = default;
            if (!gate)
            {
                ushort into = Bundle.Fork(w, seg, at, out ushort node);
                if (into != 0)
                {
                    f = Fork(w, look, into, node);
                    f.Place = Places.Of(node);
                }
            }
            else if (w.Enter(seg, out var g) == null)
            {
                if (g.ForkNode != 0) f = Fork(w, look, g.ForkSeg, g.ForkNode);
                f.Fast = Reach(w, look, g.Node, g.Ramp, null);
                f.Place = Places.Near(at, 1500f, PlaceKind.Ic);
            }
            Put(form, f, true, false);
        }

        /// <summary>길을 보고 채울 칸(노선 · 분기점 이름)이 있는 종류.</summary>
        internal static bool Any(Kind k)
        {
            var d = Faces.Defs(k);
            for (int i = 0; i < d.Length; i++)
                if (Links.Slot(d, i) > 0) return true;
            return Places.Has(k);
        }

        // ---------------- 노선 찾기(게임 밖에서도 검사)

        /// <summary>into 로 와서 node 에서 갈라질 때 양쪽의 노선.</summary>
        internal static Found Fork(Walk w, Func<ushort, Line> on, ushort into, ushort node)
        {
            var f = new Found();
            ushort through = w.Next(node, into), exit = w.Next(node, into, through);
            Line own = on(into), off = exit == 0 ? null : on(exit);
            f.Through = through == 0 ? own : on(through);
            // 노선이 연결로로 빠져나가면 곧은 쪽은 그 노선이 아님
            if (f.Through == null && own != off) f.Through = own;
            if (exit == 0) return f;
            f.Exit = Reach(w, on, node, exit, f.Through);
            bool right = w.Right(node, through, exit);
            f.Right = right ? f.Exit : f.Through;
            f.Left = right ? f.Through : f.Exit;
            return f;
        }

        /// <summary>node 에서 seg 로 나가 처음 닿는 노선(skip 은 뺌). 연결로 끝에서 만나는 길까지 봄.</summary>
        internal static Line Reach(Walk w, Func<ushort, Line> on, ushort node, ushort seg, Line skip)
        {
            for (int i = 0; i < 40 && seg != 0; i++)
            {
                var l = on(seg);
                if (l != null && l != skip) return l;
                node = w.Other(seg, node);
                Line best = null;
                for (int k = 0; k < 8; k++)
                {
                    ushort s = w.At(node, k);
                    var other = s == 0 || s == seg ? null : on(s);
                    if (other != null && other != skip && (best == null || other.Kind < best.Kind)) best = other;
                }
                if (best != null) return best;
                seg = w.Next(node, seg);
            }
            return null;
        }

        /// <summary>앞의 첫 교차로에서 왼쪽 · 곧은 쪽 · 오른쪽의 노선과, 거기서 들어가는 고속도로.</summary>
        internal static Found Cross(Walk w, Func<ushort, Line> on, ushort seg, ushort node)
        {
            var f = new Found { Through = on(seg) };
            for (int i = 0; i < 40 && w.Exits(node, seg) == 1; i++)
            {
                seg = w.Next(node, seg);
                node = w.Other(seg, node);
            }
            if (w.Exits(node, seg) < 2) return f;
            f.Through = null;
            for (int k = 0; k < 8; k++)
            {
                ushort s = w.At(node, k);
                if (s == 0 || s == seg || !w.Leaves(s, node)) continue;
                // 연결로는 고속도로까지 따라가고, 보통 길은 그 길의 노선만
                var l = w.Fast(s) ? Reach(w, on, node, s, null) : on(s);
                if (l == null) continue;
                float turn = w.Turn(node, seg, s);
                if (turn > 30f) f.Right ??= l;
                else if (turn < -30f) f.Left ??= l;
                else f.Through ??= l;
                if (w.Fast(s) && l.Kind == LineKind.Highway) f.Fast ??= l;
            }
            return f;
        }

        // ---------------- 칸에 넣기

        static Line Side(in Found f, string group)
        {
            switch (group)
            {
                case "곧은 쪽": case "곧은 도로": case "직진": return f.Through;
                case "갈라지는 쪽": case "갈라진 도로": case "나가는 쪽": case "나가는 길": return f.Exit;
                case "왼쪽": return f.Left;
                case "오른쪽": return f.Right;
                case "고속도로": return f.Fast;
                default: return null;
            }
        }

        internal static bool Put(Sign s, in Found f, bool draft, bool force)
        {
            var d = Faces.Defs(s.Kind);
            bool any = Places.Put(s, f.Place, draft, force);
            for (int i = 0; i < d.Length; i++)
            {
                int size = Links.Slot(d, i);
                if (size == 0) continue;
                bool auto = (s.Auto >> i & 1) != 0, example = s.Link[i] == 0;
                for (int k = 0; k < size && example; k++) example = s.Text[i + k] == d[i + k].Default;
                if (!auto && !example && !force) continue;
                var l = Side(f, d[i].Group);
                if (l != null && Links.Suits(l, Faces.Korean(s.Kind), size))
                {
                    any |= Links.Follow(s, i, l);
                    continue;
                }
                if (!auto || !draft) continue;
                for (int k = 0; k < size; k++) s.Text[i + k] = d[i + k].Default;
                s.Link[i] = 0;
                s.Auto &= ~(1 << i);
                any = true;
            }
            return any;
        }
    }
}
