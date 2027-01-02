using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;

namespace RoadManager.Signs
{
    /// <summary>한 벌에서 한 자리. Sign 이 null 이면 못 세우는 자리(Why = 까닭).</summary>
    internal sealed class Site
    {
        public int No;
        public string Name, Where, Why;
        public Sign Sign;
        /// <summary>판의 칸마다 한 벌 글의 칸 번호(−1 = 비움).</summary>
        public int[] Map;
        /// <summary>갈라지는 쪽이 오른쪽 · 방향 안내판에서 고속도로 쪽(−1 · 0 · 1).</summary>
        public bool Right;
        public int Arm;
    }

    /// <summary>
    /// 한 벌 세우기: 갈라지는 곳이나 들어가는 길을 받아 판마다 자리를 잡고 글을 나눠 넣음.
    /// 거리는 갈림목에서 도로를 따라 거슬러 잰 자리이고, 판은 그 갈림목까지 거리를 계속 잼(Sign.Goal). 메인 스레드 전용.
    /// </summary>
    internal static class Bundle
    {
        static readonly int[] krAhead = { 6, 7, 2, 3, 4, 5, 0, 1 }, krOut = { 0 },
            jpGore = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 0, 1, 2 }, jpAhead = { 13, 14, 10, 11, 12, 3, 4, 5, 6, 7, 8, 9, 1, 2 }, jpAheadRight = { 13, 14, 10, 11, 12, 3, 4, 5, 8, 9, 6, 7, 1, 2 }, jpMiles = { 0, -1, -1, 1, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 }, jpMilesRoad = { 3, 4, 5, 1, 2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 },
            krEntry = { -1, 2, 3, 11, 12, 6, 7, -1 }, krFork = { 8, 9, 10, 11, 12, -1, -1, 4, 5, 6, 7, -1 }, jpEnter = { 3, 4, 5, 0, 1, 2, -1 }, jpFork = { 6, 7, 8, 9, 10, -1, -1, 11, 12, 13, 14, 15, -1, -1, -1 };

        static Walk walk;

        internal static void Clear() => walk = null;

        internal static Walk Roads()
        {
            if (walk != null) return walk;
            var net = Singleton<NetManager>.instance;
            var b = net.m_segments.m_buffer;
            return walk = new Walk(net.m_nodes.m_buffer, b, Route.Ways, id => Cars(b[id].Info), id => (b[id].Info.m_netAI as RoadBaseAI)?.m_highwayRules ?? false);
        }

        static int Cars(NetInfo info)
        {
            int n = 0;
            foreach (var l in info.m_lanes)
                if (SignTool.Car(l)) n++;
            return n;
        }

        /// <summary>누른 자리에서 가까운 갈라지는 곳. 들어오는 구간을 돌려주고 없으면 0.</summary>
        internal static ushort Fork(Walk w, ushort seg, Vector3 at, out ushort node)
        {
            var net = Singleton<NetManager>.instance;
            node = net.m_segments.m_buffer[seg].m_startNode;
            ushort other = net.m_segments.m_buffer[seg].m_endNode;
            if (SignTool.Flat(net.m_nodes.m_buffer[other].m_position, at) < SignTool.Flat(net.m_nodes.m_buffer[node].m_position, at)) node = other;
            ushort into = w.Fork(node, seg);
            if (into != 0) return into;
            node = w.Other(seg, node);
            return w.Fork(node, seg);
        }

        /// <summary>커서 밑의 길에 한 벌을 세울 수 있으면 null 과 짚을 자리, 아니면 까닭.</summary>
        internal static string Find(bool gate, ushort seg, Vector3 at, out Vector3 spot)
        {
            var w = Roads();
            spot = at;
            ushort node;
            if (gate)
            {
                string why = w.Enter(seg, out var g);
                if (why != null) return why;
                node = g.Node;
            }
            else if (Fork(w, seg, at, out node) == 0) return "고속도로가 갈라지는 곳을 누르세요";
            spot = Singleton<NetManager>.instance.m_nodes.m_buffer[node].m_position;
            return null;
        }

        internal static Site[] Plan(bool gate, bool japan, Sign form, ushort seg, Vector3 at, SignTool tool)
        {
            var sites = gate ? Entrance(japan, seg, tool) : Exit(japan, seg, at, tool);
            foreach (var s in sites) Write(s, form);
            return sites;
        }

        static Site[] Exit(bool japan, ushort seg, Vector3 at, SignTool tool)
        {
            var w = Roads();
            ushort into = Fork(w, seg, at, out ushort node);
            if (into == 0) return new Site[0];
            ushort through = w.Next(node, into), exit = w.Next(node, into, through);
            bool right = w.Right(node, through, exit);
            var goal = new Dest { Set = true, At = Point(w.Near(node, into, 2f), out _) };
            var list = new List<Site>();
            void Add(string name, string where, Kind kind, float d, bool measure)
            {
                var site = new Site { No = 5 - list.Count, Name = name, Where = where, Right = right };
                list.Add(site);
                Walk.Spot spot;
                if (d < 100f) spot = w.Near(node, into, d);
                else if (!w.Back(node, into, d, true, out spot)) { site.Why = "길이 모자라요"; return; }
                var s = Sign.New(kind);
                if (measure)
                {
                    s.Goal = goal;
                    s.Ahead = Faces.Gantry(kind);
                    s.Distance = d < 100f ? 0 : SignTool.Round(d);
                }
                if (Faces.Miles(kind)) s.To[0] = new Dest { Set = true, At = goal.At, Distance = SignTool.Round(d) };
                Stand(site, s, spot, right, tool);
            }
            if (japan)
            {
                Add("갈림목", "갈라지는 곳", Kind.JpGantry, 15f, false);
                Add("500m 앞", "500m", Kind.JpGantry, 500f, true);
                Add("예고", "1km", Kind.JpAhead, 1000f, true);
                Add("예고", "2km", Kind.JpAhead, 2000f, true);
                Add("거리표", "2.6km", Kind.JpMiles, 2600f, false);
            }
            else
            {
                var gore = new Site { No = 5, Name = "나가는 곳", Where = "갈라지는 끝", Right = right };
                list.Add(gore);
                Gore(gore, w, node, through, exit);
                Add("출구점", "나가는 차로 시작", Kind.KrAhead, 40f, true);
                Add("출구점 예고", "150m", Kind.KrAhead, 150f, true);
                Add("출구 예고", "1km", Kind.KrAhead, 1000f, true);
                Add("출구 예고", "2km", Kind.KrAhead, 2000f, true);
            }
            return list.ToArray();
        }

        static Site[] Entrance(bool japan, ushort seg, SignTool tool)
        {
            var w = Roads();
            if (w.Enter(seg, out var g) != null) return new Site[0];
            float turn = w.Turn(g.Node, g.From, g.Ramp);
            var guide = new Site { No = 1, Name = japan ? "방향 안내판" : "방향 예고", Where = "교차로 앞" };
            if (w.Guide(g, out var spot, out guide.Arm)) Stand(guide, Sign.New(japan ? Kind.JpGuide : Kind.KrGuide), spot, turn >= 0f, tool);
            else guide.Why = "길이 모자라요";
            var enter = new Site { No = 2, Name = japan ? "입구" : "진입부", Where = "들어가는 곳", Right = Mathf.Abs(turn) < 1f ? !LeftHand : turn > 0f };
            Stand(enter, Sign.New(japan ? Kind.JpEnter : Kind.KrEntry), w.Near(g.Node, g.From, 30f), enter.Right, tool);
            var fork = new Site { No = 3, Name = "갈림목", Where = "들어간 뒤 갈라지는 곳" };
            if (g.ForkNode != 0)
            {
                ushort through = w.Next(g.ForkNode, g.ForkSeg), exit = w.Next(g.ForkNode, g.ForkSeg, through);
                fork.Right = w.Right(g.ForkNode, through, exit);
                Stand(fork, Sign.New(japan ? Kind.JpGantry : Kind.KrGantry), w.Near(g.ForkNode, g.ForkSeg, 15f), fork.Right, tool);
            }
            else fork.Why = "갈라지는 곳이 없어요";
            return new[] { guide, enter, fork };
        }

        // ---------------- 자리

        static bool LeftHand => Singleton<SimulationManager>.instance.m_metaData.m_invertTraffic == SimulationMetaData.MetaBool.True;

        /// <summary>길 가운데 자리와 차가 가는 쪽(수평).</summary>
        static Vector3 Point(Walk.Spot s, out Vector3 go)
        {
            ref var seg = ref Singleton<NetManager>.instance.m_segments.m_buffer[s.Seg];
            bool toEnd = seg.m_endNode == s.Node;
            float t = Mathf.Clamp01(s.Left / Mathf.Max(1f, seg.m_averageLength));
            var c = MapStroke.Road(s.Seg);
            go = c.Tangent(toEnd ? 1f - t : t);
            if (!toEnd) go = -go;
            go.y = 0f;
            go.Normalize();
            return c.Position(toEnd ? 1f - t : t);
        }

        /// <summary>길 가장자리에 세움. 왕복 도로에서는 차가 다니는 쪽에만.</summary>
        static void Stand(Site site, Sign s, Walk.Spot spot, bool right, SignTool tool)
        {
            var info = Singleton<NetManager>.instance.m_segments.m_buffer[spot.Seg].Info;
            if (info.m_netAI.IsUnderground()) { site.Why = "터널 안이에요"; return; }
            if (Route.Ways(spot.Seg) == 3) right = !LeftHand;
            var mid = Point(spot, out var go);
            site.Why = tool.Snap(s, mid + new Vector3(go.z, 0f, -go.x) * (right ? info.m_halfWidth : -info.m_halfWidth), spot.Seg);
            if (site.Why == null && Vector3.Dot(Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.forward, go) < 0f) site.Why = "세울 자리가 없어요";
            if (site.Why == null) site.Sign = s;
        }

        /// <summary>나가는 곳: 두 길이 판 하나 설 만큼 벌어진 첫 자리의 가운데.</summary>
        static void Gore(Site site, Walk w, ushort node, ushort through, ushort exit)
        {
            site.Why = Nose(w, node, through, exit, 3f, out var at, out float yaw, out float road, out float shelf);
            if (site.Why != null) return;
            foreach (var o in SignSave.All)
                if (SignTool.Flat(o.Spot, at) < 3f && Mathf.Abs(o.Spot.y - at.y) < 6f) { site.Why = "표지판과 겹쳐요"; return; }
            site.Sign = Sign.New(Kind.KrOut);
            site.Sign.At = at;
            site.Sign.ExitLeft = !site.Right;
            site.Sign.Yaw = yaw;
            site.Sign.FootL = Mathf.Max(0f, road - at.y);
            site.Sign.ShelfL = site.Sign.ShelfR = shelf;
        }

        /// <summary>양쪽에 판을 단 기둥을 이 길이 갈라지는 끝에 맞춤. 놓을 수 없으면 까닭.</summary>
        internal static string Nose(Sign s, ushort seg, Vector3 hit)
        {
            var w = Roads();
            ushort into = Fork(w, seg, hit, out ushort node);
            if (into == 0) return "고속도로가 갈라지는 곳을 누르세요";
            ushort through = w.Next(node, into), exit = w.Next(node, into, through);
            string why = Nose(w, node, through, exit, 1.8f, out var at, out float yaw, out float road, out float shelf);
            if (why != null) return why;
            s.At = at;
            s.Yaw = yaw;
            s.Left = s.ExitLeft = !w.Right(node, through, exit);
            s.FootL = Mathf.Max(0f, road - at.y);
            s.ShelfL = s.ShelfR = shelf;
            return null;
        }

        /// <summary>이 판이 가리키는 앞의 갈림목에서 왼쪽으로 나가는지. 8km 안에 갈림목이 없으면 기둥이 선 쪽.</summary>
        internal static bool LeftExit(Sign s, ushort seg, bool toEnd)
        {
            var w = Roads();
            ref var b = ref Singleton<NetManager>.instance.m_segments.m_buffer[seg];
            ushort node = toEnd ? b.m_endNode : b.m_startNode;
            ushort into = seg;
            // 나가는 곳은 갈라진 뒤의 길에 서므로 거슬러서(Numbers.Fill 과 같은 차례)
            if (s.Kind == Kind.KrOut && !(w.Fork(node, seg) == seg && SignTool.Flat(w.Pos(node), s.Spot) < 150f) && Into(w, ref into, out ushort gore))
            {
                seg = into;
                node = gore;
            }
            else if (!w.Ahead(ref seg, ref node, s.Goal)) return s.Left;
            ushort through = w.Next(node, seg);
            return !w.Right(node, through, w.Next(node, seg, through));
        }

        /// <summary>갈라지는 끝에 선 것이 가리키는 갈림목 바로 앞의 길 가장자리(문형이나 한쪽 기둥으로 바꿀 때).</summary>
        internal static bool Before(Sign s, ref ushort seg, out Vector3 at)
        {
            at = s.At;
            var w = Roads();
            if (!Into(w, ref seg, out ushort node)) return false;
            var mid = Point(w.Near(node, seg, 15f), out var go);
            float half = Singleton<NetManager>.instance.m_segments.m_buffer[seg].Info.m_halfWidth;
            at = mid + new Vector3(go.z, 0f, -go.x) * (s.Left ? -half : half);
            return true;
        }

        /// <summary>이미 갈라진 뒤의 길에서 갈림목까지 거슬러 가, 들어오는 구간과 그 교차로를 찾음.</summary>
        internal static bool Into(Walk w, ref ushort seg, out ushort node)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            node = 0;
            for (int i = 0; i < 8 && seg != 0; i++)
            {
                node = (Route.Ways(seg) & 1) != 0 ? b[seg].m_startNode : b[seg].m_endNode;
                ushort into = w.Fork(node, 0);
                if (into != 0)
                {
                    seg = into;
                    return true;
                }
                seg = w.Before(node, seg);
            }
            return false;
        }

        // 대어 보는 동안 매 프레임 불려 목록을 다시 씀
        static readonly List<Vector4> main = new(), side = new();

        /// <summary>두 길의 가장자리가 need 만큼 벌어진 첫 자리의 가운데. road = 두 길 가운데 높은 쪽의 높이, shelf = 고가면 두 다리에 걸칠 받침의 반 길이.</summary>
        static string Nose(Walk w, ushort node, ushort through, ushort exit, float need, out Vector3 at, out float yaw, out float road, out float shelf)
        {
            at = Vector3.zero;
            yaw = road = shelf = 0f;
            Trace(w, node, through, 260f, main);
            Trace(w, node, exit, 160f, side);
            for (int i = 1; i < side.Count; i++)
            {
                Vector3 p = side[i];
                int near = 0;
                float min = float.MaxValue;
                for (int k = 0; k < main.Count; k++)
                {
                    float d = SignTool.Flat(p, main[k]);
                    if (d < min) { min = d; near = k; }
                }
                Vector3 q = main[near];
                if (min - side[i].w - main[near].w < need) continue;
                at = Vector3.Lerp(p, q, (side[i].w + min - main[near].w) * 0.5f / min);
                float ground = Singleton<TerrainManager>.instance.SampleDetailHeight(at);
                road = Mathf.Max(p.y, q.y);
                bool high = SignTool.High(road, at);
                // 고가 사이에서는 받침이 두 다리에 걸치므로 높이가 더 비슷해야 함
                if (Mathf.Abs(p.y - q.y) > (high ? 1.5f : 3f) || ground - p.y > 3f) return "갈라진 두 길의 높이가 달라요";
                if (high) shelf = (min - side[i].w - main[near].w) * 0.5f;
                var go = (Vector3)main[Mathf.Min(near + 1, main.Count - 1)] - (Vector3)main[Mathf.Max(near - 1, 0)];
                at.y = high ? road : ground;
                yaw = Mathf.Atan2(go.x, go.z) * Mathf.Rad2Deg;
                return null;
            }
            return "두 길이 벌어지는 곳이 없어요";
        }

        /// <summary>교차로에서 seg 로 나가 5m 마다의 자리(w = 그 도로의 반 폭).</summary>
        static void Trace(Walk w, ushort node, ushort seg, float far, List<Vector4> all)
        {
            const float Step = 5f;
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            all.Clear();
            float at = 0f;
            for (int i = 0; i < 32 && seg != 0; i++)
            {
                var c = MapStroke.Road(seg);
                bool toEnd = b[seg].m_startNode == node;
                float len = Mathf.Max(1f, b[seg].m_averageLength);
                for (; at < len; at += Step, far -= Step)
                {
                    if (far < 0f) return;
                    var p = c.Position(toEnd ? at / len : 1f - at / len);
                    all.Add(new Vector4(p.x, p.y, p.z, b[seg].Info.m_halfWidth));
                }
                at -= len;
                node = w.Other(seg, node);
                seg = w.Next(node, seg);
            }
        }

        // ---------------- 글

        /// <summary>한 벌의 글을 이 자리의 판에 나눠 넣음(글을 고칠 때마다).</summary>
        internal static void Write(Site site, Sign form)
        {
            var s = site.Sign;
            if (s == null) return;
            site.Map = Pick(site, form);
            var defs = Faces.Defs(s.Kind);
            var from = Faces.Defs(form.Kind);
            int key = Places.Key(s.Kind);
            s.Place = key >= 0 && site.Map[key] >= 0 ? form.Place : 0; // 이름판을 비우는 판(입구 세트의 갈림목)은 잇지 않음
            // 끈 것도 그대로. 같은 글이 이 판에서는 다른 스위치에 딸렸으면(번호 ↔ 노선 표시) 보일 글을 가리지 않게 풀고, 숨길 글은 비움
            s.Off = form.Off & Faces.Parts(s.Kind);
            for (int i = 0; i < defs.Length; i++)
                if (site.Map[i] >= 0 && !form.Hides(site.Map[i])) s.Off &= ~Faces.Owns(s.Kind)[i];
            s.Auto = 0; // 비운 칸도 이 틀에서 정한 것
            for (int i = 0; i < defs.Length; i++)
            {
                int k = site.Map[i];
                if (k >= 0 && form.Hides(k) && !s.Hides(i)) k = -1;
                s.Text[i] = k < 0 ? "" : form.Text[k];
                // 노선 연결도 그대로: 묶음의 첫 칸끼리
                s.Link[i] = k >= 0 && Links.Slot(defs, i) > 0 && Links.Slot(from, k) == Links.Slot(defs, i) ? form.Link[k] : 0;
                if (defs[i].Type == Field.Turn) s.Text[i] = site.Right ? "r" : "l";
            }
            // 일본 방향 안내판은 IC 로 끝나는 지명을 녹색 상자로 그림
            if (s.Kind == Kind.JpGuide && site.Arm != 0)
            {
                int i = site.Arm < 0 ? 6 : 12;
                if (s.Text[i].Length > 0 && !s.Text[i].EndsWith("IC")) s.Text[i] += "IC";
            }
        }

        /// <summary>세트의 글을 적는 화면에 보일 판들: 이 글이 모두 한 번은 나오게.</summary>
        internal static Site[] Shown(bool gate, bool japan, Sign form)
        {
            var kinds = gate ? japan ? new[] { Kind.JpEnter, Kind.JpGantry } : new[] { Kind.KrGuide, Kind.KrEntry, Kind.KrGantry } : new[] { japan ? Kind.JpGantry : Kind.KrAhead };
            return System.Array.ConvertAll(kinds, k =>
            {
                var site = new Site { Sign = Sign.New(k), Right = true };
                Write(site, form);
                return site;
            });
        }

        static int[] Pick(Site site, Sign form)
        {
            bool gate = form.Kind is Kind.KrGateSet or Kind.JpGateSet;
            switch (site.Sign.Kind)
            {
                case Kind.KrAhead: return krAhead;
                case Kind.KrOut: return krOut;
                case Kind.KrEntry: return krEntry;
                case Kind.KrGantry:
                case Kind.KrExitPole: return krFork;
                case Kind.JpEnter: return jpEnter;
                // 분기점이면 번호 자리에 갈아탈 고속도로를
                case Kind.JpMiles: return form.Text[4].Length > 0 && !form.Hides(4) && (form.Text[1].EndsWith("JCT.") || form.Text[1].EndsWith("JCT") || form.Text[1].EndsWith("분기점")) ? jpMilesRoad : jpMiles;
                // 오른쪽으로만 갈라지면 하나뿐인 지명을 오른쪽에
                case Kind.JpAhead: return site.Right && (form.Text[8].Length == 0 || form.Hides(8)) ? jpAheadRight : jpAhead;
                case Kind.JpGantry:
                case Kind.JpExitPole: return gate ? jpFork : jpGore;
            }
            var map = new int[Faces.Defs(site.Sign.Kind).Length];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            // 방향 안내판: 고속도로 쪽 한 방향만 채우고 나머지는 세운 뒤 눌러서 적음
            if (site.Sign.Kind == Kind.KrGuide)
                for (int i = 0, at = site.Arm < 0 ? 0 : site.Arm > 0 ? 10 : 4; i < 4; i++) map[at + i] = i;
            else if (site.Arm == 0) { map[4] = 4; map[5] = 5; }
            else { map[site.Arm < 0 ? 6 : 12] = 1; map[site.Arm < 0 ? 7 : 13] = 2; }
            return map;
        }
    }
}
