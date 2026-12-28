using System;
using ColossalFramework;
using ColossalFramework.Math;
using ColossalFramework.UI;
using CSModernUX;
using UnityEngine;

namespace RoadManager.Signs
{
    /// <summary>안내판을 길 가장자리에 붙여 놓는 도구. 왼쪽 클릭 = 놓기 · 고르기, 오른쪽 클릭 · Esc = 그만두기.</summary>
    internal sealed class SignTool : ToolBase
    {
        /// <summary>길에서 이만큼(m) 안이면 끝선에 붙음.</summary>
        const float Near = 12f;
        /// <summary>끝선에서 기둥까지(m): 차로 위로 나온 기둥 · 문형.</summary>
        const float PostGap = 0.4f, GantryGap = 0.9f;
        /// <summary>기둥 가운데에서 판 안쪽 끝까지(m).</summary>
        const float PanelGap = 0.45f;

        /// <summary>기둥에서 판 가운데까지: 판은 기둥 바로 옆에서 시작.</summary>
        internal static float ReachOf(Kind k, float room) => Mathf.Min(k == Kind.KrGuide ? 3.9f : 3.4f, room) * 0.5f + PanelGap;

        /// <summary>대어 보는 안내판(null = 고르기).</summary>
        public Sign Draft;
        public Sign Hover;
        /// <summary>놓을 수 없는 까닭(놓을 수 있으면 null).</summary>
        public string Why;
        /// <summary>한 번이라도 자리를 잡음(잡기 전에는 그리지 않음).</summary>
        public bool Placed;

        Vector3 edgeA, edgeB, edgeC, edgeD;

        protected override void OnToolUpdate()
        {
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "안내판 도구");
            }
        }

        void Tick()
        {
            if (InputBlocker.BlocksMap(m_toolController.IsInsideUI) || GUIUtility.hotControl != 0 || CSModernUX.Draw.Holding) return;
            var cam = Camera.main;
            if (cam == null) return;
            var input = new RaycastInput(cam.ScreenPointToRay(Input.mousePosition), cam.farClipPlane)
            {
                m_netService = new RaycastService(ItemClass.Service.Road, ItemClass.SubService.None, ItemClass.Layer.Default),
                m_ignoreSegmentFlags = NetSegment.Flags.None,
            };
            if (!RayCast(input, out var hit)) return;
            Hover = null;
            if (Draft == null)
            {
                float best = 6f;
                foreach (var s in SignSave.All)
                {
                    float d = Flat(s.At, hit.m_hitPos);
                    if (Faces.Gantry(s.Kind)) d = Mathf.Min(Flat(Post(s, false), hit.m_hitPos), Flat(Post(s, true), hit.m_hitPos));
                    if (d < best) { best = d; Hover = s; }
                }
                if (Hover != null && Input.GetMouseButtonDown(0)) Editor.Pick(Hover);
            }
            else
            {
                ushort seg = hit.m_netSegment != 0 ? hit.m_netSegment : Nearest(hit.m_hitPos);
                Why = seg == 0 ? "길에서 멀어요" : Snap(Draft, hit.m_hitPos, seg);
                if (seg != 0) Placed = true;
                if (Input.GetMouseButtonDown(0) && Placed)
                {
                    if (Why == null) Editor.Put();
                    else Toast.Show(Why, ToastKind.Info);
                }
            }
            if (Input.GetMouseButtonDown(1)) Editor.Back();
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        static Vector3 Post(Sign s, bool right) => s.At + Quaternion.Euler(0f, s.Yaw, 0f) * new Vector3(right ? s.PostR : s.PostL, 0f, 0f);

        static ushort Nearest(Vector3 p)
        {
            var net = Singleton<NetManager>.instance;
            ushort best = 0;
            float min = Near;
            int cx = (int)(p.x / 64f + 135f), cz = (int)(p.z / 64f + 135f);
            for (int z = Mathf.Max(0, cz - 1); z <= Mathf.Min(269, cz + 1); z++)
                for (int x = Mathf.Max(0, cx - 1); x <= Mathf.Min(269, cx + 1); x++)
                {
                    int guard = 0;
                    for (ushort id = net.m_segmentGrid[z * 270 + x]; id != 0 && guard++ < 36864; id = net.m_segments.m_buffer[id].m_nextGridSegment)
                    {
                        var info = net.m_segments.m_buffer[id].Info;
                        if (info == null || info.m_netAI is not RoadBaseAI || (net.m_segments.m_buffer[id].m_flags & NetSegment.Flags.Created) == 0) continue;
                        var q = net.m_segments.m_buffer[id].GetClosestPosition(p);
                        float d = Flat(q, p) - info.m_halfWidth;
                        if (Mathf.Abs(q.y - p.y) > 8f || d >= min) continue;
                        min = d;
                        best = id;
                    }
                }
            return best;
        }

        /// <summary>안내판을 이 도로의 끝선에 맞춤. 놓을 수 없으면 까닭을 돌려줌.</summary>
        string Snap(Sign s, Vector3 hit, ushort id)
        {
            ref var seg = ref Singleton<NetManager>.instance.m_segments.m_buffer[id];
            var info = seg.Info;
            if (info == null || info.m_netAI is not RoadBaseAI ai || info.m_lanes == null) return "도로에만 놓을 수 있어요";
            seg.GetClosestPositionAndDirection(hit, out var mid, out var dir);
            bool inverted = (seg.m_flags & NetSegment.Flags.Invert) != 0;
            if (inverted) dir = -dir;
            var right = new Vector3(dir.z, 0f, -dir.x);
            float side = Vector3.Dot(hit - mid, right) >= 0f ? 1f : -1f;
            if (!Lanes(info, side, out bool forward, out float edge, out float far, out float laneA, out float laneB, out int lanes)) return "차가 다니지 않는 길이에요";
            // 뒤로 가는 차로면 눈을 돌려 봄: 옆 자리도 뒤집힘
            var go = forward ? dir : -dir;
            float turn = forward ? 1f : -1f;
            s.Yaw = Mathf.Atan2(go.x, go.z) * Mathf.Rad2Deg;
            s.Left = side * turn < 0f;
            s.LaneL = Mathf.Min(laneA * turn, laneB * turn);
            s.LaneR = Mathf.Max(laneA * turn, laneB * turn);
            s.Lanes = lanes;
            s.Distance = s.Kind == Kind.KrGuide ? ToJunction(id, mid, forward != inverted) : 0;
            bool high = Faces.Gantry(s.Kind);
            float half = info.m_halfWidth;
            edgeA = mid + right * (side * edge) - dir * 5f;
            edgeB = edgeA + dir * 10f;
            edgeC = edgeD = Vector3.zero;
            if (high)
            {
                float a = edge * side, b = far * -side, l = Mathf.Min(a, b) - GantryGap, r = Mathf.Max(a, b) + GantryGap;
                s.At = mid;
                s.FootL = Foot(mid, right, l, half) - mid.y;
                s.FootR = Foot(mid, right, r, half) - mid.y;
                if (turn < 0f)
                {
                    float t = l;
                    l = -r;
                    r = -t;
                    t = s.FootL;
                    s.FootL = s.FootR;
                    s.FootR = t;
                }
                s.PostL = l;
                s.PostR = r;
                edgeC = mid - right * (side * far) - dir * 5f;
                edgeD = edgeC + dir * 10f;
                if (!ai.m_highwayRules) return "고속도로에만 놓을 수 있어요";
            }
            else
            {
                float post = side * (edge + PostGap), lane = (s.LaneR - s.LaneL) / lanes, use = lane * Mathf.Min(2, lanes);
                s.At = mid + right * post;
                s.At.y = Foot(mid, right, post, half);
                // 판 폭은 바깥 두 차로(한 차로면 그 차로) 안
                s.Room = Mathf.Max(1.8f, use * 0.92f);
                s.Reach = ReachOf(s.Kind, s.Room);
            }
            foreach (var o in SignSave.All)
                if (o != Editor.Moving && Mathf.Abs(o.At.y - s.At.y) < 6f && Flat(o.At, s.At) < (high && Faces.Gantry(o.Kind) ? 8f : 3f)) return "표지판과 겹쳐요";
            return null;
        }

        static float Foot(Vector3 mid, Vector3 right, float x, float half)
        {
            if (Mathf.Abs(x) <= half + 0.2f) return mid.y;
            var p = mid + right * x;
            float ground = Singleton<TerrainManager>.instance.SampleDetailHeight(p);
            return mid.y - ground > 4f ? mid.y : ground; // 다리 위에서는 길 높이에
        }

        /// <summary>
        /// 이 쪽 가장자리에서 보이는 차로: 가장 바깥 차로와 같은 쪽으로 가는 차로들의 양 끝(laneA · laneB)과 수, 이 쪽 · 반대쪽 끝선까지 거리.
        /// 끝선 = 차로와 주차 칸의 바깥 끝과 인도 안쪽 끝 가운데 먼 쪽.
        /// </summary>
        internal static bool Lanes(NetInfo info, float side, out bool forward, out float edge, out float far, out float laneA, out float laneB, out int lanes)
        {
            forward = true;
            edge = far = Mathf.Max(0f, info.m_halfWidth - info.m_pavementWidth);
            laneA = float.MaxValue;
            laneB = float.MinValue;
            lanes = 0;
            float outer = float.MinValue;
            foreach (var l in info.m_lanes)
            {
                bool car = (l.m_laneType & (NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle)) != 0 && (l.m_vehicleType & VehicleInfo.VehicleType.Car) != 0;
                if (!car && l.m_laneType != NetInfo.LaneType.Parking) continue;
                edge = Mathf.Max(edge, l.m_position * side + l.m_width * 0.5f);
                far = Mathf.Max(far, -l.m_position * side + l.m_width * 0.5f);
                if (!car || l.m_position * side <= outer) continue;
                outer = l.m_position * side;
                forward = (l.m_finalDirection & NetInfo.Direction.Forward) != 0;
            }
            if (outer == float.MinValue) return false;
            foreach (var l in info.m_lanes)
            {
                if ((l.m_laneType & (NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle)) == 0 || (l.m_vehicleType & VehicleInfo.VehicleType.Car) == 0) continue;
                if ((l.m_finalDirection & (forward ? NetInfo.Direction.Forward : NetInfo.Direction.Backward)) == 0) continue;
                laneA = Mathf.Min(laneA, l.m_position - l.m_width * 0.5f);
                laneB = Mathf.Max(laneB, l.m_position + l.m_width * 0.5f);
                lanes++;
            }
            return lanes > 0;
        }

        /// <summary>차가 가는 쪽으로 길을 따라 첫 교차로까지(m). 막다른 길이나 5km 안에 없으면 0.</summary>
        static int ToJunction(ushort seg, Vector3 from, bool toEnd)
        {
            var net = Singleton<NetManager>.instance;
            var b = net.m_segments.m_buffer;
            ushort node = toEnd ? b[seg].m_endNode : b[seg].m_startNode;
            float d = Flat(from, net.m_nodes.m_buffer[node].m_position);
            for (int i = 0; i < 128 && d < 5000f; i++)
            {
                int n = 0;
                ushort next = 0;
                for (int k = 0; k < 8; k++)
                {
                    ushort o = net.m_nodes.m_buffer[node].GetSegment(k);
                    if (o == 0 || b[o].Info == null || b[o].Info.m_netAI is not RoadBaseAI) continue;
                    n++;
                    if (o != seg) next = o;
                }
                if (n > 2) return Round(d);
                if (n < 2) return 0;
                seg = next;
                d += b[seg].m_averageLength;
                node = b[seg].m_startNode == node ? b[seg].m_endNode : b[seg].m_startNode;
            }
            return 0;
        }

        /// <summary>실물처럼 100m 안은 10m, 그 위는 50m, 1km 부터는 100m 단위.</summary>
        internal static int Round(float d)
        {
            int step = d < 100f ? 10 : d < 1000f ? 50 : 100;
            return Mathf.Max(step, Mathf.RoundToInt(d / step) * step);
        }

        public override void RenderOverlay(RenderManager.CameraInfo cam)
        {
            var fx = Singleton<RenderManager>.instance.OverlayEffect;
            if (Draft == null)
            {
                var s = Hover ?? Editor.Picked;
                if (s != null) Feet(cam, fx, s, Pal.Primary);
                return;
            }
            if (!Placed) return;
            var c = Why == null ? Pal.Primary : Pal.Red;
            fx.DrawSegment(cam, c, new Segment3(edgeA, edgeB), 0.35f, 0f, edgeA.y - 20f, edgeA.y + 20f, false, true);
            if (Faces.Gantry(Draft.Kind)) fx.DrawSegment(cam, c, new Segment3(edgeC, edgeD), 0.35f, 0f, edgeC.y - 20f, edgeC.y + 20f, false, true);
            Feet(cam, fx, Draft, c);
        }

        static void Feet(RenderManager.CameraInfo cam, OverlayEffect fx, Sign s, Color c)
        {
            if (Faces.Gantry(s.Kind))
            {
                Ring(cam, fx, Post(s, false), c);
                Ring(cam, fx, Post(s, true), c);
            }
            else Ring(cam, fx, s.At, c);
        }

        static void Ring(RenderManager.CameraInfo cam, OverlayEffect fx, Vector3 p, Color c) => fx.DrawCircle(cam, c, p, 2.2f, p.y - 20f, p.y + 20f, false, true);

        protected override void OnDisable()
        {
            base.OnDisable();
            Hover = null;
            Placed = false;
        }
    }
}
