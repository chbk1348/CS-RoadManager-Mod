using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.UI;
using CSModernUX;
using RoadManager.Fixtures;
using RoadManager.Markings;
using RoadManager.Roads;
using RoadManager.Traffic;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>
    /// 안내판 놓기 화면(캔버스 '[CSModernUX 4.0] Road Manager 표지판 배치'): 왼쪽 메뉴 + 설정 판. 열린 동안 게임 UI 를 숨김.
    /// 입력칸을 고르면 미리보기와 길 위의 판에서 그 글자를 짚어 줌. 메인 스레드 전용.
    /// </summary>
    internal static partial class Editor
    {
        /// <summary>메뉴 칸. 앞 넷은 Kind 의 차례와 같음. Miles · Led · Gate 는 국도 쪽, FastMiles · FastLed · Set 은 고속도로 쪽.</summary>
        enum Pane { Guide, Highway, Ahead, Miles, List, Lines, Set, Flow, Led, Fixture, Places, Rest, Toll, Gate, FastMiles, FastLed, Fork, Marking, Street, Notice }

        const float MenuW = 232f, Pad = Ux.Step16, Gap = Ux.Step8, FieldH = Ux.BtnSmallH;
        const string IcStop = "M7 3v7M5 3v5h4V3M7 10v11M16 21v-8M16 3c-2 0-3 2-3 5s1 5 3 5 3-2 3-5-1-5-3-5z";
        const string IcStreet = "M12 21V3M12 5h8l2 2.5-2 2.5h-8M12 11H4L2 13.5 4 16h8M8 21h8", IcNotice = "M12 4L21 19H3zM12 10v4M12 16.5h.01";
        const string IcFork = "M12 21v-8M12 13L5 6M5 10V6h4M12 13l7-7M15 6h4v4", IcToll = "M4 21V8h5v13M2 21h9M9 11h12M13 11v3M17 11v3M4 8l2.5-3L9 8";
        const string IcSign = "M12 21V4M5 6h11l3 3-3 3H5zM8 21h8", IcGantry = "M4 21V4h16v17M4 7h16M7 7v6h4V7M13 7v6h4V7", IcAhead = "M9 21V3M6 6l3-3 3 3M9 16l8-8M12 8h5v5", IcMiles = "M4 5h16v12H4zM8 9h3M15 9h1M8 13h3M15 13h1M12 17v4", IcList = "M9 6h11M9 12h11M9 18h11M4.5 6h.01M4.5 12h.01M4.5 18h.01", IcDel = "M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13", IcMove = "M12 3v18M3 12h18M9 6l3-3 3 3M9 18l3 3 3-3M6 9l-3 3 3 3M18 9l3 3-3 3";

        static readonly string[] Countries = { "한국", "일본" }, Colors = { "교외 녹색", "시내 파랑" }, KrRoutes = { "없음", "국도", "고속" }, JpRoutes = { "없음", "국도", "지방도" }, Sides = { "없음", "동 E", "서 W", "남 S", "북 N" };
        static readonly string[] KrRouteKeys = { "", "n", "e" }, JpRouteKeys = { "", "n", "p" }, PaneNames = { "방향 안내판", "출구 · 분기점 안내판", "출구 예고", "이정표", "놓은 안내판", "노선", "출구 안내판 세트", "교통 상황판", "전광판", "시설물", "분기점 · 나들목", "휴게소 예고", "요금소 예고", "입구 안내판 세트", "이정표", "전광판", "분기점 예고", "노면 표시", "도로명 안내판", "주의 · 지시 표지" }, Turns = { "왼쪽", "오른쪽" }, TurnKeys = { "l", "r" }, Grounds = { "길에 맞춤", "자유" }, Poles = { "문형", "한쪽", "양쪽" }, Shapes = { "출구 화살표", "분기점 Y형" }, SmallNames = { "나가는 곳", "고속도로 입구", "진입부" }, KrShops = { "식사 · 주유 · 정비", "식사 · 주유 · 숙박 · 정비", "식사 · 주유", "식사", "소풍(나무와 탁자)" }, KrShopKeys = { "fgr", "fgsr", "fg", "f", "t" }, JpShops = { "주유 · 식사 · 정비", "주유 · 식사", "식사", "커피", "주차만" }, JpShopKeys = { "gfr", "gf", "f", "c", "" }, SideKeys = { "", "동E", "서W", "남S", "북N" };

        static SignTool tool;
        static Pane pane;
        static bool japan, uiHidden, loose = true;
        static Rect menu, panel;
        /// <summary>대어 보는 안내판: Kind 의 앞 여덟과 한국 분기점 예고(Y형).</summary>
        static readonly Sign[] drafts = new Sign[9];

        static int DraftAt => pane switch
        {
            Pane.Fork => japan ? (int)Kind.JpAhead : 8,
            Pane.Ahead => (int)Kind.KrAhead, // 일본형 예고는 분기점 예고 하나
            Pane.FastMiles => (int)Pane.Miles * 2 + (japan ? 1 : 0),
            _ => (int)pane * 2 + (japan ? 1 : 0),
        };

        /// <summary>길 끝선에 맞추지 않고 누른 자리에 그대로 놓음.</summary>
        public static bool Loose => loose;

        /// <summary>대어 보는 휴게소 · 요금소 예고(한국 · 일본씩).</summary>
        static readonly Sign[] stops = new Sign[4];

        static Sign StopDraft
        {
            get
            {
                int at = (pane == Pane.Toll ? 2 : 0) + (japan ? 1 : 0);
                return stops[at] ??= Sign.New(Kind.KrRest + at);
            }
        }

        /// <summary>목록이나 지도에서 고른 것 · 옮기는 중인 것(놓을 때까지 제자리에 둠).</summary>
        public static Sign Picked, Moving;

        static float changedAt = -1f;

        public static bool Open => tool != null && ToolsModifierControl.toolController != null && ToolsModifierControl.toolController.CurrentTool == tool;

        static Sign Current => pane is Pane.Lines or Pane.Flow or Pane.Fixture or Pane.Places or Pane.Marking ? null : pane is Pane.Set or Pane.Gate ? SetForm : Moving != null ? tool.Draft : pane == Pane.List ? Picked : pane is Pane.Led or Pane.FastLed ? LedDraft : pane is Pane.Rest or Pane.Toll ? StopDraft : pane == Pane.Street ? StreetDraft : pane == Pane.Notice ? NoticeDraft : drafts[DraftAt];

        public static void Toggle()
        {
            if (Open)
            {
                Close();
                return;
            }
            var tc = ToolsModifierControl.toolController;
            if (tc == null) return;
            for (int i = 0; i < drafts.Length; i++) drafts[i] ??= Sign.New(i < 8 ? (Kind)i : Kind.KrFork);
            if (tool == null) tool = tc.gameObject.GetComponent<SignTool>() ?? tc.gameObject.AddComponent<SignTool>();
            tc.CurrentTool = tool;
            Lift();
            Route.AgainAll();
            Lines.SolveAll();
            Show(Pane.Guide);
        }

        public static void Close()
        {
            if (Open) ToolsModifierControl.SetTool<DefaultTool>();
            GUIUtility.keyboardControl = 0;
        }

        /// <summary>도시를 내릴 때.</summary>
        public static void Reset()
        {
            Close();
            GameUi(false);
            InputBlocker.Release();
            for (int i = 0; i < drafts.Length; i++) Drop(ref drafts[i]);
            EndMove();
            Picked = null;
            DropPreview();
            Route.Clear();
            StopTyping();
            listFrom = null;
            suitFrom = null;
            suits.Clear();
            tool = null;
            LeaveLines();
            LeaveSet();
            LeaveFixture();
            LeavePlaces();
            LeaveMarking();
            Bundle.Clear();
            for (int i = 0; i < leds.Length; i++) Drop(ref leds[i]);
            for (int i = 0; i < stops.Length; i++) Drop(ref stops[i]);
            for (int i = 0; i < forms.Length; i++) forms[i] = null;
            DropNotices();
            DropBadges();
        }

        /// <summary>옮기기를 끝냄. 대어 보느라 만든 사본의 모양은 버림.</summary>
        static void EndMove()
        {
            if (Moving == null) return;
            if (tool != null && tool.Draft != null)
            {
                World.Free(tool.Draft);
                tool.Draft = null;
            }
            Moving = null;
        }

        static void Drop(ref Sign s)
        {
            if (s != null) World.Free(s);
            s = null;
        }

        static void Show(Pane p)
        {
            pane = p;
            listFrom = null; // 노선을 고치면 연결된 판의 이름도 달라짐
            GUIUtility.keyboardControl = 0;
            EndMove();
            LeaveLines();
            LeaveSet();
            LeaveFixture();
            LeavePlaces();
            LeaveMarking();
            if (p == Pane.Fixture) Walls.Prune();
            if (p == Pane.Marking) CountMarkings();
            if (p != Pane.List) Picked = null;
            tool.Placed = false;
            tool.Row = -1;
            tool.Draft = p is Pane.List or Pane.Set or Pane.Gate or Pane.Flow or Pane.Fixture or Pane.Places or Pane.Marking ? null : Current;
            changedAt = 0f;
            ScrollArea.Reset("rmShape");
            ScrollArea.Reset("rmPut");
            ScrollArea.Reset("rmMarks");
        }

        /// <summary>오른쪽 클릭 · Esc: 끌던 것 되돌리기 → 목적지 찍기 그만두기 → 옮기기 그만두기 → 고른 것 풀기 → 도구 닫기.</summary>
        public static void Back()
        {
            if (DropGrip()) return;
            if (GUIUtility.keyboardControl != 0) GUIUtility.keyboardControl = 0;
            else if (tool.Row >= 0) tool.Row = -1;
            else if (Moving != null) EndMove();
            else if (Picked != null) Picked = null;
            else if (OnSet && sites.Length > 0) LeaveSet();
            else if (!LineBack() && !FixtureBack() && !PlaceBack() && !MarkingBack()) Close();
        }

        /// <summary>고르고 있던 줄의 목적지를 이 자리로.</summary>
        public static void Aim(Vector3 at)
        {
            var s = Current;
            if (s != null && tool.Row < s.To.Length)
            {
                s.To[tool.Row] = new Dest { Set = true, At = at };
                Numbers.Untie(s, tool.Row * (s.Text.Length / s.To.Length));
                Places.Row(s, tool.Row, Places.Near(at, 400f));
                if (pane == Pane.List && Moving == null) Route.Again(s);
                Changed();
            }
            tool.Row = -1;
        }

        /// <summary>놓은 안내판을 고치기로. 새로 놓던 중이어도 바로 넘어감.</summary>
        public static void Pick(Sign s)
        {
            listFrom = null; // 고치면 이름이 달라짐
            if (pane != Pane.List) Show(Pane.List);
            Picked = s;
            GUIUtility.keyboardControl = 0;
            changedAt = 0f;
        }

        /// <summary>지금 자리에 놓음.</summary>
        public static void Put()
        {
            var made = tool.Draft.Copy();
            var all = new List<Sign>(SignSave.All);
            if (Moving != null)
            {
                int i = all.IndexOf(Moving);
                World.Free(Moving);
                if (i >= 0) all[i] = made;
                else all.Add(made);
                EndMove();
                Picked = made;
            }
            else all.Add(made);
            SignSave.All = all.ToArray();
            Route.Again(made);
        }

        static void Remove(Sign s)
        {
            var all = new List<Sign>(SignSave.All);
            int at = all.IndexOf(s);
            all.Remove(s);
            SignSave.All = all.ToArray();
            World.Free(s);
            EndMove();
            Picked = null;
            tool.Row = -1;
            Toast.Show("안내판을 지웠어요", ToastKind.Info, "되돌리기", null, () =>
            {
                var back = new List<Sign>(SignSave.All);
                back.Insert(Mathf.Clamp(at, 0, back.Count), s);
                SignSave.All = back.ToArray();
            });
        }

        // ---------------- 프레임

        public static void Update()
        {
            bool open = Open;
            Route.Tick();
            Lines.Tick();
            Places.Tick();
            if (toldAt >= 0f && Time.realtimeSinceStartup - toldAt > 0.7f)
            {
                toldAt = -1f;
                Numbers.Sync(); // 이름이 없어 비어 있던 판도 채움
            }
            Speeds.Tick();
            Talk.Tick();
            Leds.Tick();
            if (open && pane == Pane.Flow) Flows.Tick();
            else Layer.Free();
            GameUi(open);
            InputBlocker.Begin("RoadManager");
            if (open && !UIView.HasModalInput())
            {
                InputBlocker.Add(menu);
                if (panel.width > 0f) InputBlocker.Add(panel);
                if (focused >= 0 && onRoad) InputBlocker.Add(box);
                if (Input.GetKeyDown(KeyCode.Escape)) Back();
            }
            InputBlocker.End();
            // 글을 다 쓸 때까지 잠깐 기다렸다 길 위의 판을 다시 그림
            if (open && changedAt >= 0f && Time.realtimeSinceStartup - changedAt > 0.3f)
            {
                changedAt = -1f;
                var s = Current;
                if (OnSet) Rewrite();
                else if (s != null) World.Free(s);
            }
        }

        /// <summary>도구가 열린 동안 게임 UI 를 숨김(그리기와 입력만 끔). 게임 창이 떠 있으면 숨기지 않음.</summary>
        static void GameUi(bool hide)
        {
            var view = UIView.GetAView();
            if (view == null) return;
            if (hide && !UIView.HasModalInput())
            {
                Drawn(view, false);
                uiHidden = true;
                InputBlocker.TakeMouse();
            }
            else if (uiHidden)
            {
                uiHidden = false;
                Drawn(view, view.enabled ? true : null);
            }
        }

        static void Drawn(UIView view, bool? on)
        {
            if (on.HasValue && view.uiCamera != null && view.uiCamera.enabled != on.Value) view.uiCamera.enabled = on.Value;
            var input = view.GetComponent<UIInput>();
            if (input != null && input.enabled != (on != false)) input.enabled = on != false;
        }

        public static void OnGUI()
        {
            if (UIView.HasModalInput()) return;
            if (!Open)
            {
                menu = panel = default;
                GUI.depth = 10; // 다른 모드 창 뒤에
                if (Event.current.type == EventType.Repaint && UIView.GetAView()?.enabled == true)
                {
                    bool routes = Setting.Current.RouteMarks && Lines.All.Length > 0, spots = Setting.Current.PlaceMarks && Places.All.Length > 0;
                    if (routes || spots) Draw.Begin();
                    placed.Clear();
                    if (routes) RouteMarks();
                    if (spots) PlaceMarks();
                    if (Setting.Current.CarNotes) Trip.OnGUI();
                }
                return;
            }
            GUI.depth = 0;
            Draw.Begin();
            placed.Clear();
            if (OnLines || Setting.Current.RouteMarks) RouteMarks();
            if (OnLines) LineLabels();
            else if (OnSet) SetLabels();
            else if (OnFlow) FlowLabels();
            if (OnPlaces || tool.Row >= 0) PlaceLabels();
            else if (Setting.Current.PlaceMarks) PlaceMarks();
            LedLabel();
            FarLabels();
            DialPaint();
            if (OnFixture) FixtureLabel();
            if (OnMarking) MarkingLabel();
            Spots();
            Menu();
            if (Docked) Dock();
            else Panel();
            if (Docked) Toast.Avoid(panel);
            Toast.Flush();
            Select.Flush();
            Draw.EndInput();
        }

        // ---------------- 메뉴

        static void Menu()
        {
            menu = new Rect(0f, 0f, MenuW, Draw.Height);
            const float pad = Ux.Step12, b = Ux.BtnSmallH;
            if (Draw.Repaint)
            {
                Draw.Fill(menu, Pal.GroundPage);
                Draw.Fill(new Rect(menu.xMax - 1f, 0f, 1f, menu.height), Pal.Hairline);
                Draw.TextFit(new Rect(pad * 2f, pad, MenuW - pad * 3f - b, b), "Road Manager", Ux.FontTitle, Pal.InkTxt, true);
            }
            if (IconButton.Paint(new Rect(MenuW - pad - b, pad, b, b), Icons.Close, "나가기", on: Surface.Kind.Ground)) Close();
            float y = pad + b + Ux.Step8;
            Head(ref y, "도로");
            Item(ref y, Pane.Lines, IcLine, Lines.All.Length.ToString());
            Item(ref y, Pane.Places, IcPlace, Placed().ToString());
            Item(ref y, Pane.Fixture, IcFixture, FixtureSave.All.Length.ToString());
            Item(ref y, Pane.Marking, IcMarking, MarkingSave.All.Length.ToString());
            Head(ref y, "안내판");
            Road(ref y, "국도(지방도)");
            Item(ref y, Pane.Guide, IcSign, null, Ux.Step16);
            Item(ref y, Pane.Street, IcStreet, null, Ux.Step16);
            Item(ref y, Pane.Miles, IcMiles, null, Ux.Step16);
            Item(ref y, Pane.Led, IcLed, null, Ux.Step16);
            Item(ref y, Pane.Gate, IcSet, null, Ux.Step16);
            Road(ref y, "고속도로");
            Item(ref y, Pane.FastMiles, IcMiles, null, Ux.Step16);
            Item(ref y, Pane.Ahead, IcAhead, null, Ux.Step16);
            Item(ref y, Pane.Fork, IcFork, null, Ux.Step16);
            Item(ref y, Pane.Highway, IcGantry, null, Ux.Step16);
            Item(ref y, Pane.Rest, IcStop, null, Ux.Step16);
            Item(ref y, Pane.Toll, IcToll, null, Ux.Step16);
            Item(ref y, Pane.FastLed, IcLed, null, Ux.Step16);
            Item(ref y, Pane.Set, IcSet, null, Ux.Step16);
            Road(ref y, "모든 길");
            Item(ref y, Pane.Notice, IcNotice, null, Ux.Step16);
            Head(ref y, "교통");
            Item(ref y, Pane.Flow, IcFlow, null);
            Head(ref y, "관리");
            Item(ref y, Pane.List, IcList, SignSave.All.Length.ToString());
        }

        static void Head(ref float y, string text)
        {
            y += Ux.GroupGap;
            if (Draw.Repaint) Draw.Text(new Rect(Ux.Step24, y, MenuW - Ux.Step24 * 2f, Ux.LineCaption), text, Ux.FontCaption, Pal.InkSub);
            y += Ux.LineCaption + Ux.Step4;
        }

        /// <summary>안내판을 나누는 길 종류: 아래 칸들의 윗자리라 누르지 않음.</summary>
        static void Road(ref float y, string text)
        {
            if (Draw.Repaint) Draw.TextFit(new Rect(Ux.Step24, y, MenuW - Ux.Step24 * 2f, Ux.BtnSmallH), text, Ux.FontBody, Pal.InkTxt, true);
            y += Ux.BtnSmallH;
        }

        static void Item(ref float y, Pane p, string icon, string value, float indent = 0f)
        {
            var r = new Rect(Ux.Step12 + indent, y, MenuW - Ux.Step24 - indent, Ux.BtnSmallH);
            y += r.height;
            bool on = pane == p;
            if (Draw.Repaint)
            {
                if (on) Draw.Round(r, Look.PastelFill, Ux.RadiusCtrl);
                else if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                Color ink = on ? Look.PastelInk : Pal.InkTxt;
                Draw.Icon(icon, new Rect(r.x + Ux.NavPadX, Mathf.Round(r.center.y - Ux.IconM * 0.5f), Ux.IconM, Ux.IconM), ink, 24f, 1.5f);
                Draw.TextFit(new Rect(r.x + Ux.NavPadX + Ux.IconM + Ux.IconTextGap, r.y, r.width - (value != null ? Ux.Step64 : Ux.NavPadX * 2f + Ux.IconM + Ux.IconTextGap), r.height), PaneNames[(int)p], Ux.FontBody, ink, on);
                if (value != null) Draw.Num(new Rect(r.xMax - Ux.NavPadX - Ux.Step40, r.y, Ux.Step40, r.height), value, Ux.FontCaption, on ? Look.PastelInk : Pal.InkSub);
            }
            if (Draw.Button(r) && !on) Show(p);
        }

        // ---------------- 설정 판

        static float bodyH = 600f, fy;

        static void Panel()
        {
            bool inner = OnLines ? line != null : OnPlaces ? place != null : OnFixture ? fixPick != null : OnMarking && markPick != null;
            float w = OnLines || OnFixture || OnPlaces || OnMarking ? LineW : pane == Pane.List ? 296f : 460f, headH = Pad + Ux.LineTitle + Ux.Step4;
            string title = !inner ? PaneNames[(int)pane] : OnPlaces ? "고치기" : OnFixture ? FixNames[(int)fixPick.Kind] + " 고치기" : OnMarking ? "교차로 고치기" : editing != null ? "노선 고치기" : "노선 긋기";
            float h = Mathf.Min(bodyH, Draw.Height - Pad * 2f - headH);
            panel = new Rect(MenuW + Pad, Pad, w, headH + h);
            if (Draw.Repaint)
            {
                Draw.Box(panel, Pal.GroundCard, Pal.Hairline, Ux.RadiusCard);
                Draw.TextFit(new Rect(panel.x + Pad, panel.y + Pad, w - Pad * 2f - Ux.BtnSmallH, Ux.LineTitle), title, Ux.FontTitle, Pal.InkTxt, true);
            }
            if (inner && IconButton.Paint(new Rect(panel.xMax - Ux.Step12 - Ux.BtnSmallH, panel.y + Ux.Step12, Ux.BtnSmallH, Ux.BtnSmallH), Icons.Close, "목록으로"))
            {
                EndMove();
                tool.Row = -1;
                Picked = null;
                LineList();
                fixPick = null;
                place = null;
                SelectMarking(null);
                return;
            }
            ScrollArea.In(new Rect(panel.x, panel.y + headH, w, h), "rmForm" + (int)pane, bodyH, true, Body);
        }

        static void Body(Rect r)
        {
            fy = 0f;
            float w = panel.width - Pad * 2f;
            if (OnLines) LineBody(w);
            else if (OnFlow) FlowBody(w);
            else if (OnFixture) FixtureBody(w);
            else if (OnPlaces) PlaceBody(w);
            else if (OnMarking) MarkingBody(w);
            else List(w);
            if (Draw.Repaint) bodyH = fy + Pad;
        }

        static void Note(float w, string text)
        {
            if (Draw.Repaint) Draw.TextFit(new Rect(Pad, fy, w, Ux.LineBody), text, Ux.FontBody, Pal.InkSub);
            fy += Ux.LineBody + Ux.Step16;
        }

        const string Nothing = "새로 채울 것이 없어요. 노선을 긋거나 분기점 · 나들목에 이름을 적어 주세요";

        /// <summary>놓은 판 하나를 길을 보고 채움. 손으로 적은 칸도 바꾸므로 되돌릴 수 있게.</summary>
        static void AutoFill(Sign s)
        {
            var made = s.Copy();
            if (!Numbers.Fill(made, false, true))
            {
                Toast.Show(Nothing, ToastKind.Info);
                return;
            }
            Replace(s, made);
            Toast.Show("길을 보고 채웠어요", ToastKind.Success, "되돌리기", null, () =>
            {
                s.Off = made.Off; // 그 사이 켜고 끈 것은 그대로
                Replace(made, s);
            });
        }

        /// <summary>놓은 판 모두의 빈 칸을 채움. 손으로 적은 글은 그대로 둠.</summary>
        static void AutoFillAll()
        {
            var was = SignSave.All;
            var all = (Sign[])was.Clone();
            var filled = new string[all.Length][];
            int n = 0;
            for (int i = 0; i < all.Length; i++)
            {
                var made = all[i].Copy();
                made.Auto |= Numbers.Empty(made);
                if (Numbers.Fill(made, false, false)) n++;
                else if (made.Auto == all[i].Auto) continue;
                World.Free(all[i]);
                all[i] = made;
                filled[i] = (string[])made.Text.Clone();
                Route.Again(made);
            }
            SignSave.All = all;
            listFrom = null;
            if (n == 0)
            {
                Toast.Show(Nothing, ToastKind.Info);
                return;
            }
            Toast.Show($"안내판 {n}개를 채웠어요", ToastKind.Success, "되돌리기", null, () =>
            {
                // 그 사이 지우거나 글을 고친 것은 그대로 둠
                for (int i = 0; i < all.Length; i++)
                {
                    if (filled[i] == null || Array.IndexOf(SignSave.All, all[i]) < 0 || !all[i].Unfill(was[i], filled[i])) continue;
                    World.Free(all[i]);
                    Route.Again(all[i]);
                }
                listFrom = null;
            });
        }

        /// <summary>놓은 출구점 안내판의 기둥을 바꿈. 서는 자리가 달라 같은 길 · 같은 쪽(양쪽은 갈라지는 끝)에 다시 맞춤.</summary>
        static void Repole(Sign s, Kind kind)
        {
            var made = s.Copy();
            made.Restand(kind);
            made.Shift = Vector3.zero;
            string why = "이 안내판이 보는 길을 못 찾았어요";
            if (Route.Road(s, out ushort seg, out var mid, out _))
            {
                float half = Singleton<NetManager>.instance.m_segments.m_buffer[seg].Info.m_halfWidth;
                var at = mid + Quaternion.Euler(0f, s.Yaw, 0f) * Vector3.right * (s.Left ? -half : half);
                if (Faces.Twin(s.Kind) && Bundle.Before(s, ref seg, out var edge)) at = edge;
                Moving = s; // 바꾸는 자신과는 겹쳐도 됨
                // 손으로 옮긴 것은 그 자리에 둠. 문형과 기둥은 서는 기준이 달라 길에 다시 맞춤
                bool stay = s.Shift != Vector3.zero && s.ShelfL + s.ShelfR <= 0f && Faces.Gantry(s.Kind) == Faces.Gantry(kind);
                why = stay ? tool.Loose(made, s.Spot, seg) : tool.Snap(made, at, seg);
                Moving = null;
            }
            if (why != null)
            {
                Toast.Show(why, ToastKind.Info);
                return;
            }
            Replace(s, made);
        }

        /// <summary>옛 규칙으로 세운 것(갓길 안쪽 · 고가 옆 허공)을 길 끝이나 다리 옆 받침으로 옮김(도구를 열 때).</summary>
        static void Lift()
        {
            Sign[] all = null;
            var was = SignSave.All;
            for (int i = 0; i < was.Length; i++)
            {
                Moving = was[i]; // 자신과는 겹쳐도 됨
                var made = tool.Lifted(was[i]);
                Moving = null;
                if (made == null) continue;
                (all ??= (Sign[])was.Clone())[i] = made;
                World.Free(was[i]);
            }
            if (all != null) SignSave.All = all;
        }

        /// <summary>놓은 것을 바꾼 사본으로. 저장(시뮬레이션 스레드)이 종류와 글이 어긋난 것을 쓰지 않게 통째로 갈아 끼움.</summary>
        static void Replace(Sign s, Sign made)
        {
            var all = (Sign[])SignSave.All.Clone();
            int at = System.Array.IndexOf(all, s);
            if (at < 0) return;
            all[at] = made;
            SignSave.All = all;
            World.Free(s);
            Picked = made;
            Route.Again(made);
        }

        /// <summary>놓은 것: 옮기기 · 지우기.</summary>
        static void Kept(Sign s, float w)
        {
            float half = (w - Gap) * 0.5f;
            if (Button.Paint(new Rect(Pad, fy, half, Ux.BtnH), Moving != null ? "그만두기" : "옮기기", Tone.Neutral, default, default, IcMove))
            {
                tool.Row = -1;
                if (Moving != null) EndMove();
                else
                {
                    Moving = s;
                    tool.Placed = false;
                    tool.Draft = s.Copy();
                    tool.Draft.Shift = Vector3.zero; // 새 자리에서는 누른 곳에 바로 서게
                }
            }
            if (Button.Paint(new Rect(Pad + half + Gap, fy, half, Ux.BtnH), "지우기", Tone.Danger, default, default, IcDel)) Remove(Moving ?? s); // 옮기는 중의 s 는 사본
            fy += Ux.BtnH;
            int set = s.Set == 0 ? 0 : SetCount(s.Set);
            if (set < 2) return;
            fy += Gap;
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "함께 세운 " + set + "개 모두 지우기", Tone.Danger, default, default, IcDel)) RemoveSet(s.Set);
            fy += Ux.BtnH;
        }

        const string InJapanese = "한국어로 적으면 판에는 일본어로 그려요. 표에 없는 지명은 가타카나로 나와요.";

        static void Line(float w)
        {
            fy += Gap;
            if (Draw.Repaint) Draw.Fill(new Rect(Pad, fy, w, Ux.HairW), Pal.Hairline);
            fy += Ux.Step16;
        }

        static Rect Labelled(string text, float w)
        {
            if (Draw.Repaint) Draw.Text(new Rect(Pad, fy, w, FieldH), text, Ux.FontBody, Pal.InkTxt);
            var r = new Rect(Pad + w - 248f, fy, 248f, FieldH);
            fy += FieldH + Gap;
            return r;
        }

        static void Measured(float w, string label, string value)
        {
            if (Draw.Repaint)
            {
                Draw.Text(new Rect(Pad, fy, w, FieldH), label, Ux.FontBody, Pal.InkTxt);
                Draw.Text(new Rect(Pad, fy, w, FieldH), value, Ux.FontBody, Pal.InkSub, false, TextAnchor.MiddleRight);
            }
            fy += FieldH + Gap;
        }

        /// <summary>줄바꿈 같은 보이지 않는 글자를 뺌.</summary>
        internal static string Clean(string t)
        {
            foreach (char c in t)
                if (char.IsControl(c)) return new string(Array.FindAll(t.ToCharArray(), k => !char.IsControl(k)));
            return t;
        }

        /// <summary>대어 보는 판의 노선 칸이 저절로 바뀜: 길 위의 판과 미리보기를 바로 다시.</summary>
        internal static void Refilled(Sign s)
        {
            World.Free(s);
            previewAt = 0f;
        }

        static void Changed()
        {
            changedAt = Time.realtimeSinceStartup;
            previewAt = 0f; // 미리보기는 바로 다시(옛 판에 새 글을 그리지 않게)
        }

        // ---------------- 목록

        /// <summary>목록의 글(줄마다 이름 · 종류). 그릴 때마다 글을 합치지 않게 목록이 바뀔 때만 다시 만듦.</summary>
        static Sign[] listFrom;
        static string[] listText;

        static void ListText(Sign[] all)
        {
            if (listFrom == all) return;
            listFrom = all;
            listText = new string[all.Length * 2];
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                listText[i * 2] = s.Title;
                listText[i * 2 + 1] = (Faces.Korean(s.Kind) ? "한국 " : "일본 ") + (Faces.Notice(s.Kind) ? NoticeGroups[NoticeArt.Find(s.Text[0]).Group] + " 표지" : Faces.Street(s.Kind) ? PaneNames[(int)Pane.Street] : Faces.Led(s.Kind) ? "전광판" : Faces.Stand(s.Kind) > 0 ? PaneNames[(int)Pane.Highway] : Faces.Stop(s.Kind) ? PaneNames[(int)(Faces.Rest(s.Kind) ? Pane.Rest : Pane.Toll)] : Faces.Exit(s.Kind) ? PaneNames[(int)(s.Kind == Kind.KrAhead ? Pane.Ahead : Pane.Fork)] : s.Kind >= Kind.KrOut ? SmallNames[s.Kind - Kind.KrOut] : PaneNames[(int)s.Kind / 2]) + (s.Set != 0 ? " · 세트" : "");
            }
        }

        static void List(float w)
        {
            var all = SignSave.All;
            ListText(all);
            Note(w, all.Length == 0 ? "아직 놓은 안내판이 없어요." : "고르면 그 자리로 가요.");
            if (all.Length > 0)
            {
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "모두 자동 채우기", Tone.Neutral, default, default, tip: "빈 칸만 채우고 직접 적은 글은 그대로 둬요")) AutoFillAll();
                fy += Ux.BtnH + Gap;
            }
            const float rowH = Ux.Step56;
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                var r = new Rect(Pad - Gap, fy, w + Gap * 2f, rowH);
                fy += rowH;
                if (Draw.Repaint)
                {
                    if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                    Draw.TextFit(new Rect(Pad, r.y + Gap, w, Ux.LineBody), listText[i * 2], Ux.FontBody, Pal.InkTxt);
                    Draw.Text(new Rect(Pad, r.y + Gap + Ux.LineBody, w, Ux.LineCaption), listText[i * 2 + 1], Ux.FontCaption, Pal.InkSub);
                }
                if (!Draw.Button(r)) continue;
                Pick(s);
                var c = ToolsModifierControl.cameraController;
                if (c != null)
                {
                    c.ClearTarget();
                    c.m_targetPosition = s.Spot;
                    c.m_targetAngle = new Vector2(s.Face, 25f);
                    c.m_targetSize = 40f;
                }
                return;
            }
        }
    }

    /// <summary>놓은 안내판과 대어 보는 안내판을 프레임마다 그림. 새 모양은 한 프레임에 하나씩 만들고, 앞면 그림은 뒤에서 도는 스레드가 칠함.</summary>
    internal static class World
    {
        const float NearDistance = 160f, FarDistance = 1600f, PostDistance = 500f;

        static readonly MaterialPropertyBlock block = new(), lit = new();
        static readonly Plane[] planes = new Plane[6];
        static int layer = -1, busyAt;

        public static void Draw(SignTool tool, bool open)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (layer < 0) layer = LayerMask.NameToLayer("Props");
            var props = Singleton<PropManager>.instance;
            block.Clear();
            block.SetColor(props.ID_Color, Color.white);
            block.SetVector(props.ID_ObjectIndex, RenderManager.DefaultColorLocation);
            // z = 빛남(게임 소품이 켜진 등에 주는 값)
            var on = RenderManager.DefaultColorLocation;
            on.z = 1f;
            lit.Clear();
            lit.SetColor(props.ID_Color, Color.white);
            lit.SetVector(props.ID_ObjectIndex, on);
            var eye = cam.transform.position;
            bool built = false;
            foreach (var s in SignSave.All)
                if (s != Editor.Moving || tool == null || !tool.Placed) One(s, eye, ref built, Faces.Small(s.Kind) ? PostDistance : FarDistance, open && s == Editor.Picked); // 고치는 판만 그 자리에서. 모두 그러면 창을 연 채 화면을 옮길 때마다 멈칫함
            for (int i = 0; Editor.Ghost(i, out var ghost); i++)
                if (ghost != null) One(ghost, eye, ref built, whole: true);
            foreach (var s in Posts.All) One(s, eye, ref built, PostDistance);
            if (open && tool != null && tool.Draft != null && tool.Placed) One(tool.Draft, eye, ref built, whole: true);
            Fences.Draw(eye, layer, block);
            Paint.Draw(eye, layer, block);
            if (built) busyAt = Time.frameCount;
            else if (busyAt != 0 && !open && Time.frameCount - busyAt > 600)
            {
                busyAt = 0;
                SignModel.DropFonts();
            }
        }

        /// <summary>whole = 한 프레임에 다 만듦(고치는 동안 깜빡이지 않게). 아니면 앞면을 뒤에서 칠하고 다 되면 보임.</summary>
        static void One(Sign s, Vector3 eye, ref bool built, float seen = FarDistance, bool whole = false)
        {
            var at = s.Spot;
            float d = (at - eye).magnitude;
            if (d > seen)
            {
                // 한 번 본 것을 모두 들고 있으면 문형 하나에 5MB 씩 쌓임
                if (s.Model != null && d > seen * 1.25f) Free(s);
                return;
            }
            if (s.Bad) return;
            if (s.Model != null && s != Editor.Held && !s.Model.Fits(s)) // 끄는 동안 고가 받침 길이가 달라질 때마다 새로 만들지 않게
            {
                Free(s);
            }
            if (s.Model == null || !s.Model.Ready)
            {
                if (built && (whole || s.Model == null)) return;
                try
                {
                    if (whole || s.Model == null) built = true;
                    s.Model ??= SignModel.Build(s);
                    Busy();
                    do s.Model.Step(s, whole);
                    while (whole && !s.Model.Ready);
                }
                catch (Exception e)
                {
                    s.Bad = true;
                    CSModernLog.Exception(e, "안내판 만들기 · 이 안내판은 고칠 때까지 그리지 않음(저장은 그대로)");
                    return;
                }
                if (!s.Model.Ready) return;
            }
            if (d < NearDistance && s.Model.Near == null && !built)
            {
                built = true;
                try
                {
                    s.Model.Detail(s);
                }
                catch (Exception e)
                {
                    s.Bad = true;
                    CSModernLog.Exception(e, "안내판 자세히 만들기 · 이 안내판은 고칠 때까지 그리지 않음(저장은 그대로)");
                    return;
                }
            }
            else if (d > NearDistance * 2f && s.Model.Near != null) s.Model.Coarse();
            if (Faces.Led(s.Kind))
            {
                try
                {
                    var face = Leds.Picture(s.Kind, Leds.Turn(s));
                    if (face != null) s.Model.Screen(face);
                }
                catch (Exception e)
                {
                    s.Bad = true;
                    CSModernLog.Exception(e, "전광판 화면 그리기 · 이 전광판은 고칠 때까지 그리지 않음(저장은 그대로)");
                    return;
                }
            }
            s.Model.Draw(at, Quaternion.Euler(0f, s.Face, 0f), d < NearDistance, layer, block, lit);
        }

        /// <summary>글꼴을 읽음: 한동안 안 쓰면 Draw 가 버림.</summary>
        public static void Busy() => busyAt = Time.frameCount;

        public static void Free(Sign s)
        {
            s.Model?.Free();
            s.Model = null;
            s.Bad = false;
        }

        public static void Reset()
        {
            foreach (var s in SignSave.All) Free(s);
            Leds.Clear();
            SignModel.Release();
            busyAt = 0;
        }
    }
}
