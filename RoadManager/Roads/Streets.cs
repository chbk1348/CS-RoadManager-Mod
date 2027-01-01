using System;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>도로명 안내판의 칸을 길을 보고 채움: 앞 교차로에서 만나는 길들의 이름 · 그쪽 지명 · 방위. 일본 도로명은 서 있는 길의 이름. 메인 스레드 전용.</summary>
    internal static class Streets
    {
        /// <summary>앞의 첫 교차로와 거기서 방향마다 나가는 길(없으면 0).</summary>
        internal struct Arms { public ushort Node, Left, Through, Right; }

        /// <summary>이 칸에서 시작하는 묶음의 칸 수(이름과 로마자는 둘, 저절로 채우는 칸이 아니면 0).</summary>
        internal static int Size(FieldDef[] d, int i) => d[i].Type == Field.Side ? 1 : d[i].Type != Field.Text ? 0 : i + 1 < d.Length && d[i + 1].Type == Field.Roman ? 2 : 1;

        internal static Arms Ahead(Walk w, ushort seg, ushort node)
        {
            for (int i = 0; i < 40 && w.Exits(node, seg) == 1; i++)
            {
                seg = w.Next(node, seg);
                node = w.Other(seg, node);
            }
            var a = new Arms();
            if (w.Exits(node, seg) < 2) return a;
            a.Node = node;
            float left = float.MaxValue, through = float.MaxValue, right = float.MaxValue;
            // 같은 쪽에 길이 여럿이면 그 방향에 가장 가까운 것
            void Near(ref ushort arm, ref float best, ushort s, float off)
            {
                if (off > best || off == best && s > arm) return;
                best = off;
                arm = s;
            }
            for (int k = 0; k < 8; k++)
            {
                ushort s = w.At(node, k);
                if (s == 0 || s == seg || !w.Leaves(s, node)) continue;
                float turn = w.Turn(node, seg, s);
                if (turn > 30f) Near(ref a.Right, ref right, s, Mathf.Abs(turn - 90f));
                else if (turn < -30f) Near(ref a.Left, ref left, s, Mathf.Abs(turn + 90f));
                else Near(ref a.Through, ref through, s, Mathf.Abs(turn));
            }
            return a;
        }

        /// <summary>교차로에서 이 길로 나가면 향하는 방위(북쪽 = +z). 안내판의 방향 칸에 쓰는 글로.</summary>
        internal static string Bearing(Walk w, ushort node, ushort seg)
        {
            if (seg == 0) return "";
            var d = w.Pos(w.Other(seg, node)) - w.Pos(node);
            return Mathf.Abs(d.x) > Mathf.Abs(d.z) ? d.x > 0f ? "동E" : "서W" : d.z > 0f ? "북N" : "남S";
        }

        /// <summary>손대지 않은 칸(force = 모든 칸)을 채움. draft = 찾지 못한 칸은 비움. 바뀌면 true.</summary>
        internal static bool Fill(Sign s, Walk w, Func<ushort, string> name, Func<ushort, Line> on, Atlas map, ushort seg, ushort node, bool draft, bool force)
        {
            bool kor = Faces.Korean(s.Kind), any = false;
            void Put(int i, string t)
            {
                bool free = (s.Auto >> i & 1) != 0;
                t = t?.Trim() ?? "";
                if (!free && !force || t.Length == 0 && !(free && draft)) return;
                bool two = Size(Faces.Defs(s.Kind), i) == 2;
                string roman = two ? Reading.Roman(t, kor) : null;
                any |= s.Text[i] != t || two && s.Text[i + 1] != roman;
                s.Text[i] = t;
                if (two) s.Text[i + 1] = roman;
                s.Auto |= 1 << i;
            }
            if (s.Kind == Kind.JpStreet)
            {
                Put(0, name(seg));
                return any;
            }
            var a = Ahead(w, seg, node);
            string Goal(ushort arm) => arm == 0 ? "" : Towns.Beyond(w, map, a.Node, arm, Towns.Street)?.Name;
            if (s.Kind == Kind.KrRoads)
            {
                Put(0, a.Left == 0 ? "" : name(a.Left));
                Put(2, Goal(a.Left));
                Put(3, a.Through == 0 ? "" : name(a.Through));
                Put(5, Goal(a.Through));
                Put(6, a.Right == 0 ? "" : name(a.Right));
                Put(8, Goal(a.Right));
                return any;
            }
            // 오른쪽이 없거나 지금 길의 이어짐(꺾이는 길)이면 왼쪽 길
            ushort met = a.Right == 0 || a.Left != 0 && (name(a.Right) ?? "") is var n && (n.Length == 0 || n == name(seg)) ? a.Left : a.Right;
            Put(0, met == 0 ? "" : name(met));
            Put(4, Goal(a.Left));
            Put(5, Goal(a.Through));
            Put(6, Goal(a.Right));
            Put(7, Bearing(w, a.Node, a.Left));
            Put(8, Bearing(w, a.Node, a.Right));
            const int route = 2;
            bool auto = (s.Auto >> route & 1) != 0;
            if (!auto && !force) return any;
            var l = met == 0 ? null : on(met);
            if (l != null && Links.Suits(l, kor, 2)) any |= Links.Follow(s, route, l);
            else if (auto && draft)
            {
                any |= s.Text[route].Length + s.Text[route + 1].Length > 0 || s.Link[route] != 0;
                s.Text[route] = s.Text[route + 1] = "";
                s.Link[route] = 0;
            }
            return any;
        }

        /// <summary>자가 검사(문제 없으면 null): 남쪽에서 북쪽으로 가다 네거리를 만남. 서쪽은 강변로, 동쪽은 새솔로(국도 7호선).</summary>
        internal static string SelfCheck()
        {
            var nodes = new NetNode[6];
            var segs = new NetSegment[6];
            var spots = new[] { Vector3.zero, new Vector3(0f, 0f, -100f), Vector3.zero, new Vector3(-100f, 0f, 0f), new Vector3(0f, 0f, 100f), new Vector3(100f, 0f, 0f) };
            for (int i = 1; i < 6; i++) nodes[i].m_position = spots[i];
            for (ushort i = 1; i < 6; i++)
            {
                if (i == 2) continue;
                segs[i].m_startNode = i;
                segs[i].m_endNode = 2;
                segs[i].m_startDirection = -spots[i].normalized;
                segs[i].m_endDirection = spots[i].normalized;
                segs[i].m_averageLength = 100f;
                nodes[i].AddSegment(i);
                nodes[2].AddSegment(i);
            }
            var w = new Walk(nodes, segs, _ => 3, _ => 2, _ => false);
            var map = new Atlas { Area = p => p.x < -50f ? "강변" : p.x > 50f ? "새솔" : p.z > 50f ? "북항" : "", Toward = (a, b, c, d) => "", Edge = _ => "" };
            string Name(ushort s) => s == 3 ? "강변로" : s == 5 ? "새솔로" : "중앙로";
            var line = new Line { Id = 4, Kind = LineKind.National, No = "7" };
            string Filled(Kind k, out Sign s, bool twice = false)
            {
                s = Sign.New(k);
                Fill(s, w, Name, id => id == 5 ? line : null, map, 1, 2, true, false);
                return twice && Fill(s, w, Name, id => id == 5 ? line : null, map, 1, 2, true, false) ? "되풀이" : string.Join("|", s.Text);
            }
            string t = Filled(Kind.KrStreet, out var street, true);
            if (t != "새솔로|Saesol-ro|n|7|강변|북항|새솔|서W|동E") return "만나는 길 " + t;
            // 오른쪽이 지금 길의 이어짐이면 이름도 노선도 왼쪽 길의 것
            Fill(street, w, s => s == 3 ? "강변로" : "중앙로", id => id == 5 ? line : null, map, 1, 2, true, false);
            if (street.Text[0] != "강변로" || street.Text[3] != "" || street.Link[2] != 0) return "꺾이는 길 " + string.Join("|", street.Text);
            t = Filled(Kind.KrRoads, out var roads);
            if (t != "강변로|Gangbyeon-ro|강변|중앙로|Jungang-ro|북항|새솔로|Saesol-ro|새솔") return "방향 안내 " + t;
            t = Filled(Kind.JpStreet, out _);
            if (!t.StartsWith("중앙로|")) return "이 길 " + t;
            // 손으로 고친 칸(로마자를 고쳐도 그 이름까지)은 둠
            roads.Text[1] = "River";
            Numbers.Untie(roads, 1);
            street.Text[7] = "";
            Numbers.Untie(street, 7);
            if (Fill(roads, w, _ => "딴길", _ => null, map, 1, 2, true, false) && roads.Text[1] != "River" || roads.Text[0] != "강변로" || roads.Text[3] != "딴길") return "손댄 칸 " + string.Join("|", roads.Text);
            Fill(street, w, Name, _ => null, map, 1, 2, true, false);
            return street.Text[7] == "" && street.Text[8] == "동E" && street.Text[3] == "" ? null : "손댄 방향 " + string.Join("|", street.Text);
        }

        /// <summary>자동 채우기가 이름을 비워 둔 까닭(없으면 null).</summary>
        internal static string Gap(Sign s)
        {
            var d = Faces.Defs(s.Kind);
            bool auto = false;
            for (int i = 0; i < d.Length; i++)
            {
                if (d[i].Name != "도로 이름") continue;
                if (s.Text[i].Length > 0) return null;
                auto |= (s.Auto >> i & 1) != 0;
            }
            return !auto ? null : s.Kind == Kind.JpStreet ? "도로 이름: 이 길에 이름이 없어요." : "도로 이름: 앞 교차로를 못 찾았거나 만나는 길에 이름이 없어요.";
        }
    }
}
