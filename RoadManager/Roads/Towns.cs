using System;
using System.Collections.Generic;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>안내판에 적을 앞쪽 지명. 로마자가 비면 이름을 읽어 채움.</summary>
    internal sealed class Town
    {
        public string Name = "", Roman = "";
        /// <summary>그다음 지명(둘째 줄에 적음).</summary>
        public Town Then;
        public string Read(bool korean) => Roman.Length > 0 ? Roman : Reading.Roman(Name, korean);
        public static Town Of(Place p) => p == null || p.Name.Trim().Length == 0 ? null : new Town { Name = p.Name.Trim(), Roman = p.Roman.Trim() };
    }

    /// <summary>이름 있는 분기점 · 나들목이 없을 때 지명을 찾을 곳. 이름이 없으면 모두 빈 글.</summary>
    internal sealed class Atlas
    {
        /// <summary>그 자리의 구역.</summary>
        public Func<Vector3, string> Area;
        /// <summary>from 에서 to 쪽의 가장 가까운 구역(뒤의 두 이름은 뺌).</summary>
        public Func<Vector3, Vector3, string, string, string> Toward;
        /// <summary>길이 도시 밖으로 나가는 교차로면 손으로 적은 외부 연결 이름.</summary>
        public Func<ushort, string> Edge;
    }

    /// <summary>길을 앞으로 따라가며 지명 찾기: 고속도로는 다음 분기점 · 나들목, 일반도로는 다음 구역. 게임 밖에서도 검사.</summary>
    internal static class Towns
    {
        /// <summary>앞의 분기점 · 나들목과 그 갈림목, 거기로 들어오는 구간.</summary>
        internal struct Stop { public Place Place; public ushort Node, Seg; }

        /// <summary>앞으로 찾아 볼 거리(m): 고속도로 · 일반도로.</summary>
        const float Far = 30000f;
        internal const float Street = 3000f;

        /// <summary>seg 로 node 에 닿은 뒤 고속도로 본선을 따라 만나는 이름 있는 곳을 가까운 차례로 most 곳까지.</summary>
        internal static List<Stop> Ahead(Walk w, Func<ushort, Place> of, ushort seg, ushort node, int most, Place skip = null)
        {
            var all = new List<Stop>();
            float far = 0f;
            bool on = false;
            for (int i = 0; i < 400 && seg != 0 && far < Far && all.Count < most; i++)
            {
                // 연결로를 보통 도로로 만든 곳도 있어, 고속도로에 오르기 전에는 조금 더 가 봄
                if (w.Fast(seg)) on = true;
                else if (on || i >= 40) break;
                if (w.Fork(node, seg) == seg)
                {
                    var p = of(node);
                    // 지난 곳을 또 만나면(고리 길) 넣지 않음
                    if (p != null && p != skip && p.Name.Trim() != skip?.Name.Trim() && p.Kind is PlaceKind.Jct or PlaceKind.Ic && p.Name.Trim().Length > 0 && !all.Exists(s => s.Place == p)) all.Add(new Stop { Place = p, Node = node, Seg = seg });
                }
                seg = w.Next(node, seg);
                if (seg == 0) break;
                node = w.Other(seg, node);
                far += w.Length(seg);
            }
            return all;
        }

        /// <summary>node 에서 seg 로 나가 처음 만나는 곳과 그다음 곳(지금 이 갈림목은 뺌). 없으면 그쪽의 구역.</summary>
        internal static Town First(Walk w, Func<ushort, Place> of, ushort node, ushort seg, Place skip, Atlas map = null)
        {
            if (seg == 0) return null;
            var all = Ahead(w, of, seg, w.Other(seg, node), 2, skip);
            if (all.Count == 0) return Beyond(w, map, node, seg, Far, skip?.Name.Trim());
            var t = Roads.Town.Of(all[0].Place);
            if (all.Count > 1 && all[1].Place.Name.Trim() != t.Name) t.Then = Roads.Town.Of(all[1].Place);
            return t;
        }

        /// <summary>이정표에 적을 곳: 이름 있는 분기점 · 나들목을 앞세우고, 모자라면 길이 지나는 구역과 도시 밖 이름을 더해 가까운 차례로.</summary>
        internal static List<Stop> Listed(Walk w, Func<ushort, Place> of, Atlas map, ushort seg, ushort node, int most)
        {
            var all = Ahead(w, of, seg, node, most);
            if (map == null || all.Count >= most) return all;
            var rows = new List<Stop>();
            var seen = new HashSet<string> { "", map.Area(w.Pos(w.Other(seg, node))) };
            foreach (var s in all) seen.Add(s.Place.Name.Trim());
            int named = 0, room = most - all.Count;
            float far = 0f;
            for (int i = 0; i < 400 && far < Far && rows.Count < most; i++)
            {
                ushort next = w.Next(node, seg);
                if (named < all.Count && all[named].Node == node) rows.Add(all[named++]);
                else if (rows.Count - named < room)
                {
                    string name = map.Area(w.Pos(node));
                    if (next == 0 && !(name.Length > 0 && !seen.Contains(name))) name = map.Edge(node);
                    // 바로 앞의 구역은 이미 온 셈
                    if (seen.Add(name) && far > 500f) rows.Add(new Stop { Place = new Place { Kind = PlaceKind.Ic, Name = name }, Node = node });
                }
                if (next == 0) break;
                seg = next;
                node = w.Other(seg, node);
                far += w.Length(seg);
            }
            while (named < all.Count) rows.Add(all[named++]);
            return rows;
        }

        /// <summary>node 에서 seg 로 나가 reach(m) 안에서 처음 들어서는 다른 구역, 없으면 길 끝의 도시 밖 이름, 그것도 없으면 그 방향의 가장 가까운 구역. but = 뺄 이름.</summary>
        internal static Town Beyond(Walk w, Atlas map, ushort node, ushort seg, float reach, string but = null)
        {
            if (map == null || seg == 0) return null;
            var from = w.Pos(node);
            string here = map.Area(from);
            float far = 0f;
            for (int i = 0; i < 400 && seg != 0 && far < reach; i++)
            {
                node = w.Other(seg, node);
                far += w.Length(seg);
                string name = map.Area(w.Pos(node));
                if (name.Length > 0 && name != here && name != but) return new Town { Name = name };
                seg = w.Next(node, seg);
            }
            string end = map.Edge(node);
            if (end.Length == 0 || end == but) end = map.Toward(from, w.Pos(node), here, but);
            return end.Length > 0 ? new Town { Name = end } : null;
        }

        /// <summary>
        /// 고속도로 노선의 기점부터 분기점 · 나들목에 차례로 번호를 붙임. 손으로 고친 곳은 번호가 빈 것만 채움. 번호가 바뀐 곳을 돌려줌.
        /// 하행에만 있는 갈림목도 상행 길의 가까운 자리로 차례를 정함.
        /// </summary>
        internal static List<Place> Count(Walk w, Func<ushort, Place> of, IEnumerable<Line> lines)
        {
            var other = new List<Place>();
            var done = new HashSet<Place>();
            foreach (var l in lines)
            {
                if (l.Kind != LineKind.Highway) continue;
                var on = new List<KeyValuePair<float, Place>>();
                var main = l.There.Steps.Length > 0 ? l.There : l.Back;
                foreach (var path in new[] { l.There, l.Back })
                    foreach (var s in path.Steps)
                    {
                        var p = of(w.Head(s.Seg, s.ToEnd));
                        if (p == null || p.Kind is not (PlaceKind.Jct or PlaceKind.Ic) || on.Exists(o => o.Value == p)) continue;
                        float min = float.MaxValue, at = 0f, far = 0f;
                        foreach (var m in main.Steps)
                        {
                            far += w.Length(m.Seg);
                            float d = (w.Pos(w.Head(m.Seg, m.ToEnd)) - p.At).sqrMagnitude;
                            if (d < min) { min = d; at = far; }
                        }
                        on.Add(new KeyValuePair<float, Place>(main == l.There ? at : -at, p)); // 거꾸로 가는 길만 있으면 기점이 끝
                    }
                on.Sort((a, b) => a.Key.CompareTo(b.Key));
                for (int i = 0; i < on.Count; i++)
                {
                    var p = on[i].Value;
                    // 두 노선이 만나는 분기점은 먼저 그은 노선의 번호
                    if (!done.Add(p) || p.Edited && p.No.Trim().Length > 0 || p.No == (i + 1).ToString()) continue;
                    p.No = (i + 1).ToString();
                    other.Add(p);
                }
            }
            return other;
        }
    }
}
