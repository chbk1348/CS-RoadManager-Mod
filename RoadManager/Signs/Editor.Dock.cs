using System;
using System.Collections.Generic;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>표지판을 만들고 고치는 창(캔버스 29~32번): 화면 아래에 넓게, 왼쪽부터 모양 | 표지판 | 놓기.</summary>
    internal static partial class Editor
    {
        const float ShapeW = 256f, PutW = 264f, DockH = 304f;

        static float shapeH, putH, markH;
        /// <summary>고르는 칸을 보일 묶음(왼쪽 · 직진 …). 글자를 누르면 그 글자의 묶음으로 바뀜.</summary>
        static string group = "";
        static readonly List<string> groups = new();

        /// <summary>표지판 창을 쓰는 화면(노선 · 시설물 같은 것과 놓은 안내판 목록은 왼쪽 판).</summary>
        static bool Docked => pane == Pane.List ? Picked != null : pane is not (Pane.Lines or Pane.Flow or Pane.Fixture or Pane.Places or Pane.Marking);

        static bool Placing => !OnSet && (pane != Pane.List || Moving != null);

        static void Dock()
        {
            float h = Mathf.Min(DockH, Mathf.Floor(Draw.Height * 0.45f)), head = Pad + Ux.LineTitle + Ux.Step12;
            panel = new Rect(MenuW + Pad, Draw.Height - Pad - h, Draw.Width - MenuW - Pad * 2f, h);
            var stage = new Rect(panel.x + ShapeW, panel.y + Ux.HairW, panel.width - ShapeW - PutW, h - Ux.HairW * 2f);
            bool list = pane == Pane.List;
            if (list) lastSeen = Picked;
            if (Draw.Repaint)
            {
                string road = pane is Pane.Miles or Pane.Led ? "국도 " : pane is Pane.FastMiles or Pane.FastLed ? "고속도로 " : "";
                Draw.Box(panel, Pal.GroundCard, Pal.Hairline, Ux.RadiusCard);
                Draw.Fill(stage, Pal.GroundRaised);
                Draw.TextFit(new Rect(panel.x + Pad, panel.y + Pad, ShapeW - Pad * 2f, Ux.LineTitle), list ? "안내판 고치기" : road + PaneNames[(int)pane], Ux.FontTitle, Pal.InkTxt, true);
                Draw.Text(new Rect(stage.xMax + Pad, panel.y + Pad, PutW - Pad * 2f, Ux.LineTitle), list && Moving == null ? "자리" : "놓기", Ux.FontTitle, Pal.InkTxt, true);
            }
            if (list && IconButton.Paint(new Rect(panel.xMax - Ux.Step12 - Ux.BtnSmallH, panel.y + Ux.Step12, Ux.BtnSmallH, Ux.BtnSmallH), Icons.Close, "목록으로"))
            {
                EndMove();
                tool.Row = -1;
                Picked = null;
                return;
            }
            // 적던 칸이 다른 표지판의 것이면 닫음
            if (focused >= 0 && typeOf != Current) StopTyping();
            Stage(Current, stage);
            ScrollArea.In(new Rect(panel.x, panel.y + head, ShapeW, h - head), "rmShape", shapeH, true, ShapeZone);
            if (Current == null) return;
            ScrollArea.In(new Rect(stage.xMax, panel.y + head, PutW, h - head), "rmPut", putH, true, PutZone);
        }

        static Rect Capped(string label, float w)
        {
            if (Draw.Repaint) Draw.Text(new Rect(Pad, fy, w, Ux.LineCaption), label, Ux.FontCaption, Pal.InkSub);
            var r = new Rect(Pad, fy + Ux.LineCaption + Ux.Step4, w, FieldH);
            fy = r.yMax + Ux.Step12;
            return r;
        }

        static void Fact(float w, string label, string value)
        {
            if (Draw.Repaint)
            {
                float tw = Mathf.Ceil(Draw.TextWidth(label, Ux.FontBody)) + Gap;
                Draw.Text(new Rect(Pad, fy, w, Ux.LineBody), label, Ux.FontBody, Pal.InkTxt);
                Draw.TextFit(new Rect(Pad + tw, fy, w - tw, Ux.LineBody), value, Ux.FontBody, Pal.InkSub, false, TextAnchor.MiddleRight);
            }
            fy += Ux.LineBody + Ux.Step12;
        }

        // ---------------- 모양

        static void ShapeZone(Rect r)
        {
            fy = 0f;
            Shaping(Current, ShapeW - Pad * 2f);
            if (Draw.Repaint) shapeH = fy + Ux.Step4;
        }

        static void Shaping(Sign s, float w)
        {
            if (s == null) return;
            if (pane == Pane.Ahead) Small(w, "한국형만 있어요. 일본형 예고는 분기점 예고에 있어요.");
            else if (pane != Pane.List)
            {
                Segmented.In(Capped("나라", w), Countries, japan ? 1 : 0, out int c, true);
                if (c >= 0 && c == 1 != japan)
                {
                    if (OnSet) Switched(() => japan = c == 1);
                    else
                    {
                        japan = c == 1;
                        Show(pane);
                    }
                    return;
                }
            }
            else if (Moving == null && Maker(s) != Pane.List)
            {
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "같은 모양으로 놓기", Tone.Neutral, default, default, IcCopy))
                {
                    PutAlike(s);
                    return;
                }
                fy += Ux.BtnH + Ux.Step12;
            }
            if (Faces.Notice(s.Kind))
            {
                NoticeShape(s, w);
                return;
            }
            if (Faces.Led(s.Kind))
            {
                Stepper.In(Capped("화면 바뀌는 시간", w), s.Period + "초", () => s.Period--, () => s.Period++, canMinus: s.Period > 2, canPlus: s.Period < 15);
                return;
            }
            bool gore = Faces.Gore(s.Kind) || Faces.Twin(s.Kind);
            if (gore)
            {
                Segmented.In(Capped("기둥", w), Poles, Faces.Stand(s.Kind), out int k, true);
                if (k >= 0 && k != Faces.Stand(s.Kind))
                {
                    var kind = Faces.Gore(Faces.Korean(s.Kind), k);
                    GUIUtility.keyboardControl = 0;
                    if (pane == Pane.List && Moving == null)
                    {
                        Repole(s, kind);
                        return;
                    }
                    s.Restand(kind);
                    Changed();
                }
            }
            // 새로 놓을 때는 메뉴에서 고름
            if (Faces.Exit(s.Kind) && pane == Pane.List && Faces.Korean(s.Kind))
            {
                bool fork = s.Kind == Kind.KrFork;
                Segmented.In(Capped("모양", w), Shapes, fork ? 1 : 0, out int k, true);
                if (k >= 0 && k == 1 != fork)
                {
                    var made = s.Reshaped();
                    Numbers.Fill(made, false, false);
                    StopTyping(); // 칸이 달라져 치던 글이 엉뚱한 칸에 들어가지 않게
                    GUIUtility.keyboardControl = 0;
                    if (Moving == null)
                    {
                        Replace(s, made);
                        return;
                    }
                    s.Kind = made.Kind;
                    s.Text = made.Text;
                    s.Link = made.Link;
                    s.Off = made.Off;
                    s.Auto = made.Auto;
                    s.Place = made.Place;
                    Changed();
                }
            }
            if (StreetShape(w)) return;
            if (s.Kind == Kind.KrGuide)
            {
                Segmented.In(Capped("바탕", w), Colors, s.Blue ? 1 : 0, out int c, true);
                if (c >= 0 && c == 1 != s.Blue)
                {
                    s.Blue = c == 1;
                    Changed();
                }
            }
            // 스위치가 많아도 내리지 않고 누르게 그 위에
            bool fills = OnSet || Numbers.Any(s.Kind);
            if (fills && Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "자동 채우기", Tone.Neutral, default, default))
            {
                GUIUtility.keyboardControl = 0;
                Refill(s);
                return;
            }
            if (fills) fy += Ux.BtnH + Ux.Step12;
            if (gore && !Faces.Twin(s.Kind))
            {
                bool on = s.Ahead && (s.Off & Piece.Far) == 0;
                if (SwitchRow(w, "나가는 곳까지 거리", on))
                {
                    // 잰 거리는 두고 가리기만: 켜면 바로 보임
                    if (on) s.Off |= Piece.Far;
                    else s.Off &= ~Piece.Far;
                    if (!s.Ahead)
                    {
                        s.Ahead = true;
                        if (pane == Pane.List) Route.Again(s);
                    }
                    Changed();
                }
            }
            if (Faces.Etc(s.Kind) && SwitchRow(w, "ETC 전용 판", s.Etc))
            {
                s.Etc = !s.Etc;
                Changed();
            }
            var parts = Faces.Parts(s.Kind);
            if (gore) parts &= ~Piece.Far;
            for (int i = 0; i < 8; i++)
            {
                var part = (Piece)(1 << i);
                if ((parts & part) == 0 || !SwitchRow(w, Faces.Called(s.Kind, part), (s.Off & part) == 0)) continue;
                s.Off ^= part;
                StopTyping(); // 적던 칸이 꺼질 수 있음
                GUIUtility.keyboardControl = 0;
                Changed();
            }
            if (!fills) return;
            if (!Faces.Korean(s.Kind)) Small(w, InJapanese);
            for (int i = 0; i < 4 && !OnSet && (pane == Pane.List || tool.Placed); i++)
                if (Numbers.Gap(s, i) is { } gap) Small(w, gap);
        }

        static void Refill(Sign s)
        {
            if (pane == Pane.List && Moving == null)
            {
                AutoFill(s);
                return;
            }
            Numbers.Again(s);
            if (OnSet)
            {
                if (sites.Length > 0) Arrange();
                else Toast.Show("지도에서 자리를 누르면 채워져요", ToastKind.Info);
                return;
            }
            if (tool.Placed) Numbers.Fill(s, true, false);
            else Toast.Show("길을 가리키면 노선과 이름이 채워져요", ToastKind.Info);
            Changed();
        }

        // ---------------- 표지판

        static void Stage(Sign s, Rect r)
        {
            if (s == null) return;
            var at = new Rect(r.x + Pad, r.y + Pad, r.width - Pad * 2f, r.height - Pad * 2f);
            if (Faces.Notice(s.Kind))
            {
                NoticeStage(s, r);
                return;
            }
            var strip = new Rect(at.x, at.yMax - FieldH, at.width, FieldH);
            at.yMax = strip.y - Ux.Step12;
            if (Faces.Led(s.Kind))
            {
                LedStage(s, at, strip);
                return;
            }
            Plates(s, at);
            Options(s, strip);
        }

        /// <summary>묶음 이름에서 '둘째'를 뺌(둘째 지명은 그 방향의 것).</summary>
        static string Main(FieldDef d) => d.Group.EndsWith(" 둘째") ? d.Group.Substring(0, d.Group.Length - 3) : d.Group;

        static float Wide(Sign s, FieldDef[] d, int i, bool kor)
        {
            if (s.Hides(i)) return 0f;
            switch (d[i].Type)
            {
                case Field.Route: return 168f + (Suiting(kor, 2).Length > 0 ? Gap + 144f : 0f);
                case Field.Side: return 88f;
                case Field.Turn: return 128f;
                case Field.Shop: return 216f;
                case Field.Place: return 112f;
                case Field.Number: return Links.Slot(d, i) == 3 && Suiting(kor, 3).Length > 0 ? 200f : 0f;
                default: return 0f;
            }
        }

        /// <summary>글이 아니라 고르는 것들(노선 종류 · 방위 · 화살표 …)을 표지판 밑 한 줄에. 다 못 넣으면 누른 글자의 묶음만.</summary>
        static void Options(Sign s, Rect r)
        {
            var d = Faces.Defs(s.Kind);
            bool kor = Faces.Korean(s.Kind);
            const string blank = "빈 칸 보기";
            float bw = Mathf.Ceil(Draw.TextWidth(blank, Ux.FontBody)) + Gap + Ux.SwitchW, room = r.width - bw - Ux.Step24, all = 0f;
            if (Draw.Repaint) Draw.Text(new Rect(r.xMax - bw, r.y, bw, r.height), blank, Ux.FontBody, Pal.InkTxt);
            if (Switch.In(Switch.At(new Rect(r.xMax - bw, r.y, bw, r.height)), blanks))
            {
                blanks = !blanks;
                previewAt = 0f;
            }
            groups.Clear();
            for (int i = 0; i < d.Length; i++)
            {
                float wide = Wide(s, d, i, kor);
                if (wide <= 0f) continue;
                string g = Main(d[i]);
                if (!groups.Contains(g))
                {
                    groups.Add(g);
                    all += Label(g) + Ux.Step16;
                }
                all += wide + Gap;
            }
            if (groups.Count == 0) return;
            if (focused >= 0 && focused < d.Length)
            {
                // 지명 묶음에 고를 것이 없으면 같은 쪽의 노선 묶음(갈라지는 지명 → 갈라지는 쪽)
                string g = Main(d[focused]), near = groups.Contains(g) ? g : groups.Find(o => o[0] == g[0] && o[1] == g[1]);
                if (near != null) group = near;
            }
            bool whole = all <= room;
            if (!whole && !groups.Contains(group)) group = groups[0];
            float x = r.x;
            foreach (string g in groups)
            {
                if (!whole && g != group) continue;
                float lw = Label(g);
                if (!whole)
                {
                    // 글 칸이 없는 묶음은 글자를 눌러 고를 수 없으므로 묶음 이름을 눌러 차례로 넘김
                    lw += Ux.Step24;
                    if (Button.Paint(new Rect(x, r.y, lw - Gap, r.height), g, Tone.Neutral, default, default, tip: "다음 묶음")) group = groups[(groups.IndexOf(g) + 1) % groups.Count];
                }
                else if (Draw.Repaint) Draw.Text(new Rect(x, r.y, lw, r.height), g, Ux.FontBody, Pal.InkTxt, true);
                x += lw;
                for (int i = 0; i < d.Length; i++)
                {
                    float wide = Main(d[i]) == g ? Wide(s, d, i, kor) : 0f;
                    if (wide <= 0f) continue;
                    float free = r.xMax - bw - Gap - x, rest = 0f;
                    if (free < Mathf.Min(wide, 88f)) break; // 좁은 화면
                    // 뒤에 올 것의 자리를 남기려 노선 고르는 칸을 먼저 줄임
                    for (int k = i + 1; k < d.Length; k++)
                        if (Main(d[k]) == g && Wide(s, d, k, kor) is > 0f and var need) rest += Mathf.Min(need, 88f) + Gap;
                    if (d[i].Type == Field.Route && free - rest < wide) wide = free - rest < 168f + Gap + 64f ? 168f : free - rest;
                    Option(s, d, i, new Rect(x, r.y, Mathf.Min(wide, free), r.height), kor);
                    x += wide + Gap;
                }
                x += Ux.Step16;
            }
        }

        static float Label(string g) => Mathf.Ceil(Draw.TextWidth(g, Ux.FontBody, true)) + Gap;

        static void Option(Sign s, FieldDef[] d, int at, Rect r, bool kor)
        {
            void Set(string t)
            {
                Links.Untie(s, at);
                Numbers.Untie(s, at);
                s.Text[at] = t;
                Changed();
            }
            switch (d[at].Type)
            {
                case Field.Number:
                    RoadPick(r, s, at, kor, 3);
                    return;
                case Field.Route:
                {
                    string[] keys = kor ? KrRouteKeys : JpRouteKeys;
                    int cur = Mathf.Max(0, Array.IndexOf(keys, s.Text[at]));
                    Segmented.In(new Rect(r.x, r.y, Mathf.Min(168f, r.width), r.height), kor ? KrRoutes : JpRoutes, cur, out int k, true);
                    if (k >= 0 && k != cur) Set(keys[k]);
                    if (r.width > 168f + Gap) RoadPick(Rect.MinMaxRect(r.x + 168f + Gap, r.y, r.xMax, r.yMax), s, at, kor, 2);
                    return;
                }
                case Field.Side:
                {
                    int cur = Mathf.Max(0, Array.IndexOf(SideKeys, s.Text[at]));
                    Select.In(r, cur == 0 ? "방위" : Sides[cur], null, Sides, null, cur, k => Set(SideKeys[k]), tip: "가는 쪽");
                    return;
                }
                case Field.Turn:
                {
                    int cur = Mathf.Max(0, Array.IndexOf(TurnKeys, s.Text[at]));
                    Segmented.In(r, Turns, cur, out int k, true);
                    if (k >= 0 && k != cur) Set(TurnKeys[k]);
                    return;
                }
                case Field.Shop:
                {
                    string[] shops = kor ? KrShops : JpShops, keys = kor ? KrShopKeys : JpShopKeys;
                    int cur = Mathf.Max(0, Array.IndexOf(keys, s.Text[at]));
                    Select.In(r, shops[cur], null, shops, null, cur, k =>
                    {
                        s.Text[at] = keys[k];
                        Changed();
                    }, tip: "시설 그림");
                    return;
                }
                case Field.Place:
                {
                    int row = at / (d.Length / s.To.Length);
                    var t = s.To[row];
                    bool on = tool.Row == row;
                    if (Button.Paint(r, on ? "찍는 중" : !t.Set ? "목적지" : t.Distance > 0 ? Sign.Far(t.Distance) : "못 잼", on ? Tone.Primary : Tone.Neutral, default, default, tip: "지도에서 목적지 찍기")) tool.Row = on ? -1 : row;
                    return;
                }
            }
        }

        // ---------------- 놓기

        static void PutZone(Rect r)
        {
            fy = 0f;
            Putting(Current, PutW - Pad * 2f);
            if (Draw.Repaint) putH = fy + Ux.Step4;
        }

        static void Putting(Sign s, float w)
        {
            if (s == null) return;
            if (OnSet)
            {
                SetSites(w);
                return;
            }
            if (Placing)
            {
                Segmented.In(Capped("놓는 곳", w), Grounds, loose ? 1 : 0, out int g, true);
                if (g >= 0 && g == 1 != loose)
                {
                    loose = g == 1;
                    tool.Placed = false;
                }
            }
            if (Faces.Led(s.Kind)) LedTopics(s, w);
            if (Faces.Notice(s.Kind) && s.Sub != 0) NoticeFar(s, w);
            string cut = s.Goal.Set ? "바로 앞이거나 길이 끊김" : "못 찾음";
            if (Faces.Exit(s.Kind) || s.Ahead) Fact(w, "나가는 곳까지", s.Distance > 0 ? s.DistanceText : cut);
            if (Faces.Stop(s.Kind)) Fact(w, Faces.Rest(s.Kind) ? "휴게소까지" : "요금소까지", s.Distance > 0 ? s.DistanceText : cut);
            if (s.Kind == Kind.KrGuide) Fact(w, "교차로까지", s.Distance > 0 ? s.DistanceText : "못 찾음");
            if (s.Kind == Kind.JpMiles) Small(w, "번호를 E6처럼 적으면 노선 이름도 적을 수 있어요.");
            if (pane != Pane.List)
            {
                Small(w, How(s));
                if (s == alike && !Faces.Notice(s.Kind)) Small(w, Faces.Led(s.Kind) ? "보여 줄 것만 가져왔어요. 문구는 새로 적어 주세요." : Numbers.Any(s.Kind) ? "모양만 가져왔어요. 지명과 번호는 이 길을 보고 채워요." : "모양만 가져왔어요.");
                return;
            }
            if (Moving == null) Adjust(s, w);
            Kept(s, w);
            if (Moving == null && Picked == s) Settle(s, w);
        }

        /// <summary>이정표의 목적지마다 지명과 거리를 지도에.</summary>
        static void FarLabels()
        {
            var s = tool.Draft ?? Picked;
            if (!Draw.Repaint || s == null) return;
            if (Faces.Notice(s.Kind))
            {
                foreach (var t in Route.Ends(s)) MapLabel.Put(Camera.main, t.At, s.Sub == 2 ? "구간 끝" : s.Title, t.Distance > 0 ? s.DistanceText : Measuring(s) ? "재는 중" : "길이 이어지지 않아요");
                return;
            }
            if (!Faces.Miles(s.Kind)) return;
            int size = s.Text.Length / s.To.Length;
            for (int i = 0; i < s.To.Length; i++)
            {
                if (!s.To[i].Set) continue;
                string name = s.Text[i * size + Faces.NameAt(s.Kind)];
                MapLabel.Put(Camera.main, s.To[i].At, name.Length > 0 ? name : "목적지 " + (i + 1), s.To[i].Distance > 0 ? Sign.Far(s.To[i].Distance) : "길이 이어지지 않아요");
            }
        }

        static string How(Sign s)
        {
            if (tool.Row >= 0 && Faces.Notice(s.Kind)) return PickHow(s);
            if (tool.Row >= 0) return "지도에서 목적지 길을 누르세요. 분기점 · 나들목을 누르면 이름도 들어가요.";
            if (loose) return "지도에서 놓을 자리를 누르세요. 누른 자리에 그대로 서요.";
            if (Faces.Led(s.Kind)) return Faces.Gantry(s.Kind) ? "고속도로를 누르면 문형에 달려요." : "길가를 누르면 기둥에 달려요.";
            if (Faces.Twin(s.Kind)) return "고속도로가 갈라지는 곳을 누르면 갈라지는 끝에 서요.";
            if (Faces.Exit(s.Kind) || Faces.Pole(s.Kind) || Faces.Rest(s.Kind)) return "고속도로 가장자리를 누르세요.";
            return Faces.Gantry(s.Kind) ? "길을 누르면 문형이 양쪽 가장자리에 서요." : "길가를 누르면 길 가장자리에 붙어요.";
        }
    }
}
