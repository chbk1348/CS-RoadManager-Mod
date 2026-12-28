using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.UI;
using CSModernUX;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>
    /// 안내판 놓기 화면(캔버스 '[CSModernUX 4.0] Road Manager 표지판 배치'): 왼쪽 메뉴 + 설정 판. 열린 동안 게임 UI 를 숨김.
    /// 입력칸을 고르면 미리보기와 길 위의 판에서 그 글자를 짚어 줌. 메인 스레드 전용.
    /// </summary>
    internal static class Editor
    {
        enum Pane { Guide, Highway, List }

        const float MenuW = 232f, Pad = Ux.Step16, Gap = Ux.Step8, FieldH = Ux.BtnSmallH;
        const string Focus = "rmSign";
        const string IcSign = "M12 21V4M5 6h11l3 3-3 3H5zM8 21h8", IcGantry = "M4 21V4h16v17M4 7h16M7 7v6h4V7M13 7v6h4V7", IcList = "M9 6h11M9 12h11M9 18h11M4.5 6h.01M4.5 12h.01M4.5 18h.01", IcDel = "M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13", IcMove = "M12 3v18M3 12h18M9 6l3-3 3 3M9 18l3 3 3-3M6 9l-3 3 3 3M18 9l3 3-3 3";

        static readonly string[] Countries = { "한국", "일본" }, Colors = { "교외 녹색", "시내 파랑" }, KrRoutes = { "없음", "국도", "고속" }, JpRoutes = { "없음", "국도", "지방도" }, Sides = { "없음", "동 E", "서 W", "남 S", "북 N" };
        static readonly string[] KrRouteKeys = { "", "n", "e" }, JpRouteKeys = { "", "n", "p" }, SideKeys = { "", "동E", "서W", "남S", "북N" };

        static SignTool tool;
        static Pane pane;
        static bool japan, uiHidden;
        static Rect menu, panel;
        static readonly Sign[] drafts = new Sign[4];

        /// <summary>목록이나 지도에서 고른 것 · 옮기는 중인 것(놓을 때까지 제자리에 둠).</summary>
        public static Sign Picked, Moving;

        // 미리보기 그림과 지금 짚은 칸
        static Texture2D preview;
        static Painter previewPaint;
        static string previewKey;
        static float changedAt = -1f;
        static int focused = -1;

        public static bool Open => tool != null && ToolsModifierControl.toolController != null && ToolsModifierControl.toolController.CurrentTool == tool;

        static Sign Current => Moving != null ? tool.Draft : pane == Pane.List ? Picked : drafts[(pane == Pane.Highway ? 2 : 0) + (japan ? 1 : 0)];

        public static void Toggle()
        {
            if (Open)
            {
                Close();
                return;
            }
            var tc = ToolsModifierControl.toolController;
            if (tc == null) return;
            for (int i = 0; i < drafts.Length; i++) drafts[i] ??= Sign.New((Kind)i);
            if (tool == null) tool = tc.gameObject.GetComponent<SignTool>() ?? tc.gameObject.AddComponent<SignTool>();
            tc.CurrentTool = tool;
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
            Picked = Moving = null;
            if (preview != null) UnityEngine.Object.Destroy(preview);
            preview = null;
            previewPaint = null;
            previewKey = null;
            tool = null;
        }

        static void Drop(ref Sign s)
        {
            if (s != null) World.Free(s);
            s = null;
        }

        static void Show(Pane p)
        {
            pane = p;
            GUIUtility.keyboardControl = 0;
            Moving = null;
            if (p != Pane.List) Picked = null;
            tool.Placed = false;
            tool.Draft = p == Pane.List ? null : Current;
            changedAt = 0f;
        }

        /// <summary>오른쪽 클릭 · Esc: 옮기기 그만두기 → 고른 것 풀기 → 도구 닫기.</summary>
        public static void Back()
        {
            if (GUIUtility.keyboardControl != 0) GUIUtility.keyboardControl = 0;
            else if (Moving != null)
            {
                Moving = null;
                tool.Draft = null;
            }
            else if (Picked != null) Picked = null;
            else Close();
        }

        public static void Pick(Sign s)
        {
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
                Moving = null;
                tool.Draft = null;
                Picked = made;
            }
            else all.Add(made);
            SignSave.All = all.ToArray();
        }

        static void Remove(Sign s)
        {
            var all = new List<Sign>(SignSave.All);
            int at = all.IndexOf(s);
            all.Remove(s);
            SignSave.All = all.ToArray();
            World.Free(s);
            Picked = Moving = null;
            tool.Draft = null;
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
            GameUi(open);
            InputBlocker.Begin("RoadManager");
            if (open && !UIView.HasModalInput())
            {
                InputBlocker.Add(menu);
                if (panel.width > 0f) InputBlocker.Add(panel);
                if (Input.GetKeyDown(KeyCode.Escape)) Back();
            }
            InputBlocker.End();
            // 글을 다 쓸 때까지 잠깐 기다렸다 길 위의 판을 다시 그림
            if (open && changedAt >= 0f && Time.realtimeSinceStartup - changedAt > 0.3f)
            {
                changedAt = -1f;
                var s = Current;
                if (s != null) World.Free(s);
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
                return;
            }
            Draw.Begin();
            // 이름은 'rmSign칸번호'
            string name = GUI.GetNameOfFocusedControl();
            focused = !string.IsNullOrEmpty(name) && name.StartsWith(Focus) && int.TryParse(name.Substring(Focus.Length), out int n) ? n : -1;
            Spots();
            Menu();
            Panel();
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
            Head(ref y, "안내판 놓기");
            Item(ref y, Pane.Guide, IcSign, "국도 안내판", null);
            Item(ref y, Pane.Highway, IcGantry, "고속도로 안내판", null);
            Head(ref y, "관리");
            Item(ref y, Pane.List, IcList, "놓은 안내판", SignSave.All.Length.ToString());
        }

        static void Head(ref float y, string text)
        {
            y += Ux.GroupGap;
            if (Draw.Repaint) Draw.Text(new Rect(Ux.Step24, y, MenuW - Ux.Step24 * 2f, Ux.LineCaption), text, Ux.FontCaption, Pal.InkSub);
            y += Ux.LineCaption + Ux.Step4;
        }

        static void Item(ref float y, Pane p, string icon, string text, string value)
        {
            var r = new Rect(Ux.Step12, y, MenuW - Ux.Step24, Ux.BtnSmallH);
            y += r.height;
            bool on = pane == p;
            if (Draw.Repaint)
            {
                if (on) Draw.Round(r, Look.PastelFill, Ux.RadiusCtrl);
                else if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                Color ink = on ? Look.PastelInk : Pal.InkTxt;
                Draw.Icon(icon, new Rect(r.x + Ux.NavPadX, Mathf.Round(r.center.y - Ux.IconM * 0.5f), Ux.IconM, Ux.IconM), ink, 24f, 1.5f);
                Draw.TextFit(new Rect(r.x + Ux.NavPadX + Ux.IconM + Ux.IconTextGap, r.y, r.width - Ux.Step64, r.height), text, Ux.FontBody, ink, on);
                if (value != null) Draw.Num(new Rect(r.xMax - Ux.NavPadX - Ux.Step40, r.y, Ux.Step40, r.height), value, Ux.FontCaption, on ? Look.PastelInk : Pal.InkSub);
            }
            if (Draw.Button(r) && !on) Show(p);
        }

        // ---------------- 설정 판

        static float bodyH = 600f, fy;
        static bool listing;

        static void Panel()
        {
            float w = pane == Pane.List && Picked == null ? 296f : 460f, headH = Pad + Ux.LineTitle + Ux.Step4;
            string title = pane == Pane.Guide ? "국도 안내판" : pane == Pane.Highway ? "고속도로 안내판" : Picked != null ? "안내판 고치기" : "놓은 안내판";
            float h = Mathf.Min(bodyH, Draw.Height - Pad * 2f - headH);
            panel = new Rect(MenuW + Pad, Pad, w, headH + h);
            if (Draw.Repaint)
            {
                Draw.Box(panel, Pal.GroundCard, Pal.Hairline, Ux.RadiusCard);
                Draw.TextFit(new Rect(panel.x + Pad, panel.y + Pad, w - Pad * 2f - Ux.BtnSmallH, Ux.LineTitle), title, Ux.FontTitle, Pal.InkTxt, true);
            }
            if (pane == Pane.List && Picked != null && IconButton.Paint(new Rect(panel.xMax - Ux.Step12 - Ux.BtnSmallH, panel.y + Ux.Step12, Ux.BtnSmallH, Ux.BtnSmallH), Icons.Close, "목록으로"))
            {
                Moving = null;
                tool.Draft = null;
                Picked = null;
                return;
            }
            listing = pane == Pane.List && Picked == null;
            ScrollArea.In(new Rect(panel.x, panel.y + headH, w, h), listing ? "rmList" : "rmForm" + (int)pane, bodyH, true, Body);
        }

        static void Body(Rect r)
        {
            fy = 0f;
            float w = panel.width - Pad * 2f;
            if (listing) List(w);
            else Form(w);
            if (Draw.Repaint) bodyH = fy + Pad;
        }

        static void Note(float w, string text)
        {
            if (Draw.Repaint) Draw.TextFit(new Rect(Pad, fy, w, Ux.LineBody), text, Ux.FontBody, Pal.InkSub);
            fy += Ux.LineBody + Ux.Step16;
        }

        static void Form(float w)
        {
            var s = Current;
            if (s == null) return;
            bool gantry = Faces.Gantry(s.Kind), kor = Faces.Korean(s.Kind);
            Note(w, pane == Pane.List ? "고치면 길 위의 판이 바로 바뀌어요." : gantry ? "길을 누르면 문형이 양쪽 가장자리에 서요." : "길가를 누르면 길 가장자리에 붙어요. 빈 칸은 그리지 않아요.");
            if (pane != Pane.List)
            {
                Segmented.In(new Rect(Pad, fy, w, FieldH), Countries, japan ? 1 : 0, out int c, true);
                if (c >= 0 && c == 1 != japan)
                {
                    japan = c == 1;
                    Show(pane);
                }
                fy += FieldH + Ux.Step16;
            }
            Preview(s, w);
            var defs = Faces.Defs(s.Kind);
            for (int i = 0; i < defs.Length;)
            {
                int end = i;
                while (end < defs.Length && defs[end].Group == defs[i].Group && end - i < 4) end++;
                bool more = defs[i].Group.EndsWith("둘째") || i > 0 && defs[i - 1].Group == defs[i].Group;
                Row(s, defs, i, end, more ? "" : defs[i].Group, w, kor);
                i = end;
            }
            if (s.Kind == Kind.KrGuide)
            {
                Line(w);
                var r = Labelled("바탕", w);
                Segmented.In(r, Colors, s.Blue ? 1 : 0, out int c, true);
                if (c >= 0 && c == 1 != s.Blue)
                {
                    s.Blue = c == 1;
                    Changed();
                }
                if (Draw.Repaint)
                {
                    Draw.Text(new Rect(Pad, fy, w, FieldH), "교차로까지", Ux.FontBody, Pal.InkTxt);
                    Draw.Text(new Rect(Pad, fy, w, FieldH), s.Distance > 0 ? s.DistanceText + " · 도로를 따라 잼" : "교차로를 못 찾았어요", Ux.FontBody, Pal.InkSub, false, TextAnchor.MiddleRight);
                }
                fy += FieldH + Gap;
            }
            if (pane != Pane.List) return;
            Line(w);
            float half = (w - Gap) * 0.5f;
            if (Button.Paint(new Rect(Pad, fy, half, Ux.BtnH), Moving != null ? "옮기기 그만두기" : "옮기기", Tone.Neutral, default, default, IcMove))
            {
                if (Moving != null) { Moving = null; tool.Draft = null; }
                else
                {
                    Moving = s;
                    tool.Placed = false;
                    tool.Draft = s.Copy();
                }
            }
            if (Button.Paint(new Rect(Pad + half + Gap, fy, half, Ux.BtnH), "지우기", Tone.Danger, default, default, IcDel)) Remove(s);
            fy += Ux.BtnH;
        }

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

        static void Row(Sign s, FieldDef[] defs, int from, int to, string label, float w, bool kor)
        {
            const float LabelW = 88f;
            if (Draw.Repaint && label.Length > 0) Draw.TextFit(new Rect(Pad, fy, LabelW - Ux.Step4, FieldH), label, Ux.FontBody, Pal.InkTxt);
            float Share(Field f) => f == Field.Number ? 0.5f : f is Field.Route or Field.Side ? 0.85f : 1.1f;
            float all = 0f, x = Pad + LabelW, room = w - LabelW - Gap * (to - from - 1);
            for (int i = from; i < to; i++) all += Share(defs[i].Type);
            for (int i = from; i < to; i++)
            {
                // 칸이 적은 줄은 늘어나지 않게 셋을 기준으로
                var r = new Rect(x, fy, Mathf.Round(room * Share(defs[i].Type) / Mathf.Max(all, 2.2f)), FieldH);
                x = r.xMax + Gap;
                int at = i;
                if (defs[i].Type is Field.Route or Field.Side)
                {
                    bool side = defs[i].Type == Field.Side;
                    string[] names = side ? Sides : kor ? KrRoutes : JpRoutes, keys = side ? SideKeys : kor ? KrRouteKeys : JpRouteKeys;
                    int cur = Mathf.Max(0, Array.IndexOf(keys, s.Text[i]));
                    Select.In(r, names[cur], null, names, null, cur, k =>
                    {
                        s.Text[at] = keys[k];
                        Changed();
                    }, tip: side ? "가는 쪽" : "노선 종류");
                    continue;
                }
                string was = s.Text[i], now = Textfield.In(r, was, defs[i].Type == Field.Number ? 4 : defs[i].Type == Field.Roman ? 32 : 20, defs[i].Name, name: Focus + i, font: Ux.FontBody);
                if (now == was) continue;
                s.Text[i] = Clean(now);
                Changed();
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

        static void Changed() => changedAt = Time.realtimeSinceStartup;

        // ---------------- 미리보기 · 고치는 곳

        static void Preview(Sign s, float w)
        {
            if (Faces.Gantry(s.Kind)) return; // 문형은 길 위의 판에서 바로 보임
            var p = s.Kind == Kind.KrGuide ? Faces.KrGuide(s.Text, s.Blue, s.DistanceText) : Faces.JpGuide(s.Text);
            float wide = s.Kind == Kind.KrGuide ? w : Mathf.Min(w, 220f * p.W / p.H);
            var r = new Rect(Pad + Mathf.Round((w - wide) * 0.5f), fy, wide, Mathf.Round(p.Tall(wide)));
            fy += r.height + Ux.Step16;
            if (!Draw.Repaint) return;
            string key = (int)s.Kind + (s.Blue ? "b" : "g") + s.DistanceText + "\n" + string.Join("\n", s.Text) + "\n" + Mathf.RoundToInt(wide * Draw.S);
            if (key != previewKey)
            {
                previewKey = key;
                previewPaint = SignModel.Paint(p, Faces.Korean(s.Kind), Mathf.RoundToInt(wide * Draw.S));
                if (preview != null && (preview.width != previewPaint.W || preview.height != previewPaint.H))
                {
                    UnityEngine.Object.Destroy(preview);
                    preview = null;
                }
                if (preview == null) preview = SignModel.Picture(previewPaint, true);
                else SignModel.Fill(preview, previewPaint, true);
            }
            Draw.Image(r, preview, 1f, ScaleMode.StretchToFill);
            if (focused >= 0 && previewPaint.Spots.TryGetValue(focused, out var q))
            {
                float k = r.width / p.W;
                Here(Rect.MinMaxRect(r.x + q[0] * k, r.y + q[1] * k, r.x + q[2] * k, r.y + q[3] * k), r.y);
            }
        }

        /// <summary>고치는 곳: 노란 테두리와 이름표.</summary>
        static void Here(Rect r, float top)
        {
            const float pad = Ux.Step4;
            r = Rect.MinMaxRect(r.x - pad, r.y - pad, r.xMax + pad, r.yMax + pad);
            Draw.RoundOutline(r, Pal.Yellow, Ux.RadiusTag, 2f);
            const string text = "여기를 고쳐요";
            float w = Mathf.Ceil(Draw.TextWidth(text, Ux.FontCaption, true)) + Ux.Step16;
            var tag = new Rect(Mathf.Round(r.center.x - w * 0.5f), Mathf.Round(Mathf.Min(r.y - Ux.Step4, top + Ux.Step8) - Ux.Step24), w, Ux.Step24);
            Draw.Round(tag, Pal.Yellow, Ux.RadiusTag);
            Draw.Text(tag, text, Ux.FontCaption, Look.Ink, true, TextAnchor.MiddleCenter);
        }

        /// <summary>길 위의 판에서 고치는 곳을 짚음(판이 화면에 보일 때).</summary>
        static void Spots()
        {
            if (!Draw.Repaint || focused < 0) return;
            var s = Current;
            var cam = Camera.main;
            if (s?.Model == null || cam == null || pane != Pane.List && !tool.Placed) return;
            var turn = Quaternion.Euler(0f, s.Yaw, 0f);
            foreach (var p in s.Model.Panels)
            {
                if (!p.Spots.TryGetValue(focused, out var q)) continue;
                float k = p.Width / p.Plate.W, tall = p.Plate.Tall(p.Width);
                Vector2 lo = Vector2.one * float.MaxValue, hi = Vector2.one * float.MinValue;
                float top = float.MaxValue;
                bool seen = true;
                Vector3 On(float x, float y) => cam.WorldToScreenPoint(s.At + turn * new Vector3(p.X - p.Width * 0.5f + x * k, p.Y + tall - y * k, p.Z));
                for (int i = 0; i < 4; i++)
                {
                    var v = On(q[i % 2 == 0 ? 0 : 2], q[i < 2 ? 1 : 3]);
                    if (v.z <= 0f) seen = false;
                    var g = new Vector2(v.x, Screen.height - v.y) / Draw.S;
                    lo = Vector2.Min(lo, g);
                    hi = Vector2.Max(hi, g);
                    top = Mathf.Min(top, (Screen.height - On(i % 2 == 0 ? 0f : p.Plate.W, 0f).y) / Draw.S);
                }
                if (seen && Vector3.Dot(cam.transform.forward, turn * Vector3.forward) > 0f) Here(Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y), top);
            }
        }

        // ---------------- 목록

        static void List(float w)
        {
            var all = SignSave.All;
            Note(w, all.Length == 0 ? "아직 놓은 안내판이 없어요." : "고르면 그 자리로 가요.");
            const float rowH = Ux.Step56;
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                var r = new Rect(Pad - Gap, fy, w + Gap * 2f, rowH);
                fy += rowH;
                if (Draw.Repaint)
                {
                    if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                    Draw.TextFit(new Rect(Pad, r.y + Gap, w, Ux.LineBody), s.Title, Ux.FontBody, Pal.InkTxt);
                    Draw.Text(new Rect(Pad, r.y + Gap + Ux.LineBody, w, Ux.LineCaption), (Faces.Korean(s.Kind) ? "한국 " : "일본 ") + (Faces.Gantry(s.Kind) ? "고속도로" : "국도"), Ux.FontCaption, Pal.InkSub);
                }
                if (!Draw.Button(r)) continue;
                Pick(s);
                var c = ToolsModifierControl.cameraController;
                if (c != null)
                {
                    c.ClearTarget();
                    c.m_targetPosition = s.At;
                    c.m_targetAngle = new Vector2(s.Yaw, 25f);
                    c.m_targetSize = 40f;
                }
                return;
            }
        }
    }

    /// <summary>놓은 안내판과 대어 보는 안내판을 프레임마다 그림. 새 모양은 한 프레임에 하나씩 만듦.</summary>
    internal static class World
    {
        const float NearDistance = 160f, FarDistance = 1600f;

        static readonly MaterialPropertyBlock block = new();
        static readonly Plane[] planes = new Plane[6];
        static int layer = -1, busyAt;
        static bool failed;

        public static void Draw(SignTool tool, bool open)
        {
            var cam = Camera.main;
            if (cam == null || failed) return;
            if (layer < 0) layer = LayerMask.NameToLayer("Props");
            var props = Singleton<PropManager>.instance;
            block.Clear();
            block.SetColor(props.ID_Color, Color.white);
            block.SetVector(props.ID_ObjectIndex, RenderManager.DefaultColorLocation);
            var eye = cam.transform.position;
            bool built = false;
            foreach (var s in SignSave.All)
                if (s != Editor.Moving || tool == null || !tool.Placed) One(s, eye, ref built);
            if (open && tool != null && tool.Draft != null && tool.Placed) One(tool.Draft, eye, ref built);
            if (built) busyAt = Time.frameCount;
            else if (busyAt != 0 && !open && Time.frameCount - busyAt > 600)
            {
                busyAt = 0;
                SignModel.DropFonts();
            }
        }

        static void One(Sign s, Vector3 eye, ref bool built)
        {
            float d = (s.At - eye).magnitude;
            if (d > FarDistance) return;
            if (s.Model != null && !s.Model.Fits(s))
            {
                Free(s);
            }
            if (s.Model == null)
            {
                if (built) return;
                built = true;
                try
                {
                    s.Model = SignModel.Build(s);
                }
                catch (Exception e)
                {
                    failed = true;
                    CSModernLog.Exception(e, "안내판 만들기 · 이 도시에서는 안내판을 그리지 않음(저장은 그대로)");
                    return;
                }
            }
            s.Model.Draw(s.At, Quaternion.Euler(0f, s.Yaw, 0f), d < NearDistance, layer, block);
        }

        public static void Free(Sign s)
        {
            s.Model?.Free();
            s.Model = null;
        }

        public static void Reset()
        {
            foreach (var s in SignSave.All) Free(s);
            SignModel.Release();
            busyAt = 0;
            failed = false;
        }
    }
}
