using System.Collections.Generic;
using System.Globalization;
using ColossalFramework;
using CSModernUX;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>놓은 안내판을 지도에서 바로 끌어 옮기고, 둘레의 회전판을 끌어 돌림.</summary>
    internal static partial class Editor
    {
        enum Grip { None, Move, Turn }

        /// <summary>회전판 · 손잡이 · 가운데 단추의 반지름과, 누르고 이만큼 움직여야 끄는 것으로 볼 거리(화면 px).</summary>
        const float DialR = 84f, KnobR = 8f, HubR = 14f, Slip = 5f;
        /// <summary>길에 맞춘 자리에서 옮길 수 있는 거리 · 높이(m, 세이브가 받는 100m 안) · 다리 옆 받침에 선 것이 옮길 수 있는 거리.</summary>
        internal const float Farthest = 60f, Tallest = 30f;
        const float Shelved = 15f;
        const int DialN = 48;

        static readonly List<Vector2> dial = new(DialN);
        static Grip grip, under;
        static Sign held;
        static bool slid;
        /// <summary>누른 자리(화면) · 거기서 안내판 발치까지(화면) · 안내판에서 누른 곳까지(지도).</summary>
        static Vector2 pressed, toFoot;
        static Vector3 arm;
        static Vector3 wasShift, wasSpot;
        static float wasTurn;

        /// <summary>끌어서 옮기고 돌릴 수 있는 안내판(고치는 중인 것).</summary>
        static Sign Adjusting => pane == Pane.List && Moving == null && tool != null && tool.Row < 0 ? Picked : null;

        /// <summary>지금 끌고 있는 안내판.</summary>
        public static Sign Held => grip != Grip.None ? held : null;

        // ---------------- 마우스 (SignTool 이 프레임마다 부름)

        /// <summary>끄는 중이면 마우스를 따라감. 끌고 있지 않으면 false.</summary>
        public static bool Drag(Camera cam)
        {
            if (grip == Grip.None) return false;
            if (Adjusting != held || !Input.GetMouseButton(0))
            {
                if (grip == Grip.Move && !slid && Adjusting == held) Touch(cam, held);
                else if (grip == Grip.Move && slid && held.Sub != 0) Route.Again(held);
                grip = Grip.None;
                return false;
            }
            if (Input.GetMouseButtonDown(1))
            {
                DropGrip();
                return true;
            }
            Vector2 mouse = Input.mousePosition;
            if (!slid && (mouse - pressed).magnitude < Slip * Draw.S) return true;
            slid = true;
            if (!Floor(cam, grip == Grip.Move ? mouse + toFoot : mouse, wasSpot.y, out var at)) return true;
            if (grip == Grip.Turn)
            {
                if (SignTool.Flat(at, wasSpot) > 0.1f) held.Turn = Turned(wasTurn, arm, at - wasSpot);
                return true;
            }
            held.Shift = Moved(held.At, held.Yaw, at, wasShift.y, held.ShelfL + held.ShelfR > 0f ? Shelved : Farthest);
            // 기둥 하나로 땅에 선 것은 옮긴 자리의 땅 높이를 따라감
            if (!Faces.Gantry(held.Kind) && held.ShelfL + held.ShelfR <= 0f && !SignTool.High(wasSpot.y, wasSpot))
            {
                var land = Singleton<TerrainManager>.instance;
                held.Shift.y = Mathf.Clamp(wasShift.y + land.SampleDetailHeight(held.Spot) - land.SampleDetailHeight(wasSpot), -Tallest, Tallest);
            }
            return true;
        }

        /// <summary>마우스가 회전판이나 가운데 단추 위에 있으면 true, 누르면 끌기 시작.</summary>
        public static bool OnDial(Camera cam)
        {
            var s = Adjusting;
            under = s == null ? Grip.None : Touching(cam, s, Point(Input.mousePosition));
            if (under == Grip.None) return false;
            if (Input.GetMouseButtonDown(0)) Grab(cam, s, under);
            return true;
        }

        /// <summary>안내판을 누름: 고르고, 누른 채 움직이면 바로 옮김.</summary>
        public static void Press(Camera cam, Sign s)
        {
            if (s != Adjusting) Pick(s);
            Grab(cam, s, Grip.Move);
        }

        public static void OffDial() => under = grip = Grip.None;

        /// <summary>끌던 것을 누르기 전으로 되돌리고 놓음.</summary>
        static bool DropGrip()
        {
            if (grip == Grip.None) return false;
            grip = Grip.None;
            held.Turn = wasTurn;
            held.Shift = wasShift;
            if (held.Sub != 0) Route.Again(held); // 끄는 동안 쟀을 수 있음
            return true;
        }

        static void Grab(Camera cam, Sign s, Grip how)
        {
            held = s;
            wasTurn = s.Turn;
            wasShift = s.Shift;
            wasSpot = s.Spot;
            pressed = Input.mousePosition;
            var foot = cam.WorldToScreenPoint(wasSpot);
            if (foot.z <= 0f || how == Grip.Turn && !Floor(cam, pressed, wasSpot.y, out arm)) return;
            toFoot = (Vector2)foot - pressed;
            arm -= wasSpot;
            slid = false;
            grip = how;
            GUIUtility.keyboardControl = 0;
        }

        /// <summary>화면의 점이 가리키는 높이 y 의 자리. 하늘을 가리키면 false.</summary>
        static bool Floor(Camera cam, Vector2 screen, float y, out Vector3 at)
        {
            var ray = cam.ScreenPointToRay(screen);
            float t = ray.direction.y < -0.01f ? (y - ray.origin.y) / ray.direction.y : 0f;
            at = ray.origin + ray.direction * t;
            return t > 0f;
        }

        /// <summary>from 쪽을 잡고 to 쪽으로 돌렸을 때의 각도(1도 단위, -180 ~ 180, 위에서 볼 때 오른쪽이 +).</summary>
        internal static float Turned(float start, Vector3 from, Vector3 to) =>
            Mathf.DeltaAngle(0f, Mathf.Round(start + (Mathf.Atan2(to.x, to.z) - Mathf.Atan2(from.x, from.z)) * Mathf.Rad2Deg));

        /// <summary>안내판이 to 에 서게 하는 Sign.Shift(10cm 단위, Sign.Spot 의 거꾸로).</summary>
        internal static Vector3 Moved(Vector3 at, float yaw, Vector3 to, float height, float most = Farthest)
        {
            float co = Mathf.Cos(yaw * Mathf.Deg2Rad), si = Mathf.Sin(yaw * Mathf.Deg2Rad), x = to.x - at.x, z = to.z - at.z;
            float Step(float v) => Mathf.Clamp(Mathf.Round(v * 10f) / 10f, -most, most);
            return new Vector3(Step(x * co - z * si), height, Step(x * si + z * co));
        }

        // ---------------- 회전판

        static Vector2 Point(Vector3 screen) => new Vector2(screen.x, Screen.height - screen.y) / Draw.S;

        static bool Seen(Camera cam, Vector3 world, out Vector2 at)
        {
            var s = cam.WorldToScreenPoint(world);
            at = Point(s);
            return s.z > 0f;
        }

        /// <summary>회전판 둘레의 점을 dial 에 담음. 지도에 누운 원이고 크기는 화면에서 늘 같음. 카메라 뒤로 넘어가면 false.</summary>
        static bool Dial(Camera cam, Sign s, out Vector2 hub, out Vector2 knob, out float r)
        {
            dial.Clear();
            var at = s.Spot;
            r = 2f * Vector3.Distance(cam.transform.position, at) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height) * DialR * Draw.S;
            knob = default;
            // 손잡이는 판 앞면이 보는 쪽
            if (!Seen(cam, at, out hub) || !Seen(cam, at - Ahead(s.Face) * r, out knob)) return false;
            for (int i = 0; i < DialN; i++)
            {
                if (!Seen(cam, at + Ahead(i * 360f / DialN) * r, out var p)) return false;
                dial.Add(p);
            }
            return true;
        }

        static Vector3 Ahead(float deg) => new(Mathf.Sin(deg * Mathf.Deg2Rad), 0f, Mathf.Cos(deg * Mathf.Deg2Rad));

        static Grip Touching(Camera cam, Sign s, Vector2 mouse)
        {
            const float Slack = 5f;
            if (!Dial(cam, s, out var hub, out var knob, out _)) return Grip.None;
            if ((mouse - knob).magnitude < KnobR + Slack) return Grip.Turn;
            if ((mouse - hub).magnitude < HubR + Slack) return Grip.Move;
            for (int i = 0; i < DialN; i++)
            {
                Vector2 a = dial[i], d = dial[(i + 1) % DialN] - a;
                float t = Mathf.Clamp01(Vector2.Dot(mouse - a, d) / Mathf.Max(0.01f, d.sqrMagnitude));
                if ((mouse - a - d * t).magnitude < Slack + 2f) return Grip.Turn;
            }
            return Grip.None;
        }

        static void DialPaint()
        {
            var s = Adjusting;
            var cam = Camera.main;
            if (!Draw.Repaint || s == null || cam == null || !Dial(cam, s, out var hub, out var knob, out float r)) return;
            var on = grip != Grip.None ? grip : under;
            float line = on == Grip.Turn ? 4f : 3f, edge = Ux.MarkHalo * 2f;
            Draw.Polyline(dial, line + edge, Pal.MapEdge, true);
            Draw.Line(hub, knob, line + edge, Pal.MapEdge);
            Draw.Polyline(dial, line, Pal.MapArea, true);
            Draw.Line(hub, knob, line, Pal.MapArea);
            // 돌리기 전 방향
            var back = Ahead(s.Yaw) * r;
            if (s.Turn != 0f && Seen(cam, s.Spot - back * 0.88f, out var a) && Seen(cam, s.Spot - back * 1.12f, out var b))
            {
                Draw.Line(a, b, line + edge, Pal.MapEdge);
                Draw.Line(a, b, line, Pal.MapArea);
            }
            Handle(knob, on == Grip.Turn ? KnobR + 2f : KnobR);
            Handle(hub, on == Grip.Move ? HubR + 2f : HubR);
            Draw.Icon(IcMove, new Rect(hub.x - Ux.IconS * 0.5f, hub.y - Ux.IconS * 0.5f, Ux.IconS, Ux.IconS), Pal.MapArea, 24f, 2f);
            if (grip == Grip.Turn) Tag(knob, Way(s.Turn, "왼쪽 ", "오른쪽 ", "0", "도"), null, knob.y > hub.y); // 가운데 손잡이를 가리지 않게 바깥쪽에
            else if (grip == Grip.Move && slid) Tag(hub, Way(s.Shift.x, "왼쪽 ", "오른쪽 ", "0.0", "m"), Way(s.Shift.z, "뒤 ", "앞 ", "0.0", "m"));
        }

        static void Handle(Vector2 at, float r)
        {
            Draw.Dot(at, r + Ux.MarkHalo, Pal.MapArea);
            Draw.Dot(at, r, Pal.MapHandle);
        }

        static void Tag(Vector2 at, string name, string sub, bool below = false) => MapLabel.Paint(MapLabel.At(at + new Vector2(0f, below ? MapLabel.H + HubR * 2f : -HubR), name, sub), name, sub, MapLabel.State.Hot);

        static string Way(float v, string less, string more, string form, string unit)
        {
            string number = Mathf.Abs(v).ToString(form, CultureInfo.InvariantCulture);
            return (number == 0f.ToString(form, CultureInfo.InvariantCulture) ? "" : v < 0f ? less : more) + number + unit;
        }

        // ---------------- 설정 판

        static void Adjust(Sign s, float w)
        {
            Fact(w, "회전", Way(s.Turn, "왼쪽 ", "오른쪽 ", "0", "도"));
            Fact(w, "자리", Way(s.Shift.x, "왼쪽 ", "오른쪽 ", "0.0", "m") + " · " + Way(s.Shift.z, "뒤 ", "앞 ", "0.0", "m"));
            void Lift(float by) => s.Shift.y = Mathf.Clamp(Mathf.Round((s.Shift.y + by) * 10f) / 10f, -Tallest, Tallest);
            Stepper.In(Capped("높이", w), Way(s.Shift.y, "-", "+", "0.0", "m"), () => Lift(-0.1f), () => Lift(0.1f), "낮추기", "높이기", canMinus: s.Shift.y > -Tallest, canPlus: s.Shift.y < Tallest);
        }

        static void Settle(Sign s, float w)
        {
            fy += Gap;
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "처음 자리로", Tone.Neutral, default, default, enabled: s.Turn != 0f || s.Shift != Vector3.zero))
            {
                s.Turn = 0f;
                s.Shift = Vector3.zero;
                if (s.Sub != 0) Route.Again(s);
            }
            fy += Ux.BtnH + Gap;
            Small(w, "지도에서 안내판을 끌면 옮겨지고, 둘레의 회전판을 끌면 돌아가요.");
        }
    }
}
