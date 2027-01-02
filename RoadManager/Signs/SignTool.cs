using System;
using System.Collections.Generic;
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
        /// <summary>끝선에서 기둥까지(m): 차로 위로 나온 기둥 · 문형 · 기둥 둘에 낮게 선 나가는 곳.</summary>
        const float PostGap = 0.4f, GantryGap = 0.9f, OutGap = 1.7f;
        /// <summary>인도가 없는 쪽(고속도로 갓길): 기둥은 아스팔트 끝에서 이만큼 안쪽 · 차로 끝에서 갓길로 볼 가장 먼 거리.</summary>
        const float Inside = 0.45f, Shoulder = 3.5f;
        /// <summary>옆 길의 아스팔트가 이만큼(m) 안으로 붙어 있으면 이어진 길로 봄 · 길 가운데에서 이어 볼 가장 먼 끝.</summary>
        const float Touch = 1f, Widest = 20f;
        /// <summary>왕복 도로에서 문형 기둥이 설 수 있는 가운데 틈(m).</summary>
        const float MedianMin = 1f;
        /// <summary>기둥 가운데에서 판 안쪽 끝까지(m).</summary>
        internal const float PanelGap = 0.45f;

        /// <summary>길이 땅보다 이만큼(m) 넘게 높으면 고가로 보고, 기둥을 땅이 아니라 다리 옆면의 받침에 세움 · 그때 다리 옆면에서 기둥까지(m, 콘크리트 발이 난간에 안 박히게).</summary>
        const float Deck = 1.5f, ShelfGap = 0.5f, ShelfOut = 1.3f;

        /// <summary>대어 보는 안내판(null = 고르기).</summary>
        public Sign Draft;
        public Sign Hover;
        /// <summary>놓을 수 없는 까닭(놓을 수 있으면 null).</summary>
        public string Why;
        /// <summary>한 번이라도 자리를 잡음(잡기 전에는 그리지 않음).</summary>
        public bool Placed;
        /// <summary>지도에서 목적지를 찍는 중인 이정표 줄(−1 = 아님).</summary>
        public int Row = -1;

        Vector3 spot;
        bool spotted;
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
            var cam = Camera.main;
            if (cam == null) return;
            // 끄는 동안에는 창 위로 지나가도 이어짐
            if (Editor.Drag(cam)) return;
            if (InputBlocker.BlocksMap(m_toolController.IsInsideUI) || GUIUtility.hotControl != 0 || CSModernUX.Draw.Holding || Select.AnyOpen)
            {
                Editor.OffDial();
                return;
            }
            if (Editor.OnDial(cam))
            {
                Hover = null;
                if (Input.GetMouseButtonDown(1)) Editor.Back();
                return;
            }
            var ray = cam.ScreenPointToRay(Input.mousePosition);
            Hover = Row < 0 && Editor.Moving == null && !Editor.OnLines && !Editor.OnFixture && !Editor.OnPlaces && !Editor.OnMarking && !Editor.OnFlow ? Under(cam, ray, Draft == null) : null;
            if (Hover != null)
            {
                // 놓은 판 위에서는 대어 보던 것을 숨기고, 누르면 그 판을 고침(누른 채 끌면 옮김)
                Placed = false;
                if (Input.GetMouseButtonDown(0)) Editor.Press(cam, Hover);
                else if (Input.GetMouseButtonDown(1)) Editor.Back();
                return;
            }
            if (Input.GetMouseButtonDown(0))
            {
                if (Editor.OnPlaces && !Editor.AddingPlace && Editor.ClickPlaceOverlay()) return;
                if (Editor.OnLines && Editor.Drawing == null && Editor.ClickRouteOverlay()) return;
            }
            var input = new RaycastInput(ray, cam.farClipPlane)
            {
                m_netService = new RaycastService(ItemClass.Service.Road, ItemClass.SubService.None, ItemClass.Layer.Default),
                m_ignoreSegmentFlags = NetSegment.Flags.None,
            };
            if (!RayCast(input, out var hit))
            {
                if (Input.GetMouseButtonDown(1)) Editor.Back();
                return;
            }
            // 차로 없는 도로로 만든 울타리 에셋을 맞히면 그 옆의 길을 봄
            ushort on = hit.m_netSegment != 0 && Route.Ways(hit.m_netSegment) != 0 ? hit.m_netSegment : Nearest(hit.m_hitPos);
            if (Editor.OnFixture) Editor.AimFixture(on, hit.m_hitPos, ray, Input.GetMouseButtonDown(0));
            else if (Editor.OnMarking) Editor.AimMarking(hit.m_hitPos, Input.GetMouseButtonDown(0));
            else if (Editor.OnSet) Editor.AimSet(on, hit.m_hitPos, Input.GetMouseButtonDown(0));
            else if (Editor.OnPlaces) Editor.AimPlace(on, hit.m_hitPos, Input.GetMouseButtonDown(0));
            else if (Editor.OnLines) Editor.AimLine(on, hit.m_hitPos, Input.GetMouseButtonDown(0));
            else if (Row >= 0)
            {
                spotted = on != 0;
                if (spotted) spot = Singleton<NetManager>.instance.m_segments.m_buffer[on].GetClosestPosition(hit.m_hitPos);
                if (Input.GetMouseButtonDown(0))
                {
                    if (spotted) Editor.Aim(spot);
                    else Toast.Show("길에서 멀어요", ToastKind.Info);
                }
            }
            else if (Draft == null)
            {
                float best = 6f;
                foreach (var s in SignSave.All)
                {
                    float d = Flat(s.Spot, hit.m_hitPos);
                    if (Faces.Gantry(s.Kind)) d = Mathf.Min(d, Mathf.Min(Flat(Post(s, false), hit.m_hitPos), Flat(Post(s, true), hit.m_hitPos)));
                    if (d < best) { best = d; Hover = s; }
                }
                if (Hover != null && Input.GetMouseButtonDown(0)) Editor.Press(cam, Hover);
            }
            else
            {
                if (Editor.Loose)
                {
                    if (on == 0) on = Nearest(hit.m_hitPos, Editor.Farthest);
                    Why = on == 0 ? TooFar : Loose(Draft, hit.m_hitPos, on);
                }
                else
                {
                    Draft.Shift = Vector3.zero;
                    Why = on == 0 ? "길에서 멀어요" : Snap(Draft, hit.m_hitPos, on);
                }
                if (Why == null && Roads.Numbers.Follow(Draft, on)) Editor.Refilled(Draft);
                if (on != 0) Placed = true;
                if (Input.GetMouseButtonDown(0) && Placed)
                {
                    if (Why == null) Editor.Put();
                    else Toast.Show(Why, ToastKind.Info);
                }
            }
            if (Input.GetMouseButtonDown(1)) Editor.Back();
        }

        /// <summary>마우스 밑의 놓은 안내판(3D 시선 우선, 멀리서 보거나 위에서 내려다볼 때는 화면 거리로 보완).</summary>
        static Sign Under(Camera cam, Ray ray, bool wide)
        {
            Sign best = null;
            float min = float.MaxValue;
            foreach (var s in SignSave.All)
            {
                float t = Hit(s, ray.origin, ray.direction);
                if (t >= min) continue;
                min = t;
                best = s;
            }
            if (best != null) return best;
            // 멀리서 보거나 위에서 내려다볼 때: 판 · 기둥의 화면 자리가 커서 가까이면 선택
            var mp = Input.mousePosition;
            var mouse = new Vector2(mp.x, Screen.height - mp.y) / CSModernUX.Draw.S;
            float near = wide ? 22f : 12f;
            foreach (var s in SignSave.All)
            {
                if (Vector3.Distance(cam.transform.position, s.Spot) > 1600f) continue;
                float d = ScreenDist(cam, s, mouse);
                if (d >= near) continue;
                near = d;
                best = s;
            }
            return best;
        }

        static float ScreenDist(Camera cam, Sign s, Vector2 mouse)
        {
            float best = float.MaxValue;
            void Check(Vector3 w)
            {
                var p = cam.WorldToScreenPoint(w);
                if (p.z <= 0f) return;
                float d = (new Vector2(p.x, Screen.height - p.y) / CSModernUX.Draw.S - mouse).magnitude;
                if (d < best) best = d;
            }
            var spot = s.Spot;
            Check(spot);
            var turn = Quaternion.Euler(0f, s.Face, 0f);
            if (s.Model?.Panels != null && s.Model.Panels.Length > 0)
            {
                foreach (var p in s.Model.Panels)
                    Check(spot + turn * new Vector3(p.X, p.Y + p.Plate.Tall(p.Width) * 0.5f, p.Z));
            }
            else Check(spot + new Vector3(0f, Mathf.Max(5f, s.FootL + 4f), 0f));
            if (Faces.Gantry(s.Kind))
            {
                Check(Post(s, false));
                Check(Post(s, true));
            }
            return best;
        }

        /// <summary>시선이 안내판의 판 · 기둥 · 문형 보에 닿는 거리. 안 닿으면 아주 큰 값.</summary>
        internal static float Hit(Sign s, Vector3 from, Vector3 look)
        {
            const float Thick = 0.9f, Foot = 1.3f, Tall = 7.5f, BeamLow = 4.8f, BeamHigh = 8.4f, Face = -0.3f, Pad = 0.35f;
            float co = Mathf.Cos(s.Face * Mathf.Deg2Rad), si = Mathf.Sin(s.Face * Mathf.Deg2Rad), min = float.MaxValue;
            Vector3 o = from - s.Spot, d = new Vector3(look.x * co - look.z * si, look.y, look.x * si + look.z * co);
            o = new Vector3(o.x * co - o.z * si, o.y, o.x * si + o.z * co);
            bool gantry = Faces.Gantry(s.Kind);
            float postMin = Mathf.Min(s.PostL, s.PostR), postMax = Mathf.Max(s.PostL, s.PostR);
            if (gantry)
            {
                float t = Mathf.Abs(d.z) > 1e-4f ? (Face - o.z) / d.z : 0f;
                if (t > 0f && t < min)
                {
                    float x = o.x + d.x * t, y = o.y + d.y * t;
                    if (x > postMin - Pad && x < postMax + Pad && y > BeamLow && y < BeamHigh) min = t;
                }
                // 위에서 수직에 가깝게 내려다볼 때 문형 보 상단 히트
                float bt = Mathf.Abs(d.y) > 0.1f ? (6.2f - o.y) / d.y : 0f;
                if (bt > 0f && bt < min)
                {
                    float x = o.x + d.x * bt, z = o.z + d.z * bt;
                    if (x > postMin - Pad && x < postMax + Pad && Mathf.Abs(z) < 1.2f) min = bt;
                }
            }
            if (s.Model?.Panels != null)
            {
                foreach (var p in s.Model.Panels)
                {
                    float pt = Mathf.Abs(d.z) > 1e-4f ? (p.Z - o.z) / d.z : 0f;
                    if (pt <= 0f || pt >= min) continue;
                    float x = o.x + d.x * pt, y = o.y + d.y * pt;
                    if (Mathf.Abs(x - p.X) < p.Width * 0.5f + Pad && y > p.Y - Pad && y < p.Y + p.Plate.Tall(p.Width) + Pad) min = pt;
                }
            }
            float top = gantry ? BeamHigh : s.FootL + (Faces.Small(s.Kind) ? 3.2f : Tall);
            for (int i = 0; i < (gantry ? 2 : 1); i++)
            {
                float px = !gantry ? 0f : i == 0 ? s.PostL : s.PostR, foot = !gantry ? 0f : i == 0 ? s.FootL : s.FootR, flat = d.x * d.x + d.z * d.z;
                // 기둥에 가장 가까이 지나는 점, 그리고 발치(내려다볼 때)
                float near = flat > 1e-6f ? ((px - o.x) * d.x - o.z * d.z) / flat : 0f, down = d.y < -1e-4f ? (foot - o.y) / d.y : 0f;
                float yNear = o.y + d.y * near;
                float Off(float at) => new Vector2(o.x + d.x * at - px, o.z + d.z * at).magnitude;
                if (near > 0f && near < min && Off(near) < Thick && yNear >= Mathf.Min(foot, 0f) - 0.5f && yNear <= top) min = near;
                if (down > 0f && down < min && Off(down) < Foot) min = down;
            }
            return min;
        }

        internal static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        static Vector3 Post(Sign s, bool right) => s.Spot + Quaternion.Euler(0f, s.Face, 0f) * new Vector3(right ? s.PostR : s.PostL, 0f, 0f);

        internal static readonly List<ushort> around = new();

        /// <summary>이 자리 둘레의 도로 구간을 around 에 담음(대어 보는 동안 매번 불려 목록을 다시 씀).</summary>
        internal static void Around(Vector3 p)
        {
            around.Clear();
            var net = Singleton<NetManager>.instance;
            int cx = (int)(p.x / 64f + 135f), cz = (int)(p.z / 64f + 135f);
            for (int z = Mathf.Max(0, cz - 1); z <= Mathf.Min(269, cz + 1); z++)
                for (int x = Mathf.Max(0, cx - 1); x <= Mathf.Min(269, cx + 1); x++)
                {
                    int guard = 0;
                    for (ushort id = net.m_segmentGrid[z * 270 + x]; id != 0 && guard++ < 36864; id = net.m_segments.m_buffer[id].m_nextGridSegment)
                    {
                        var info = net.m_segments.m_buffer[id].Info;
                        if (info == null || info.m_netAI is not RoadBaseAI || (net.m_segments.m_buffer[id].m_flags & NetSegment.Flags.Created) == 0) continue;
                        around.Add(id);
                    }
                }
        }

        /// <summary>둘레의 가장 가까운 길. 평소보다 멀리 찾을 때는 높이 차이도 거리로 셈함(고가와 그 아래 길).</summary>
        internal static ushort Nearest(Vector3 p, float near = Near)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            ushort best = 0;
            float min = near;
            Around(p);
            foreach (ushort id in around)
            {
                var q = b[id].GetClosestPosition(p);
                float d = Flat(q, p) - b[id].Info.m_halfWidth, rise = Mathf.Abs(q.y - p.y);
                if (near > Near) d += rise;
                else if (rise > 8f) continue;
                if (d >= min || Route.Ways(id) == 0) continue;
                min = d;
                best = id;
            }
            return best;
        }

        /// <summary>
        /// 문형 기둥 자리(길 가운데에서 out 쪽으로 m). own = 우리 차로 묶음의 그쪽 끝, post = 끝선 기준 자리.
        /// 상행 · 하행이 따로 깔린 고속도로에서 옆 도로 차로로 넘어가지 않게, 나란한 도로가 있으면 두 차로 사이 가운데에서 멈춤.
        /// </summary>
        static float Clear(ushort self, Vector3 mid, Vector3 dir, Vector3 toward, float own, float post)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            var at = mid + toward * post;
            float free = post;
            Around(at);
            foreach (ushort id in around)
            {
                if (id == self || b[id].Info.m_lanes == null) continue;
                b[id].GetClosestPositionAndDirection(at, out var q, out var d);
                if (Mathf.Abs(q.y - mid.y) > 4f || Mathf.Abs(Vector3.Dot(d, dir)) < 0.9f || Mathf.Abs(Vector3.Dot(q - at, dir)) > 4f) continue;
                if ((b[id].m_flags & NetSegment.Flags.Invert) != 0) d = -d;
                float t = d.z * toward.x - d.x * toward.z >= 0f ? 1f : -1f;
                post = Between(own, Vector3.Dot(q - mid, toward) + NearLane(b[id].Info, t, NetInfo.Direction.None), post, 0f);
            }
            // 굽은 길에서 커서를 따라 조금씩 달라지면 프레임마다 문형을 새로 만들게 되므로 0.25m 단위로
            return post < free ? Mathf.Max(own, Mathf.Round(post * 4f) * 0.25f) : post;
        }

        /// <summary>우리 차로 끝(own)과 건너편 차로 끝(other) 사이가 least 보다 넓으면 그 가운데를 넘지 않게. 겹치는 길(own 보다 안쪽)은 그대로.</summary>
        internal static float Between(float own, float other, float post, float least) => other - own >= least ? Mathf.Min(post, (own + other) * 0.5f) : post;

        /// <summary>길 한쪽의 끝(길 가운데에서 m): 가장 바깥 차로의 끝 · 끝선 · 도로 폭의 끝, 그리고 인도가 없는지.</summary>
        internal struct Rim
        {
            public float Own, Edge, Half;
            public bool Bare;
        }

        /// <summary>
        /// 이 자리의 side 쪽 길 끝. 합류 · 분기 구간처럼 같은 쪽으로 가는 옆 길이 맞닿아 있으면 거기까지 한 길로 봄.
        /// dir · right = 차로 자리의 기준(뒤집힌 구간이면 돌린 것), go = 그쪽 차가 가는 쪽.
        /// among = 미리 추려 둔 둘레의 길(없으면 여기서 찾음), joined = 한 길로 본 옆 길을 담을 곳.
        /// </summary>
        internal static Rim End(ushort self, Vector3 mid, Vector3 dir, Vector3 right, float side, Vector3 go, List<ushort> among = null, List<ushort> joined = null)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            var toward = right * side;
            var rim = Rims(self, mid, dir, right, side, out _);
            if (among == null) Around(mid + toward * rim.Edge);
            for (int pass = 0; pass < 4; pass++)
            {
                bool more = false;
                foreach (ushort id in among ?? around)
                {
                    if (id == self || b[id].Info.m_lanes == null || Flat(b[id].m_middlePosition, mid) > b[id].m_averageLength * 0.5f + Widest * 2f) continue;
                    b[id].GetClosestPositionAndDirection(mid + toward * rim.Edge, out var q, out var d);
                    float along = Vector3.Dot(d, go);
                    if (Mathf.Abs(q.y - mid.y) > 1.5f || Mathf.Abs(Vector3.Dot(q - mid, dir)) > 4f || Mathf.Abs(along) < 0.9f || Route.Ways(id) != (along > 0f ? 1 : 2)) continue;
                    if ((b[id].m_flags & NetSegment.Flags.Invert) != 0) d = -d;
                    var r = new Vector3(d.z, 0f, -d.x);
                    var o = Rims(id, q, d, r, Vector3.Dot(r, toward) >= 0f ? 1f : -1f, out float near);
                    float at = Vector3.Dot(q - mid, toward);
                    if (!Joins(rim.Edge, at - near, at + o.Edge)) continue;
                    rim = new Rim { Own = Mathf.Max(rim.Own, at + o.Own), Edge = at + o.Edge, Half = at + o.Half, Bare = o.Bare };
                    joined?.Add(id);
                    more = true;
                }
                if (!more) break;
            }
            return rim;
        }

        /// <summary>옆 길의 아스팔트(near ~ far)가 우리 끝선에 맞닿아 더 바깥까지 이어짐.</summary>
        internal static bool Joins(float edge, float near, float far) => near <= edge + Touch && far > edge + 0.1f && far <= Widest;

        /// <summary>이 구간만의 side 쪽 끝. back = 반대쪽 끝선까지.</summary>
        static Rim Rims(ushort id, Vector3 mid, Vector3 dir, Vector3 right, float side, out float back)
        {
            var info = Singleton<NetManager>.instance.m_segments.m_buffer[id].Info;
            Stretch(id, mid, dir, right, out float r, out float l);
            float k = side > 0f ? r : l;
            Lanes(info, side, out _, out float edge, out back, out _, out _, out _);
            back *= side > 0f ? l : r;
            float own = 0f;
            foreach (var lane in info.m_lanes)
                if (Car(lane)) own = Mathf.Max(own, lane.m_position * side + lane.m_width * 0.5f);
            return new Rim { Own = own * k, Edge = edge * k, Half = info.m_halfWidth * k, Bare = Bare(info, side) };
        }

        /// <summary>이 자리의 길이 에셋의 폭보다 몇 배 넓은지(오른쪽 r · 왼쪽 l). 노드에서 폭이 바뀌거나 Node Controller 로 늘린 길은 양쪽이 따로 벌어짐.</summary>
        static void Stretch(ushort id, Vector3 mid, Vector3 dir, Vector3 right, out float r, out float l)
        {
            r = l = 1f;
            float half = Singleton<NetManager>.instance.m_segments.m_buffer[id].Info.m_halfWidth;
            if (half < 0.5f) return;
            float a = Across(id, true, mid, dir, right), b = Across(id, false, mid, dir, right);
            r = Mathf.Clamp(Mathf.Max(a, b) / half, 0.7f, 2f);
            l = Mathf.Clamp(-Mathf.Min(a, b) / half, 0.7f, 2f);
        }

        static readonly Dictionary<int, Bezier3> rims = new();
        static int rimsAt = -1;

        /// <summary>도로 한쪽 옆선이 이 자리를 가로지르는 곳(오른쪽 +). 옆선이 여기까지 안 오면 가까운 끝.</summary>
        static float Across(ushort id, bool left, Vector3 mid, Vector3 dir, Vector3 right)
        {
            // 시설물은 한 프레임에 같은 구간을 수십 번 물음
            if (rimsAt != Time.frameCount)
            {
                rimsAt = Time.frameCount;
                rims.Clear();
            }
            int key = left ? -id : id;
            if (!rims.TryGetValue(key, out var c))
            {
                ref var seg = ref Singleton<NetManager>.instance.m_segments.m_buffer[id];
                seg.CalculateCorner(id, true, true, left, out c.a, out var from, out bool smoothA);
                seg.CalculateCorner(id, true, false, !left, out c.d, out var to, out bool smoothD);
                NetSegment.CalculateMiddlePoints(c.a, from, c.d, to, smoothA, smoothD, out c.b, out c.c);
                rims[key] = c;
            }
            return Cross(c, mid, dir, right);
        }

        internal static float Cross(Bezier3 c, Vector3 mid, Vector3 dir, Vector3 right)
        {
            bool back = Vector3.Dot(c.d - c.a, dir) < 0f;
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 12; i++)
            {
                float t = (lo + hi) * 0.5f;
                if (Vector3.Dot(c.Position(t) - mid, dir) < 0f != back) lo = t;
                else hi = t;
            }
            return Vector3.Dot(c.Position((lo + hi) * 0.5f) - mid, right);
        }

        internal static bool Car(NetInfo.Lane l) => (l.m_laneType & (NetInfo.LaneType.Vehicle | NetInfo.LaneType.TransportVehicle)) != 0 && (l.m_vehicleType & VehicleInfo.VehicleType.Car) != 0;

        /// <summary>t 쪽(+1 오른쪽 · -1 왼쪽)으로 나갈 때 처음 닿는 차로 끝. skip 쪽으로 가는 차로는 뺌. 없으면 아주 큰 값.</summary>
        static float NearLane(NetInfo info, float t, NetInfo.Direction skip)
        {
            float min = float.MaxValue;
            foreach (var l in info.m_lanes)
                if (Car(l) && (l.m_finalDirection & skip) == 0) min = Mathf.Min(min, l.m_position * t - l.m_width * 0.5f);
            return min;
        }

        const string TooFar = "길에서 60m 안에만 놓을 수 있어요";

        /// <summary>
        /// 누른 자리에 그대로 세움: 방향 · 판 폭 · 앞길 거리는 가까운 길(id)에서 받고, 그 길에 맞춘 자리에서 떨어진 만큼을 Sign.Shift 에 둠.
        /// 길 종류는 가리지 않음. 놓을 수 없으면 까닭을 돌려줌.
        /// </summary>
        internal string Loose(Sign s, Vector3 at, ushort id)
        {
            s.Shift = Vector3.zero;
            string why = Snap(s, at, id, true);
            if (why != null) return why;
            s.Shift = Editor.Moved(s.At, s.Yaw, at, at.y - s.At.y);
            if (s.Sub != 0 && s.Goal.Set && s.Shift.z != 0f) Route.Measure(s); // Snap 은 옮기기 전 자리에서 쟀음
            if (Flat(s.Spot, at) > 0.5f || Mathf.Abs(s.Shift.y) > Editor.Tallest) return TooFar;
            s.ShelfL = s.ShelfR = s.FootL = s.FootR = 0f;
            if (Faces.Gantry(s.Kind))
            {
                // 두 기둥이 저마다 제자리 땅을 딛게(다리 위면 누른 높이 그대로)
                float Stand(Vector3 p) => High(at.y, p) ? 0f : Singleton<TerrainManager>.instance.SampleDetailHeight(p) - at.y;
                s.FootL = Stand(Post(s, false));
                s.FootR = Stand(Post(s, true));
            }
            return Crowded(s, false, 1f);
        }

        /// <summary>안내판을 이 도로의 끝선에 맞춤. 놓을 수 없으면 까닭을 돌려줌. loose = 맞는 길인지 · 겹치는지는 안 봄.</summary>
        internal string Snap(Sign s, Vector3 hit, ushort id, bool loose = false)
        {
            ref var seg = ref Singleton<NetManager>.instance.m_segments.m_buffer[id];
            var info = seg.Info;
            if (info == null || info.m_netAI is not RoadBaseAI ai || info.m_lanes == null) return "도로에만 놓을 수 있어요";
            // 문형 전광판을 다른 길로 옮기면 기둥에, 고속도로로 돌아오면 다시 문형에
            if (Faces.Led(s.Kind) && Editor.Moving != null && Faces.Gantry(Editor.Moving.Kind)) s.Kind = Faces.Led(Faces.Korean(s.Kind), ai.m_highwayRules);
            seg.GetClosestPositionAndDirection(hit, out var mid, out var dir);
            bool inverted = (seg.m_flags & NetSegment.Flags.Invert) != 0;
            if (inverted) dir = -dir;
            if (Faces.Twin(s.Kind))
            {
                string why = Bundle.Nose(s, id, hit);
                if (why != null)
                {
                    s.At = mid;
                    s.Yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    s.FootL = s.ShelfL = s.ShelfR = 0f;
                    s.Left = s.ExitLeft = Vector3.Dot(hit - mid, new Vector3(dir.z, 0f, -dir.x)) < 0f; // 앞서 짚은 갈림목의 좌우가 남지 않게
                }
                var ahead = Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.forward * 5f;
                edgeA = s.At - ahead;
                edgeB = s.At + ahead;
                return loose ? null : why ?? Crowded(s, false);
            }
            var right = new Vector3(dir.z, 0f, -dir.x);
            float side = Vector3.Dot(hit - mid, right) >= 0f ? 1f : -1f;
            if (!Lanes(info, side, out bool forward, out _, out _, out float laneA, out float laneB, out int lanes)) return "차가 다니지 않는 길이에요";
            // 뒤로 가는 차로면 눈을 돌려 봄: 옆 자리도 뒤집힘
            var go = forward ? dir : -dir;
            Stretch(id, mid, dir, right, out float kr, out float kl);
            laneA *= laneA > 0f ? kr : kl;
            laneB *= laneB > 0f ? kr : kl;
            var near = End(id, mid, dir, right, side, go);
            float turn = forward ? 1f : -1f;
            s.Yaw = Mathf.Atan2(go.x, go.z) * Mathf.Rad2Deg;
            s.Left = side * turn < 0f;
            s.LaneL = Mathf.Min(laneA * turn, laneB * turn);
            s.LaneR = Mathf.Max(laneA * turn, laneB * turn);
            s.Lanes = lanes;
            s.Distance = Ahead(s, id, mid, forward != inverted);
            Route.Fill(s, id, mid, forward != inverted);
            s.ExitLeft = Faces.Sided(s.Kind) && Bundle.LeftExit(s, id, forward != inverted);
            bool high = Faces.Gantry(s.Kind);
            edgeA = mid + right * (side * near.Edge) - dir * 5f;
            edgeB = edgeA + dir * 10f;
            edgeC = edgeD = Vector3.zero;
            if (high)
            {
                // 갓길 끝에, 고가면 다리 옆면 바깥 받침에
                float Off(float t, Rim e) => !e.Bare ? e.Edge + GantryGap : High(mid, right, t * (e.Half + ShelfGap)) ? e.Half + ShelfGap : e.Edge - Inside;
                var far = End(id, mid, dir, right, -side, Route.Ways(id) == 3 ? -go : go);
                float ownFar = side > 0f ? -laneA : laneB, offNear = Off(side, near), offFar = Off(-side, far);
                // 왕복 도로는 가운데에 기둥 설 틈이 있으면 거기까지, 없으면 길 전체를 건넘
                float over = Between(ownFar, NearLane(info, -side, forward ? NetInfo.Direction.Forward : NetInfo.Direction.Backward) * (side > 0f ? kl : kr), offFar, MedianMin);
                float a = Clear(id, mid, dir, right * side, near.Own, offNear) * side, b = Clear(id, mid, dir, right * -side, over < offFar ? ownFar : far.Own, over) * -side;
                float l = Mathf.Min(a, b), r = Mathf.Max(a, b), sideA = a * side, sideB = b * -side;
                float halfL = side > 0f ? far.Half : near.Half, halfR = side > 0f ? near.Half : far.Half;
                s.At = mid;
                s.FootL = Foot(mid, right, l, halfL) - mid.y;
                s.FootR = Foot(mid, right, r, halfR) - mid.y;
                s.ShelfL = Shelf(mid, right, l, halfL);
                s.ShelfR = Shelf(mid, right, r, halfR);
                if (turn < 0f)
                {
                    float t = l;
                    l = -r;
                    r = -t;
                    t = s.FootL;
                    s.FootL = s.FootR;
                    s.FootR = t;
                    t = s.ShelfL;
                    s.ShelfL = s.ShelfR;
                    s.ShelfR = t;
                }
                s.PostL = l;
                s.PostR = r;
                // 옆길 때문에 안쪽에 섰으면 기둥 자리를, 아니면 길 끝을 보임
                float Line(float end, float post, float off) => post < off - 0.01f ? Mathf.Min(end, post) : end;
                edgeA = mid + right * (side * Line(near.Edge, sideA, offNear)) - dir * 5f;
                edgeB = edgeA + dir * 10f;
                edgeC = mid - right * (side * Line(far.Edge, sideB, offFar)) - dir * 5f;
                edgeD = edgeC + dir * 10f;
            }
            else
            {
                bool wide = s.Kind == Kind.KrOut;
                // 작은 표지는 판이 기둥 가운데에 달려, 판 안쪽 끝이 끝선에서 25cm 떨어지게 길 밖으로
                float half = near.Half, off = near.Edge + (wide ? OutGap : Faces.Small(s.Kind) ? 0.25f + (Faces.Notice(s.Kind) ? NoticeArt.Find(s.Text[0]).Meters : SignModel.Arrange(s)[0].Width) * 0.5f : near.Bare ? -Inside : PostGap), clear = half + (wide ? ShelfOut : ShelfGap);
                // 고가에서는 난간에 박히지 않게 다리 바깥으로(길 안쪽에 여유가 있으면 그대로 길 위)
                if (off > half - 0.6f && off < clear && High(mid, right, side * clear)) off = clear;
                float post = side * off, lane = (s.LaneR - s.LaneL) / lanes, use = lane * Mathf.Min(2, lanes);
                s.At = mid + right * post;
                s.At.y = Foot(mid, right, post, half);
                // 길보다 낮은 땅에 서면 판을 그만큼 올림
                s.FootL = Mathf.Max(0f, mid.y - s.At.y);
                s.FootR = 0f;
                float shelf = Shelf(mid, right, post, half);
                s.ShelfL = s.Left ? 0f : shelf;
                s.ShelfR = s.Left ? shelf : 0f;
                // 판 폭은 바깥 두 차로(한 차로면 그 차로) 안
                s.Room = Mathf.Max(1.8f, use * 0.92f);
            }
            if (loose) return null;
            if ((high || Faces.Exit(s.Kind) || Faces.Rest(s.Kind) || Faces.Pole(s.Kind)) && !ai.m_highwayRules) return "고속도로에만 놓을 수 있어요";
            return Crowded(s, high);
        }

        static string Crowded(Sign s, bool high, float gap = 3f)
        {
            foreach (var o in SignSave.All)
                if (o != Editor.Moving && Mathf.Abs(o.Spot.y - s.Spot.y) < 6f && Flat(o.Spot, s.Spot) < (high && Faces.Gantry(o.Kind) ? 8f : gap)) return "표지판과 겹쳐요";
            return null;
        }

        internal static float Foot(Vector3 mid, Vector3 right, float x, float half)
        {
            if (Mathf.Abs(x) <= half + 0.2f) return mid.y;
            return High(mid, right, x) ? mid.y : Singleton<TerrainManager>.instance.SampleDetailHeight(mid + right * x); // 고가에서는 길 높이에
        }

        /// <summary>길 가운데에서 옆으로 x 떨어진 자리의 땅이 길보다 한참 낮음.</summary>
        static bool High(Vector3 mid, Vector3 right, float x) => High(mid.y, mid + right * x);

        internal static bool High(float road, Vector3 at) => road - Singleton<TerrainManager>.instance.SampleDetailHeight(at) > Deck;

        /// <summary>고가 옆에 선 기둥에서 다리 옆면까지(m). 땅이나 길 위에 서면 0.</summary>
        static float Shelf(Vector3 mid, Vector3 right, float x, float half) => Mathf.Abs(x) > half + 0.2f && High(mid, right, x) ? Mathf.Abs(x) - half : 0f;

        /// <summary>옛 규칙으로 갓길이나 합류 구간 안쪽, 고가 옆 허공에 선 것(손으로 옮기거나 돌린 것은 둠): 같은 길 · 같은 쪽에 다시 맞춘 사본, 그럴 것이 없으면 null.</summary>
        internal Sign Lifted(Sign s)
        {
            if (s.Shift != Vector3.zero || s.Turn != 0f || s.Kind == Kind.KrOut || Faces.Twin(s.Kind) || !Route.Road(s, out ushort seg, out var mid, out _)) return null;
            float half = Singleton<NetManager>.instance.m_segments.m_buffer[seg].Info.m_halfWidth;
            var right = Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.right;
            var made = s.Copy();
            return Snap(made, mid + right * (s.Left ? -half : half), seg) == null && (Mathf.Abs(made.ShelfL + made.ShelfR - s.ShelfL - s.ShelfR) > 0.3f || Flat(made.At, s.At) > 0.3f || Mathf.Abs(made.PostL - s.PostL) > 0.3f || Mathf.Abs(made.PostR - s.PostR) > 0.3f) ? made : null;
        }

        /// <summary>
        /// 이 쪽 가장자리에서 보이는 차로: 가장 바깥 차로와 같은 쪽으로 가는 차로들의 양 끝(laneA · laneB)과 수, 이 쪽 · 반대쪽 끝선까지 거리.
        /// 끝선 = 차로와 주차 칸의 바깥 끝과 인도 안쪽 끝 가운데 먼 쪽. 인도가 없으면 갓길까지 길이라 아스팔트 끝.
        /// </summary>
        internal static bool Lanes(NetInfo info, float side, out bool forward, out float edge, out float far, out float laneA, out float laneB, out int lanes)
        {
            forward = true;
            edge = far = 0f;
            laneA = float.MaxValue;
            laneB = float.MinValue;
            lanes = 0;
            float outer = float.MinValue;
            foreach (var l in info.m_lanes)
            {
                bool car = Car(l);
                if (!car && l.m_laneType != NetInfo.LaneType.Parking) continue;
                edge = Mathf.Max(edge, l.m_position * side + l.m_width * 0.5f);
                far = Mathf.Max(far, -l.m_position * side + l.m_width * 0.5f);
                if (!car || l.m_position * side <= outer) continue;
                outer = l.m_position * side;
                forward = (l.m_finalDirection & NetInfo.Direction.Forward) != 0;
            }
            if (outer == float.MinValue) return false;
            edge = Edge(info.m_halfWidth, info.m_pavementWidth, edge, Bare(info, side));
            far = Edge(info.m_halfWidth, info.m_pavementWidth, far, Bare(info, -side));
            foreach (var l in info.m_lanes)
            {
                if (!Car(l) || (l.m_finalDirection & (forward ? NetInfo.Direction.Forward : NetInfo.Direction.Backward)) == 0) continue;
                laneA = Mathf.Min(laneA, l.m_position - l.m_width * 0.5f);
                laneB = Mathf.Max(laneB, l.m_position + l.m_width * 0.5f);
                lanes++;
            }
            return lanes > 0;
        }

        /// <summary>길 가운데에서 끝선까지. cars = 차로와 주차 칸의 바깥 끝, bare = 인도가 없음.</summary>
        internal static float Edge(float half, float pavement, float cars, bool bare) => Mathf.Max(half - pavement, bare ? Mathf.Min(half, cars + Shoulder) : cars);

        /// <summary>대중교통 모드가 고속도로에 구역을 지정하려고 만든 사본의 이름 끝. 갓길에 인도 차선만 넣은 것이라 길 모양은 원래 고속도로와 같음.</summary>
        const string Walkable = " (TE Walk)";

        /// <summary>이 쪽에 인도가 없음.</summary>
        internal static bool Bare(NetInfo info, float side)
        {
            if (info.name != null && info.name.EndsWith(Walkable, StringComparison.Ordinal)) return true;
            foreach (var l in info.m_lanes)
                if (l.m_laneType == NetInfo.LaneType.Pedestrian && l.m_position * side > 0f) return false;
            return true;
        }

        /// <summary>판에 적을 앞쪽 거리(갈림목을 정해 둔 것은 Route.Fill 이 잼): 한국 방향 예고 = 교차로까지, 출구 예고(와 거리를 적는 문형) = 나가는 곳까지, 보조판 = 손으로 정한 값 그대로, 나머지 = 0.</summary>
        internal static int Ahead(Sign s, ushort seg, Vector3 from, bool toEnd) => s.Goal.Set || Faces.Notice(s.Kind) ? s.Distance : s.Kind == Kind.KrGuide ? ToJunction(seg, from, toEnd, false) : Faces.Exit(s.Kind) || s.Ahead ? ToJunction(seg, from, toEnd, true) : 0;

        /// <summary>차가 가는 쪽으로 길을 따라 첫 교차로까지(m). exit = 길이 갈라지는 곳까지(합쳐지기만 하는 곳은 지나침). 막다른 길이나 5km 안에 없으면 0.</summary>
        static int ToJunction(ushort seg, Vector3 from, bool toEnd, bool exit)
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
                    if (o == 0 || o == seg || b[o].Info == null || b[o].Info.m_netAI is not RoadBaseAI) continue;
                    if (exit && (Route.Ways(o) & (b[o].m_startNode == node ? 1 : 2)) == 0) continue;
                    n++;
                    next = o;
                }
                if (n > 1) return Round(d);
                if (n < 1) return 0;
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
            if (Editor.OnLines)
            {
                Editor.LineOverlay(cam);
                return;
            }
            if (Editor.OnFixture)
            {
                Editor.FixtureOverlay(cam);
                return;
            }
            if (Editor.OnMarking)
            {
                Editor.MarkingOverlay(cam);
                return;
            }
            if (Editor.OnSet) Editor.SetOverlay(cam);
            if (Editor.OnFlow) Editor.FlowOverlay(cam);
            if (Editor.OnPlaces) Editor.PlaceOverlay(cam);
            if ((Draft ?? Editor.Picked) is { } far && Route.Ends(far) is { Length: > 0 } ends)
            {
                if (Draft == null || Placed) Editor.Stroke(cam, Route.Shown(far));
                foreach (var t in ends)
                    if (t.Set) Marks.Disc(cam, Pal.MapArea, t.At, Marks.Tier.M);
            }
            if (Row >= 0 && spotted) Marks.Ring(cam, Pal.MapArea, spot, Marks.Tier.L);
            if (Draft == null || Hover != null)
            {
                var s = Hover ?? Editor.Picked;
                if (s != null) Feet(cam, s, Pal.MapArea);
                return;
            }
            if (!Placed) return;
            var c = Why == null ? Pal.MapArea : Pal.MapBad;
            if (!Editor.Loose)
            {
                float w = MapStroke.Width(0.3f, 4f);
                MapStroke.Segment(cam, edgeA + Low, edgeB + Low, c, w, halo: true, span: Span);
                if (Faces.Gantry(Draft.Kind)) MapStroke.Segment(cam, edgeC + Low, edgeD + Low, c, w, halo: true, span: Span);
            }
            Feet(cam, Draft, c);
        }

        static void Feet(RenderManager.CameraInfo cam, Sign s, Color c)
        {
            if (Faces.Gantry(s.Kind))
            {
                Foot(cam, Post(s, false), c);
                Foot(cam, Post(s, true), c);
            }
            else Foot(cam, s.Spot, c);
        }

        // 바닥에만 칠함(아래로 4m · 위로 2m): 위로 넓으면 5m 위의 판에도 칠해짐
        const float Span = 3f;
        static readonly Vector3 Low = new(0f, -1f, 0f);

        /// <summary>기둥 자리: Marks.Ring 의 L 과 같은 모양을 바닥에만(Marks 는 위아래 폭을 못 정함).</summary>
        static void Foot(RenderManager.CameraInfo cam, Vector3 p, Color c) => MapStroke.Ring(cam, p + Low, Marks.Px(cam, p, CSModernDesign.MarkL) * 0.5f, c, Marks.Px(cam, p, CSModernDesign.MarkRing), Span, true);

        protected override void OnDisable()
        {
            base.OnDisable();
            Editor.OffDial();
            Hover = null;
            Placed = false;
            Row = -1;
        }
    }
}
