using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Roads;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Fixtures
{
    /// <summary>
    /// 시작점에서 커서까지 길을 따라 시설물 자리를 구함. 시작점에서 한 번 퍼져 나가며 재 두면(일방통행 무시) 커서를 움직여도 바로 길이 나옴.
    /// 다른 도로 위로 지나는 곳(교차로 · 갈림길)에서는 끊음. 메인 스레드 전용.
    /// </summary>
    internal sealed class Tracer
    {
        /// <summary>가장 긴 길이(m) · 길을 훑는 간격 · 점(기둥) 간격 · 이보다 짧은 토막은 버림.</summary>
        internal const float Longest = 20000f;
        const float Raw = 2f, Shortest = 8f;
        internal const float Pitch = 4f;
        /// <summary>다른 도로 가장자리에서 비우는 틈.</summary>
        const float Clear = 1f;
        /// <summary>상행 · 하행으로 볼 만큼 나란한 두 길의 가운데 사이(m). 분리대는 맞은편 길에 이만큼 걸쳐도 됨(맞붙은 고속도로).</summary>
        const float Abreast = 45f, Lap = 1f;
        /// <summary>정류장 앞뒤로 비우는 길이(버스 한 대가 서서 문을 다 열 만큼).</summary>
        internal const float Bay = 10f;

        readonly Route route;
        readonly ushort seg;
        readonly float at;
        /// <summary>시작할 때 누른 자리(어느 쪽 가장자리인지)와 길 가운데.</summary>
        readonly Vector3 hit;
        public readonly Vector3 Mid;

        // 마지막으로 구한 것
        public Vector3[][] Runs = new Vector3[0][];
        public float Length;
        public int Cuts;
        public bool Right;
        public string Why = "끝을 누르세요", Place = "";

        public Tracer(ushort seg, Vector3 hit)
        {
            var net = Singleton<NetManager>.instance;
            this.seg = seg;
            this.hit = hit;
            Mid = net.m_segments.m_buffer[seg].GetClosestPosition(hit);
            at = Route.Along(seg, Mid);
            route = new Route(net.m_nodes.m_buffer, net.m_segments.m_buffer, id => Route.Ways(id) == 0 ? 0 : 3, seg, at);
        }

        /// <summary>시작한 구간이 그대로 있음.</summary>
        public bool Alive => Route.Ways(seg) != 0;

        public void Tick() => route.Step(3000);

        /// <summary>여기까지의 자리를 구함. 못 구하면 Why 에 까닭. median = 상행 · 하행 사이, 아니면 길 끝선에서 gap(m) 떨어진 곳. snug = 고가에서는 다리 밖 허공이 아니라 다리 끝에.</summary>
        public void To(ushort end, Vector3 p, bool median, float gap, bool snug)
        {
            Runs = new Vector3[0][];
            Length = 0f;
            Cuts = 0;
            Why = null;
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            if (!Alive) { Why = "시작한 길이 없어졌어요"; return; }
            if (median) end = Same(end, p);
            float to = Route.Along(end, b[end].GetClosestPosition(p)), far = route.Best(end, to, 3, out bool toEnd);
            if (far < 0f) { Why = "길을 찾는 중이에요"; return; }
            if (far == 0f) { Why = "길이 이어지지 않아요"; return; }
            if (far > Longest) { Why = "한 번에 20km까지 그을 수 있어요"; return; }
            var path = route.Path(end, to, toEnd);
            if (path[path.Count - 1].Seg != seg) { Why = "길이 이어지지 않아요"; return; }
            path.Reverse();
            for (int i = 0; i < path.Count; i++) path[i] = new Step { Seg = path[i].Seg, ToEnd = !path[i].ToEnd };
            // 누른 쪽: 가는 쪽의 오른쪽인지
            b[seg].GetClosestPositionAndDirection(hit, out var mid, out var go);
            if (!path[0].ToEnd) go = -go;
            Right = Vector3.Dot(hit - mid, new Vector3(go.z, 0f, -go.x)) >= 0f;
                        if (median) Right = true;
            var raw = Walk(path, to, median, gap, snug);
            var runs = new List<Vector3[]>();
            foreach (var r in raw)
            {
                var e = Even(r);
                if (e == null) continue;
                runs.Add(e);
                for (int i = 1; i < e.Length; i++) Length += Vector3.Distance(e[i - 1], e[i]);
            }
            Runs = runs.ToArray();
            Cuts = Mathf.Max(0, runs.Count - 1);
            if (runs.Count == 0) Why = median ? "맞은편 길이 없거나 너무 짧아요" : "세울 자리가 없거나 너무 짧아요";
            int ways = Route.Ways(seg);
            // 일방통행이면 차가 가는 쪽 기준, 왕복이면 어느 쪽이든 차에게는 바깥쪽
            Place = median ? "가운데" : ways == 3 ? "길 가장자리" : Right == (path[0].ToEnd == (ways == 1)) ? "오른쪽 가장자리" : "왼쪽 가장자리";
        }

        /// <summary>분리대는 상행 · 하행 어느 쪽을 눌러도 되게: 둘레의 일방통행 길 가운데 시작점에서 가장 가깝게 이어지는 것.</summary>
        ushort Same(ushort end, Vector3 p)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            if (Route.Ways(end) == 3) return end;
            float min = float.MaxValue;
            ushort best = end;
            SignTool.Around(p);
            foreach (ushort id in SignTool.around)
            {
                if (Route.Ways(id) is not (1 or 2)) continue;
                var q = b[id].GetClosestPosition(p);
                if (SignTool.Flat(q, p) > Abreast || Mathf.Abs(q.y - p.y) > 4f) continue;
                float far = route.Best(id, Route.Along(id, q), 3, out _);
                if (far <= 0f || far >= min) continue;
                min = far;
                best = id;
            }
            return best;
        }

        List<List<Vector3>> Walk(List<Step> path, float to, bool median, float gap, bool snug)
        {
            var net = Singleton<NetManager>.instance;
            var b = net.m_segments.m_buffer;
            var own = new HashSet<ushort>();
            foreach (var s in path) own.Add(s.Seg);
            var runs = new List<List<Vector3>>();
            List<Vector3> run = null;
            List<ushort> near = new(), beside = new(), joined = new();
            var stops = new List<Vector3>();
            for (int i = 0; i < path.Count; i++)
            {
                stops.Clear();
                // 구간 끝에 있는 정류장은 옆 구간까지 비움
                for (int k = Mathf.Max(0, i - 1); !median && k <= Mathf.Min(path.Count - 1, i + 1); k++) Stops(stops, path[k].Seg);
                ushort id = path[i].Seg;
                bool toEnd = path[i].ToEnd;
                var info = b[id].Info;
                float from = i == 0 ? at : toEnd ? 0f : 1f, end = i == path.Count - 1 ? to : toEnd ? 1f : 0f, len = Mathf.Abs(end - from) * b[id].m_averageLength;
                var c = MapStroke.Road(id);
                bool along = toEnd == ((b[id].m_flags & NetSegment.Flags.Invert) == 0), both = Route.Ways(id) == 3;
                float side = Right == along ? 1f : -1f, half = info.m_halfWidth;
                bool lanes = SignTool.Lanes(info, side, out bool forward, out _, out _, out _, out _, out _);
                float x = median ? Middle(info) * (along ? 1f : -1f) : (half + gap) * (Right ? 1f : -1f);
                Around(near, b[id].m_middlePosition, b[id].m_averageLength * 0.5f + 40f, own);
                // 합류 차로는 늘 일방통행
                beside.Clear();
                foreach (ushort s in near)
                    if (Route.Ways(s) != 3) beside.Add(s);
                int n = Mathf.Max(1, Mathf.CeilToInt(len / Raw));
                for (int k = i == 0 ? 0 : 1; k <= n; k++)
                {
                    float t = Mathf.Lerp(from, end, k / (float)n);
                    Vector3 mid = c.Position(t), go = c.Tangent(t) * (toEnd ? 1f : -1f);
                    go.y = 0f;
                    go.Normalize();
                    var right = new Vector3(go.z, 0f, -go.x);
                    ushort twin = 0;
                    bool ok = !info.m_netAI.IsUnderground();
                    if (ok && median && !both) ok = Twin(near, id, mid, go * (Route.Ways(id) == 1 == toEnd ? 1f : -1f), right, info.m_halfWidth, out x, out twin);
                    joined.Clear();
                    if (ok && !median && lanes)
                    {
                        // 합류 차로가 붙은 곳은 그 바깥 끝에. 폭은 게임이 그리는 옆선에서
                        var dir = along ? go : -go;
                        var rim = SignTool.End(id, mid, dir, along ? right : -right, side, forward ? dir : -dir, beside, joined);
                        x = (rim.Edge + gap) * (Right ? 1f : -1f);
                        half = rim.Half;
                    }
                    float off = snug && !median && Mathf.Abs(x) > half && SignTool.High(mid.y, mid + right * x) ? Mathf.Sign(x) * half : x;
                    var p = mid + right * off;
                    p.y = SignTool.Foot(mid, right, off, half);
                    if (ok) ok = !Covered(near, joined, twin, p, median ? -Lap : Clear);
                    if (ok && stops.Count > 0) ok = !Stopped(stops, mid, go, right, Right ? 1f : -1f);
                    // 꺾인 곳 안쪽에서 뒤로 물러나는 점은 뺌
                    if (ok && run != null && run.Count > 0 && Vector3.Dot(p - run[run.Count - 1], go) < 0.2f) continue;
                    if (!ok) { run = null; continue; }
                    if (run == null || Vector3.Distance(run[run.Count - 1], p) > Raw * 4f) runs.Add(run = new List<Vector3>());
                    run.Add(p);
                }
            }
            return runs;
        }

        /// <summary>이 구간의 버스 정류장들(전차 정류장도).</summary>
        static void Stops(List<Vector3> into, ushort seg)
        {
            var net = Singleton<NetManager>.instance;
            uint lane = net.m_segments.m_buffer[seg].m_lanes;
            for (int i = 0; lane != 0 && i < 64; i++, lane = net.m_lanes.m_buffer[lane].m_nextLane)
            {
                int guard = 0;
                for (ushort n = net.m_lanes.m_buffer[lane].m_nodes; n != 0 && guard++ < 256; n = net.m_nodes.m_buffer[n].m_nextLaneNode)
                    if (net.m_nodes.m_buffer[n].m_transportLine != 0) into.Add(net.m_nodes.m_buffer[n].m_position);
            }
        }

        /// <summary>이 자리의 side 쪽 길가가 정류장 앞임.</summary>
        internal static bool Stopped(List<Vector3> stops, Vector3 mid, Vector3 go, Vector3 right, float side)
        {
            foreach (var s in stops)
            {
                var d = s - mid;
                if (Mathf.Abs(d.y) < 4f && Mathf.Abs(Vector3.Dot(d, go)) < Bay && Vector3.Dot(d, right) * side > 0f && Vector3.Dot(d, right) * side < 40f) return true;
            }
            return false;
        }

        /// <summary>왕복 도로에서 두 방향 차로 묶음 사이의 가운데(차로 자리 기준).</summary>
        static float Middle(NetInfo info)
        {
            float al = float.MaxValue, ar = float.MinValue, bl = float.MaxValue, br = float.MinValue;
            foreach (var l in info.m_lanes)
            {
                if (!SignTool.Car(l)) continue;
                float a = l.m_position - l.m_width * 0.5f, z = l.m_position + l.m_width * 0.5f;
                if ((l.m_finalDirection & NetInfo.Direction.Forward) != 0) { al = Mathf.Min(al, a); ar = Mathf.Max(ar, z); }
                else { bl = Mathf.Min(bl, a); br = Mathf.Max(br, z); }
            }
            return al == float.MaxValue || bl == float.MaxValue ? 0f : al + ar > bl + br ? (al + br) * 0.5f : (ar + bl) * 0.5f;
        }

        /// <summary>이 구간 둘레의 다른 도로(지금 긋는 길과, 갈림 없이 그 길로 이어지는 구간은 뺌).</summary>
        static void Around(List<ushort> into, Vector3 mid, float reach, HashSet<ushort> own)
        {
            into.Clear();
            var net = Singleton<NetManager>.instance;
            var b = net.m_segments.m_buffer;
            SignTool.Around(mid);
            foreach (ushort id in SignTool.around)
            {
                if (own.Contains(id) || Route.Ways(id) == 0 || into.Contains(id) || SignTool.Flat(b[id].m_middlePosition, mid) > reach + b[id].m_averageLength * 0.5f || b[id].Info.m_netAI.IsUnderground()) continue;
                if (Carries(net, b[id].m_startNode, id, own) || Carries(net, b[id].m_endNode, id, own)) continue;
                into.Add(id);
            }
        }

        /// <summary>이 교차로에 도로가 둘뿐이고 나머지 하나가 긋는 길이면 그 길의 이음.</summary>
        static bool Carries(NetManager net, ushort node, ushort id, HashSet<ushort> own)
        {
            int n = 0;
            bool mine = false;
            for (int k = 0; k < 8; k++)
            {
                ushort s = net.m_nodes.m_buffer[node].GetSegment(k);
                if (s == 0 || Route.Ways(s) == 0) continue;
                n++;
                mine |= own.Contains(s);
            }
            return n == 2 && mine;
        }

        /// <summary>다른 길 위임. joined = 한 길로 본 옆 길(그 바깥 끝에 서므로 셈하지 않음).</summary>
        static bool Covered(List<ushort> near, List<ushort> joined, ushort twin, Vector3 p, float gap)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            foreach (ushort id in near)
            {
                if (id == twin || joined.Contains(id)) continue;
                float half = b[id].Info.m_halfWidth;
                if (SignTool.Flat(b[id].m_middlePosition, p) > b[id].m_averageLength * 0.5f + half + gap + 4f) continue;
                var q = b[id].GetClosestPosition(p);
                if (Mathf.Abs(q.y - p.y) < 4f && SignTool.Flat(q, p) < half + gap) return true;
            }
            return false;
        }

        /// <summary>나란히 반대로 가는 길과의 가운데. go = 이 길의 차가 가는 쪽.</summary>
        static bool Twin(List<ushort> near, ushort self, Vector3 mid, Vector3 go, Vector3 right, float half, out float x, out ushort twin)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            float min = Abreast;
            x = 0f;
            twin = 0;
            foreach (ushort id in near)
            {
                int ways = Route.Ways(id);
                if (id == self || ways is not (1 or 2)) continue;
                b[id].GetClosestPositionAndDirection(mid, out var q, out var d);
                if (ways == 2) d = -d;
                float far = SignTool.Flat(q, mid);
                if (far >= min || Mathf.Abs(q.y - mid.y) > 4f || Vector3.Dot(d, go) > -0.9f || Mathf.Abs(Vector3.Dot(q - mid, go)) > 4f) continue;
                min = far;
                twin = id;
                x = (far + half - b[id].Info.m_halfWidth) * 0.5f * (Vector3.Dot(q - mid, right) >= 0f ? 1f : -1f);
            }
            return twin != 0;
        }

        /// <summary>토막을 4m 안팎의 고른 간격으로. 너무 짧으면 null.</summary>
        internal static Vector3[] Even(List<Vector3> p)
        {
            float total = 0f;
            for (int i = 1; i < p.Count; i++) total += Vector3.Distance(p[i - 1], p[i]);
            if (total < Shortest) return null;
            int n = Mathf.Max(2, Mathf.RoundToInt(total / Pitch)), at = 1;
            var all = new Vector3[n + 1];
            float done = 0f;
            for (int k = 0; k <= n; k++)
            {
                float want = total * k / n, len;
                while (done + (len = Vector3.Distance(p[at - 1], p[at])) < want && at < p.Count - 1)
                {
                    done += len;
                    at++;
                }
                all[k] = Vector3.Lerp(p[at - 1], p[at], len > 0f ? (want - done) / len : 0f);
            }
            return all;
        }
    }
}
