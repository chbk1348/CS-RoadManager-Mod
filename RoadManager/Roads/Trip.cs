using System;
using ColossalFramework;
using ColossalFramework.UI;
using CSModernUX;
using RoadManager.Signs;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Roads
{
    /// <summary>
    /// 차 정보 창 바로 아래의 작은 카드: 그 차가 어느 나들목으로 나가는지, 어느 분기점에서 갈아타는지, 어느 휴게소에서 쉬는지.
    /// 게임이 찾아 둔 길을 읽기만 함. 메인 스레드 전용.
    /// </summary>
    internal static class Trip
    {
        /// <summary>앞길에서 찾은 것. Going = 이미 갈림목을 돌아 연결로에 있음.</summary>
        internal struct Found
        {
            public Place Going, Out, Next;
            public float OutFar, NextFar;
        }

        const int Most = 128;
        /// <summary>글을 다시 짓는 시간(초) · 이보다 가까우면 '나가는 중'(m).</summary>
        const float Again = 0.5f, Close = 500f;

        static readonly string[] Panels = { "CitizenVehicleWorldInfoPanel", "TouristVehicleWorldInfoPanel", "CityServiceVehicleWorldInfoPanel", "PublicTransportVehicleWorldInfoPanel" };
        static readonly UIComponent[] boxes = new UIComponent[Panels.Length];
        static readonly ushort[] way = new ushort[Most];

        static int shown;
        static float shownAt = -1f;
        static string first, second;

        internal static void Clear()
        {
            shown = 0;
            first = second = null;
        }

        // ---------------- 화면

        internal static void OnGUI()
        {
            ushort id = WorldInfoPanel.GetCurrentInstanceID().Vehicle;
            if (id == 0) return;
            var box = Box();
            if (box == null) return;
            if (id != shown || Time.realtimeSinceStartup - shownAt > Again)
            {
                shown = id;
                shownAt = Time.realtimeSinceStartup;
                first = second = null;
                try
                {
                    Read(id);
                }
                catch (Exception e)
                {
                    shownAt += 30f;
                    CSModernLog.Exception(e, "차가 가는 곳 읽기 · 잠시 뒤 다시");
                }
            }
            if (first == null) return;
            Draw.Begin();
            // 게임 UI 좌표 → 논리 좌표
            float k = 1f / (Draw.S * (box.GetUIView().GetScreenResolution().y / Screen.height));
            float w = Mathf.Max(box.width * k, Mathf.Max(Draw.TextWidth(first, Ux.FontBody, true), second == null ? 0f : Draw.TextWidth(second, Ux.FontCaption, false)) + Ux.InnerPadX * 2f);
            float h = Ux.InnerPadY * 2f + Ux.LineBody + (second == null ? 0f : Ux.LineCaption);
            var p = box.absolutePosition;
            float y = (p.y + box.height) * k + Ux.Step8;
            // 아래에 자리가 없으면 창 위로
            if (y + h > Draw.Height) y = Mathf.Max(0f, p.y * k - h - Ux.Step8);
            var r = new Rect(Mathf.Clamp(p.x * k, 0f, Mathf.Max(0f, Draw.Width - w)), y, w, h);
            Surface.Frame(r, Surface.Kind.Floating);
            var line = new Rect(r.x + Ux.InnerPadX, r.y + Ux.InnerPadY, w - Ux.InnerPadX * 2f, Ux.LineBody);
            Draw.TextFit(line, first, Ux.FontBody, Pal.InkTxt, true);
            if (second != null) Draw.TextFit(new Rect(line.x, line.yMax, line.width, Ux.LineCaption), second, Ux.FontCaption, Pal.InkSub);
        }

        static UIComponent Box()
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] == null) boxes[i] = UIView.library?.Get(Panels[i]);
                if (boxes[i] != null && boxes[i].isVisible) return boxes[i];
            }
            return null;
        }

        // ---------------- 글

        static void Read(ushort id)
        {
            var all = Singleton<VehicleManager>.instance.m_vehicles.m_buffer;
            id = all[id].GetFirstVehicle(id);
            if (id == 0 || all[id].Info == null || all[id].Info.m_vehicleType != VehicleInfo.VehicleType.Car) return;
            for (int i = 0; Guests.Get(i, out int car, out var at, out string lot) is var state && state != 0; i++)
            {
                if (car != id) continue;
                first = Guests.Name(at, lot) + (state == 2 ? "에서 쉬는 중" : "로 쉬러 가는 중");
                return;
            }
            ref var v = ref all[id];
            int n = Path(ref v, out int here);
            if (n == 0) return;
            var w = Bundle.Roads();
            // 지금 구간에서 다음 교차로까지는 남은 만큼만
            float left = n > here + 1 ? SignTool.Flat(w.Pos(Shared(w, way[here], way[here + 1])), v.GetLastFramePosition()) : 0f;
            Say(Look(w, way, n, here, left, s => Places.Of(s)), out first, out second);
        }

        /// <summary>차의 길에서 지나는 구간들(이미 지난 것도 조금). here = 지금 구간의 번호.</summary>
        static int Path(ref Vehicle v, out int here)
        {
            var units = Singleton<PathManager>.instance.m_pathUnits.m_buffer;
            uint unit = v.m_path;
            int n = 0, now = v.m_pathPositionIndex == 255 ? 0 : v.m_pathPositionIndex >> 1;
            here = 0;
            for (int slot = 0, i = 0; unit != 0 && n < Most && i < Most * 2; i++)
            {
                if (!units[unit].GetPosition(slot, out var pos)) break;
                if (n == 0 || way[n - 1] != pos.m_segment) way[n++] = pos.m_segment;
                if (i == now) here = n - 1;
                if (++slot < units[unit].m_positionCount) continue;
                unit = units[unit].m_nextPathUnit;
                slot = 0;
            }
            return n;
        }

        /// <summary>두 구간이 만나는 교차로(없으면 0).</summary>
        static ushort Shared(Walk w, ushort a, ushort b)
        {
            ushort s = w.Head(a, false), e = w.Head(a, true);
            return e == w.Head(b, false) || e == w.Head(b, true) ? e : s == w.Head(b, false) || s == w.Head(b, true) ? s : (ushort)0;
        }

        /// <summary>지나는 구간들에서 돌아 나가는 곳과 다음에 지나는 곳. 게임 밖에서도 검사.</summary>
        internal static Found Look(Walk w, ushort[] way, int n, int here, float left, Func<ushort, Place> of)
        {
            var f = new Found();
            float far = 0f;
            for (int i = 0; i < n - 1; i++)
            {
                ushort a = way[i], b = way[i + 1], node = Shared(w, a, b);
                if (i >= here) far += i == here ? left : w.Length(a);
                if (node == 0) continue;
                // 연결로가 일반도로나 다른 본선에 닿으면 다 나간 것
                if (i < here && (!w.Fast(b) || w.Merged(node, a, out _))) f.Going = null;
                var p = w.Fast(a) ? of(node) : null;
                if (p == null) continue;
                bool turns = w.Next(node, a) != b;
                if (i < here)
                {
                    f.Going = turns ? p : null;
                    continue;
                }
                if (turns)
                {
                    f.Out = p;
                    f.OutFar = far;
                    break;
                }
                if (f.Next != null || p == f.Going) continue;
                f.Next = p;
                f.NextFar = far;
            }
            return f;
        }

        internal static void Say(Found f, out string first, out string second)
        {
            first = second = null;
            string next = f.Next == null || f.Next == f.Out ? null : "다음은 " + f.Next.Spoken + " · " + Far(f.NextFar) + " 앞";
            if (f.Going != null) first = Turns(f.Going, true);
            else if (f.Out != null) first = Turns(f.Out, f.OutFar < Close) + " · " + Far(f.OutFar) + " 앞";
            if (first == null) first = next;
            else second = next;
        }

        static string Turns(Place p, bool now) => p.Spoken + p.Kind switch
        {
            PlaceKind.Jct => now ? "에서 갈아타는 중" : "에서 갈아탈 예정",
            PlaceKind.Sa or PlaceKind.Pa => now ? "로 들어가는 중" : "에 들를 예정",
            _ => now ? "으로 나가는 중" : "으로 나갈 예정",
        };

        internal static string Far(float m) => m < 950f ? Mathf.Max(1, Mathf.RoundToInt(m / 50f)) * 50 + "m" : (m / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "km";
    }

    /// <summary>주차장 그리기 모드의 휴게소로 가거나 쉬는 차(그 모드의 RestGuests). 그 모드가 없거나 모양이 다르면 아무도 없음.</summary>
    static class Guests
    {
        delegate int Reader(int i, out int vehicle, out Vector3 at, out string lot);

        static Reader reader;
        static bool asked;

        /// <summary>i 번째 차: 0 = 더 없음 · 1 = 가는 중 · 2 = 쉬는 중.</summary>
        internal static int Get(int i, out int vehicle, out Vector3 at, out string lot)
        {
            if (!asked)
            {
                asked = true;
                try
                {
                    foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                        if (a.GetName().Name == "CS-ParkingLot-Mod" && a.GetType("ParkingLotTool.Sim.RestGuests")?.GetMethod("Get") is { } get) reader = (Reader)Delegate.CreateDelegate(typeof(Reader), get);
                }
                catch (Exception e)
                {
                    CSModernLog.Exception(e, "주차장 그리기의 휴게소 손님 찾기 · 쉬는 차를 알리지 않음");
                }
            }
            if (reader != null) return reader(i, out vehicle, out at, out lot);
            vehicle = 0;
            at = default;
            lot = null;
            return 0;
        }

        /// <summary>모드를 다시 켜면 새 판을 찾게.</summary>
        internal static void Clear()
        {
            reader = null;
            asked = false;
        }

        /// <summary>그 휴게소의 이름: 우리 목록의 가까운 휴게소, 이름이 없으면 주차장에 지은 이름. 늘 '휴게소'로 끝남.</summary>
        internal static string Name(Vector3 at, string lot)
        {
            var p = Places.RestBy(at, 800f);
            return p != null && p.Name.Trim().Length > 0 ? p.Spoken : lot != null && lot.Trim().EndsWith("휴게소", StringComparison.Ordinal) ? lot.Trim() : "휴게소";
        }
    }
}
