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
        public string Read(bool korean) => Roman.Length > 0 ? Roman : Reading.Roman(Name, korean);
        public static Town Of(Place p) => p == null || p.Name.Trim().Length == 0 ? null : new Town { Name = p.Name.Trim(), Roman = p.Roman.Trim() };
    }

    /// <summary>길을 앞으로 따라가며 지명 찾기: 고속도로는 다음 분기점 · 나들목, 일반도로는 다음 구역. 게임 밖에서도 검사.</summary>
    internal static class Towns
    {
        /// <summary>앞의 분기점 · 나들목과 그 갈림목.</summary>
        internal struct Stop { public Place Place; public ushort Node; }

        const float Far = 30000f;

        /// <summary>seg 로 node 에 닿은 뒤 고속도로 본선을 따라 만나는 이름 있는 곳을 가까운 차례로 most 곳까지.</summary>
        internal static List<Stop> Ahead(Walk w, Func<ushort, Place> of, ushort seg, ushort node, int most, Place skip = null)
        {
            var all = new List<Stop>();
            float far = 0f;
            for (int i = 0; i < 400 && seg != 0 && w.Fast(seg) && far < Far && all.Count < most; i++)
            {
                if (w.Fork(node, seg) == seg)
                {
                    var p = of(node);
                    // 지난 곳을 또 만나면(고리 길) 넣지 않음
                    if (p != null && p != skip && p.Kind is PlaceKind.Jct or PlaceKind.Ic && p.Name.Trim().Length > 0 && !all.Exists(s => s.Place == p)) all.Add(new Stop { Place = p, Node = node });
                }
                seg = w.Next(node, seg);
                if (seg == 0) break;
                node = w.Other(seg, node);
                far += w.Length(seg);
            }
            return all;
        }

        /// <summary>node 에서 seg 로 나가 처음 만나는 곳(지금 이 갈림목은 뺌).</summary>
        internal static Town First(Walk w, Func<ushort, Place> of, ushort node, ushort seg, Place skip)
        {
            if (seg == 0) return null;
            var all = Ahead(w, of, seg, w.Other(seg, node), 1, skip);
            return all.Count > 0 ? Town.Of(all[0].Place) : null;
        }

        /// <summary>node 에서 seg 로 나가 3km 안에서 처음 들어서는 다른 구역(area = 그 자리의 구역 이름, 없으면 빈 글).</summary>
        internal static Town District(Walk w, Func<Vector3, string> area, ushort node, ushort seg)
        {
            string here = area(w.Pos(node));
            float far = 0f;
            for (int i = 0; i < 64 && seg != 0 && far < 3000f; i++)
            {
                node = w.Other(seg, node);
                far += w.Length(seg);
                string name = area(w.Pos(node));
                if (name.Length > 0 && name != here) return new Town { Name = name };
                seg = w.Next(node, seg);
            }
            return null;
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
                        on.Add(new KeyValuePair<float, Place>(at, p));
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
