using System;
using System.Collections.Generic;
using ColossalFramework;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>
    /// 안내판의 노선 칸을 길에 맞게 저절로 채움: 곧은 쪽은 서 있는 길의 노선, 갈라지는 쪽은 앞 갈림목의 연결로를 따라가 닿는 노선.
    /// 손대지 않은 칸(Sign.Auto)만 바꾸고, 손으로 적거나 고르거나 비운 칸은 두고 감. 메인 스레드 전용.
    /// </summary>
    internal static class Numbers
    {
        /// <summary>이 판에서 보이는 쪽마다의 노선(없으면 null).</summary>
        internal struct Found { public Line Through, Exit, Left, Right, Fast; public Place Place; public Town ThroughTo, ExitTo, LeftTo, RightTo; public bool RightExit; }

        /// <summary>구간마다 앞선 노선(고속도로 → 국도 → 지방도, 같으면 먼저 그은 것). 도로 이름과 같은 차례.</summary>
        static readonly Dictionary<ushort, Line> on = new();
        static readonly Func<ushort, Line> look = On;
        static readonly Func<ushort, string> name = id => Singleton<NetManager>.instance.GetSegmentName(id);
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

        /// <summary>노선들이 자리를 다 찾은 뒤: 구간 표를 다시 만들고, 놓은 안내판의 손대지 않은 칸을 채움.</summary>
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
            var w = Bundle.Roads();
            Places.Aim(w, Lines.All);
            foreach (var p in Towns.Count(w, Places.Of, Lines.All)) Places.Refresh(p);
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
                if (Faces.Stop(s.Kind) || Faces.Miles(s.Kind)) Route.Again(s); // 재는 곳이 달라졌을 수 있음
        }

        /// <summary>대어 보는 안내판이 다른 길로 옮겨 갔으면 다시 채움. 글이 바뀌면 true.</summary>
        internal static bool Follow(Sign s, ushort seg)
        {
            if (s == last && seg == lastSeg && s.Kind == lastKind && UnityEngine.Mathf.Abs(UnityEngine.Mathf.DeltaAngle(s.Yaw, lastYaw)) < 90f) return false;
            last = s;
            lastSeg = seg;
            lastKind = s.Kind;
            lastYaw = s.Yaw;
            return Fill(s, true, false, seg);
        }

        /// <summary>draft = 노선이 없는 길에서는 비움, force = 손으로 적은 칸도 채움, on = 짚고 있는 길(0 = 자리를 보고 찾음).</summary>
        internal static bool Fill(Sign s, bool draft, bool force, ushort on = 0)
        {
            if (!Any(s.Kind)) return false;
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            ushort seg = 0;
            bool toEnd = false;
            // 연결로가 맞닿은 끝선에 서면 자리만 보고는 본선 대신 연결로를 고름. 갈라지는 끝의 판은 자리로 찾음
            if (on == 0 || Faces.Twin(s.Kind)) Route.Road(s, out seg, out _, out toEnd);
            if (seg == 0)
            {
                if (on == 0) return false;
                seg = on;
                b[seg].GetClosestPositionAndDirection(s.At, out _, out var dir);
                toEnd = Vector3.Dot(dir, Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.forward) > 0f;
            }
            var w = Bundle.Roads();
            ushort node = toEnd ? b[seg].m_endNode : b[seg].m_startNode;
            if (Faces.Street(s.Kind)) return Streets.Fill(s, w, name, look, Places.Map, seg, node, draft, force);
            if (Faces.Stop(s.Kind)) return Places.Aim(w, s, seg, node, draft, force);
            if (Faces.Miles(s.Kind)) return Rows(s, Towns.Listed(w, Places.Of, Places.Map, seg, node, s.To.Length), w.Pos, draft, force, stop => stop.Place.Kind == PlaceKind.Jct && stop.Seg != 0 ? Fork(w, look, stop.Seg, stop.Node).Exit : null);
            Found f;
            // 갈라지는 끝의 판: 갈라지기 바로 앞에 놓았으면 그 갈림목, 아니면 이미 갈라진 길에서 거슬러 찾음. 둘 다 없으면 앞길에서
            ushort into = seg, gore = node;
            bool end = Faces.Twin(s.Kind) || s.Kind == Kind.KrOut;
            if (end && (w.Fork(node, seg) == seg && SignTool.Flat(w.Pos(node), s.Spot) < 150f || Bundle.Into(w, ref into, out gore)))
            {
                f = Fork(w, look, into, gore);
                Name(ref f, w, Places.Of, into, gore, Places.Map);
            }
            else if (s.Kind is Kind.KrGuide or Kind.JpGuide or Kind.KrEntry or Kind.JpEnter)
            {
                f = Cross(w, look, seg, node);
                Cross(ref f, w, Places.Of, Places.Map, seg, node);
                if (Places.Has(s.Kind)) f.Place = Places.Near(s.At, 1500f, PlaceKind.Ic);
            }
            else
            {
                var here = On(seg);
                ushort first = seg, tail = w.Other(seg, node);
                bool found = w.Ahead(ref seg, ref node, s.Goal);
                f = found ? Fork(w, look, seg, node) : default;
                if (!found || f.Exit != here) f.Through ??= here; // 노선이 출구로 빠져나가면 곧은 쪽은 비운 그대로
                if (found) Name(ref f, w, Places.Of, seg, node, Places.Map);
                else f.ThroughTo = Towns.First(w, Places.Of, tail, first, null, Places.Map);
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
                    Name(ref f, w, Places.Of, into, node, Places.Map);
                }
            }
            else if (w.Enter(seg, out var g) == null)
            {
                if (g.ForkNode != 0)
                {
                    f = Fork(w, look, g.ForkSeg, g.ForkNode);
                    Name(ref f, w, Places.Of, g.ForkSeg, g.ForkNode, Places.Map);
                }
                f.Fast = Reach(w, look, g.Node, g.Ramp, null);
                f.Place = Places.Near(at, 1500f, PlaceKind.Ic);
            }
            Put(form, f, true, false);
        }

        /// <summary>길을 보고 채울 칸(노선 · 분기점 이름 · 지명 · 거리)이 있는 종류.</summary>
        internal static bool Any(Kind k) => Slots(k) != 0 || Faces.Stop(k);

        /// <summary>갈림목의 이름과 양쪽의 지명: 곧은 쪽은 다음 분기점 · 나들목, 나가는 쪽은 나들목이면 그 이름, 분기점이면 갈아탄 고속도로의 다음 곳.</summary>
        internal static void Name(ref Found f, Walk w, Func<ushort, Place> of, ushort into, ushort node, Atlas map = null)
        {
            ushort through = w.Next(node, into), exit = w.Next(node, into, through);
            f.Place = of(node);
            f.ThroughTo = Towns.First(w, of, node, through, f.Place, map);
            f.ExitTo = f.Place?.Kind == PlaceKind.Jct ? Towns.First(w, of, node, exit, f.Place, map) : Town.Of(f.Place) ?? Towns.Beyond(w, map, node, exit, Towns.Street);
            f.RightExit = w.Right(node, through, exit);
            f.LeftTo = f.RightExit ? f.ThroughTo : f.ExitTo;
            f.RightTo = f.RightExit ? f.ExitTo : f.ThroughTo;
        }

        /// <summary>앞의 첫 교차로에서 방향마다 다음 구역, 고속도로로 들어가는 쪽은 그 고속도로의 다음 곳.</summary>
        internal static void Cross(ref Found f, Walk w, Func<ushort, Place> of, Atlas map, ushort seg, ushort node)
        {
            for (int i = 0; i < 40 && w.Exits(node, seg) == 1; i++)
            {
                seg = w.Next(node, seg);
                node = w.Other(seg, node);
            }
            for (int k = 0; k < 8; k++)
            {
                ushort s = w.At(node, k);
                if (s == 0 || s == seg || !w.Leaves(s, node)) continue;
                bool fast = w.Fast(s);
                var t = fast ? Towns.First(w, of, node, s, null, map) : Towns.Beyond(w, map, node, s, Towns.Street);
                if (t == null) continue;
                float turn = w.Turn(node, seg, s);
                if (turn > 30f) f.RightTo ??= t;
                else if (turn < -30f) f.LeftTo ??= t;
                else f.ThroughTo ??= t;
                if (fast) f.ExitTo ??= t;
            }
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
                    if (other != null && other != skip && w.Leaves(s, node) && (best == null || other.Kind < best.Kind)) best = other;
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

        const string Second = " 둘째";

        /// <summary>길을 보고 채우는 지명 칸(뒤 칸은 로마자). 둘째 지명은 그 길의 그다음 분기점 · 나들목.</summary>
        static bool Named(Kind k, FieldDef[] d, int i)
        {
            if (Faces.Stop(k) || k == Kind.JpEnter || d[i].Type != Field.Text || i + 1 >= d.Length || d[i + 1].Type != Field.Roman) return false;
            return d[i].Name == "지명" || k == Kind.JpGuide && d[i].Group == "고속도로";
        }

        /// <summary>이 칸에서 시작하는 저절로 채울 묶음의 칸 수(없으면 0).</summary>
        static int Size(Kind k, FieldDef[] d, int i) => Named(k, d, i) ? 2 : Mathf.Max(Links.Slot(d, i), Faces.Street(k) ? Streets.Size(d, i) : 0);

        static Town To(Kind k, in Found f, string group, bool korean)
        {
            if (group.EndsWith(Second)) return To(k, f, group.Substring(0, group.Length - Second.Length), korean)?.Then;
            switch (group)
            {
                case "곧은 쪽": case "곧은 지명": case "직진": return f.ThroughTo;
                case "갈라지는 쪽": case "갈라지는 지명": case "나가는 쪽": case "지명": return f.ExitTo;
                // 일본 분기점 예고의 양옆은 갈라지는 쪽만 적음
                case "왼쪽": return k == Kind.JpAhead ? f.RightExit ? null : f.ExitTo : f.LeftTo;
                case "오른쪽": return k == Kind.JpAhead ? f.RightExit ? f.ExitTo : null : f.RightTo;
                case "고속도로": return f.Fast == null || f.Fast.Japan == korean ? null : new Town { Name = f.Fast.Name.Trim(), Roman = f.Fast.Roman.Trim() };
                default: return null;
            }
        }

        static bool Set(Sign s, int i, string t)
        {
            if (s.Text[i] == t) return false;
            s.Text[i] = t;
            return true;
        }

        /// <summary>이정표: 앞의 분기점 · 나들목을 가까운 차례로 줄마다. 거리는 도로를 따라 잼. onto = 그 분기점에서 갈아탈 고속도로(일본 거리표의 번호 자리).</summary>
        internal static bool Rows(Sign s, List<Towns.Stop> stops, Func<ushort, Vector3> pos, bool draft, bool force, Func<Towns.Stop, Line> onto = null)
        {
            bool kor = Faces.Korean(s.Kind), any = false;
            int size = s.Text.Length / s.To.Length, first = Faces.NameAt(s.Kind);
            for (int r = 0; r < s.To.Length; r++)
            {
                int name = r * size + first;
                if ((s.Auto >> name & 1) == 0 && !force || r >= stops.Count && !(draft && (s.Auto >> name & 1) != 0)) continue;
                var p = r < stops.Count ? stops[r].Place : null;
                any |= Set(s, name, p?.Called(kor) ?? "") | Set(s, name + 1, p?.Read(kor) ?? "");
                if (!kor)
                {
                    var road = p == null ? null : onto?.Invoke(stops[r]);
                    if (road != null && !Links.Suits(road, false, 3)) road = null;
                    any |= Set(s, name - 3, road?.No ?? p?.No.Trim() ?? "") | Set(s, name - 2, road?.Name ?? "") | Set(s, name - 1, road?.Roman ?? "");
                }
                var at = p == null ? Vector3.zero : pos(stops[r].Node);
                if (s.To[r].Set != (p != null) || s.To[r].At != at)
                {
                    s.To[r] = new Dest { Set = p != null, At = at };
                    any = true;
                }
                s.Auto |= 1 << name;
            }
            return any;
        }

        /// <summary>손으로 고친 칸이 든 지명이나 이정표 줄은 더 채우지 않음.</summary>
        internal static void Untie(Sign s, int field)
        {
            var d = Faces.Defs(s.Kind);
            if (Faces.Miles(s.Kind))
            {
                int size = d.Length / s.To.Length;
                s.Auto &= ~(1 << field / size * size + Faces.NameAt(s.Kind));
                return;
            }
            for (int i = Mathf.Max(0, field - 1); i <= field; i++)
                if (d[i].Type != Field.Route && d[i].Type != Field.Number && Size(s.Kind, d, i) > field - i) s.Auto &= ~(1 << i);
        }

        internal static bool Put(Sign s, in Found f, bool draft, bool force)
        {
            var d = Faces.Defs(s.Kind);
            bool any = Places.Put(s, f.Place, draft, force), kor = Faces.Korean(s.Kind);
            for (int i = 0; i < d.Length; i++)
            {
                if (Named(s.Kind, d, i))
                {
                    bool free = (s.Auto >> i & 1) != 0;
                    var t = free || force ? To(s.Kind, f, d[i].Group, kor) : null;
                    if (t != null && t.Name.Length > 0)
                    {
                        any |= Set(s, i, t.Name) | Set(s, i + 1, t.Read(kor));
                        s.Auto |= 1 << i;
                    }
                    else if (free && draft) any |= Set(s, i, "") | Set(s, i + 1, "");
                    continue;
                }
                int size = Links.Slot(d, i);
                if (size == 0) continue;
                bool auto = (s.Auto >> i & 1) != 0;
                if (!auto && !force) continue;
                var l = Side(f, d[i].Group);
                if (l != null && Links.Suits(l, Faces.Korean(s.Kind), size))
                {
                    any |= Links.Follow(s, i, l);
                    continue;
                }
                if (!auto || !draft) continue;
                for (int k = 0; k < size; k++)
                {
                    any |= s.Text[i + k].Length > 0;
                    s.Text[i + k] = "";
                }
                s.Link[i] = 0;
            }
            return any;
        }

        /// <summary>저절로 채울 수 있는 칸 모두(Sign.Auto 의 처음 값).</summary>
        internal static int Slots(Kind k)
        {
            var d = Faces.Defs(k);
            int all = Places.Key(k) < 0 ? 0 : 1 << Places.Key(k);
            for (int i = 0; i < d.Length; i++)
                if (Size(k, d, i) > 0) all |= 1 << i;
            return all;
        }

        /// <summary>빈 칸(모두 자동 채우기에서 채울 칸).</summary>
        internal static int Empty(Sign s)
        {
            var d = Faces.Defs(s.Kind);
            int all = 0;
            for (int i = 0; i < d.Length; i++)
            {
                if ((Slots(s.Kind) >> i & 1) == 0) continue;
                // 줄이나 묶음의 글이 모두 비었는지
                int size = Faces.Miles(s.Kind) ? 2 : Mathf.Max(1, Size(s.Kind, d, i));
                bool none = !Faces.Miles(s.Kind) || !s.To[i / (d.Length / s.To.Length)].Set;
                // 일본 거리표는 번호와 노선 이름도 한 줄로 채우므로 지명 앞의 칸까지
                for (int k = Faces.Miles(s.Kind) ? -Faces.NameAt(s.Kind) : 0; k < size && none; k++) none = s.Text[i + k].Length == 0;
                if (none && i == Places.Key(s.Kind)) none = Places.Blank(s);
                if (none) all |= 1 << i;
            }
            return all;
        }

        /// <summary>자동 채우기가 비워 둔 칸의 까닭(n = 0 ~ 3, 없으면 null).</summary>
        internal static string Gap(Sign s, int n)
        {
            var d = Faces.Defs(s.Kind);
            bool Auto(int i) => (s.Auto >> i & 1) != 0;
            if (Faces.Street(s.Kind) && n < 3) return n == 0 ? Streets.Gap(s) : null;
            if (n == 0)
            {
                bool any = false;
                for (int i = 0; i < d.Length; i++)
                {
                    int size = Links.Slot(d, i);
                    if (size == 0) continue;
                    any |= Auto(i) && !s.Hides(i);
                    for (int k = 0; k < size; k++)
                        if (s.Text[i + k].Length > 0) return null;
                }
                return any ? "노선 번호: 이 길과 앞길에 그은 노선이 없어요. '노선'에서 그으면 채워져요." : null;
            }
            if (n == 1)
            {
                // 세 갈래 교차로나 갈림목에는 없는 방향이 있어, 방향마다 적는 판은 모두 비었을 때만
                bool blank = false, some = false, ways = s.Kind is Kind.KrGuide or Kind.JpGuide or Kind.JpAhead;
                for (int i = 0; i < d.Length && ways; i++) some |= d[i].Name == "지명" && d[i].Group is "왼쪽" or "직진" or "오른쪽" && s.Text[i].Length > 0;
                int row = s.To.Length > 0 ? d.Length / s.To.Length : 0, first = Faces.NameAt(s.Kind);
                for (int i = 0; i < d.Length; i++)
                    blank |= Auto(i) && !s.Hides(i) && s.Text[i].Length == 0 && (row > 0 ? i % row == first : d[i].Name == "지명" && Named(s.Kind, d, i) && !d[i].Group.EndsWith(Second) && !(some && d[i].Group is "왼쪽" or "직진" or "오른쪽"));
                return blank ? "지명: 그쪽 길에서 이름 있는 분기점 · 나들목이나 구역을 못 찾았어요." : null;
            }
            if (n == 2)
            {
                int key = Places.Key(s.Kind);
                return key >= 0 && Auto(key) && !s.Hides(key) && Places.Blank(s) && !Faces.Stop(s.Kind) ? "분기점 · 나들목 이름: 앞길의 갈림목에 이름이 없어요. '분기점 · 나들목'에서 적으면 채워져요." : null;
            }
            // 한 벌로 세운 것은 글을 그 틀에서 정함
            return s.Set == 0 && (Slots(s.Kind) & ~s.Auto) != 0 ? "직접 적은 칸은 그대로 둬요. 자동 채우기를 누르면 그 칸도 다시 채워요." : null;
        }

        /// <summary>새로 세우는 판을 다시 채움: 손댄 표시를 지우고, 다음에 길을 짚을 때 채우게 함.</summary>
        internal static void Again(Sign s)
        {
            s.Auto = Slots(s.Kind);
            last = null;
        }

        /// <summary>손댄 칸을 적어 두지 않던 때의 안내판: 보기 글이 그대로인 칸.</summary>
        internal static int Untouched(Sign s)
        {
            var d = Faces.Defs(s.Kind);
            int all = Places.Key(s.Kind) >= 0 && s.Place == 0 && Places.Plain(s) ? 1 << Places.Key(s.Kind) : 0;
            for (int i = 0; i < d.Length; i++)
            {
                int size = Size(s.Kind, d, i);
                bool same = size > 0 && s.Link[i] == 0 && (s.To.Length == 0 || !s.To[i / (d.Length / s.To.Length)].Set);
                for (int k = 0; k < size && same; k++) same = s.Text[i + k] == d[i + k].Default;
                if (same) all |= 1 << i;
            }
            return all;
        }
    }
}
