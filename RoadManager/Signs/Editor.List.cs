using System;
using System.Collections.Generic;
using System.Text;
using ColossalFramework;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>놓은 안내판 목록(캔버스 1.1의 1 · 2번): 글 · 종류 · 확인 필요로 거르고, 보이는 것만 한꺼번에 채움. 모양만 가져와 새로 놓기(3 · 4번).</summary>
    internal static partial class Editor
    {
        /// <summary>목록 한 줄. 그릴 때마다 글을 합치지 않게 목록이 바뀔 때 만듦.</summary>
        sealed class Row
        {
            public Sign Of;
            public string Name, About, Why, Hay;
            public int Group, Ail;
            public float Y, H;
        }

        const float ListW = 296f, ShotW = 44f, ShotH = 36f;
        const string IcCopy = "M9 9h11v11H9zM5 15H4V4h11v1";
        /// <summary>한 프레임에 길을 다시 찾아볼 줄 수.</summary>
        const int Survey = 8;

        static readonly string[] ListKinds = { "모든 종류", "국도(지방도)", "고속도로", "주의 · 지시 표지", "전광판" };

        /// <summary>rows 를 만든 목록(null = 다시 만듦).</summary>
        static Sign[] listFrom;
        static Row[] rows = new Row[0];
        static readonly List<Row> hits = new();
        /// <summary>찾는 글 · 종류 · 확인 필요만. 판을 고치고 목록으로 돌아와도 남음.</summary>
        static string listFind = "";
        static int listKind, surveyAt;
        static bool listNeed;
        static float listTall;
        static string listCount, listNeeds, listFill, listNone;
        static readonly Dictionary<Sign, Face> shots = new();
        static int shotAt;
        /// <summary>마지막에 고친 판(돌아왔을 때 짚어 줌) · 모양만 가져와 대어 보는 판.</summary>
        static Sign lastSeen, alike;

        static void ForgetList()
        {
            listFrom = null;
            rows = new Row[0];
            hits.Clear();
            listFind = "";
            listKind = 0;
            listNeed = false;
            lastSeen = alike = null;
            foreach (var f in shots.Values) Wipe(f);
            shots.Clear();
            ScrollArea.Reset("rmList");
        }

        /// <summary>판을 제자리에서 고침: 목록의 글을 다시 만듦.</summary>
        internal static void Relist() => listFrom = null;

        /// <summary>거리나 나가는 쪽을 다시 쟀음: 작은 그림을 다시 봄(같으면 그대로 씀).</summary>
        internal static void Reshoot(Sign s)
        {
            if (shots.TryGetValue(s, out var f)) f.Stale = true;
        }

        // ---------------- 가르기(게임 밖에서도 검사)

        /// <summary>ListKinds 의 번호. 이정표는 국도와 고속도로가 같은 종류라 서 있는 길로 가름.</summary>
        internal static int Group(Sign s) =>
            Faces.Notice(s.Kind) ? 3 : Faces.Led(s.Kind) ? 4 : Faces.Miles(s.Kind) ? s.Fast ? 2 : 1 : Faces.Street(s.Kind) || s.Kind is Kind.KrGuide or Kind.JpGuide or Kind.KrEntry or Kind.JpEnter ? 1 : 2;

        /// <summary>찾을 글: 적은 글과 판에 보이는 글(일본어 · 로마자로 바뀐 것).</summary>
        internal static string Hay(Sign s)
        {
            if (Faces.Notice(s.Kind)) return s.Title;
            var d = Faces.Defs(s.Kind);
            var shown = Reading.Shown(s);
            var all = new StringBuilder();
            for (int i = 0; i < d.Length; i++)
                if (Typed(d[i].Type)) all.Append(s.Text[i]).Append('\n').Append(shown[i]).Append('\n');
            return all.ToString();
        }

        const int Lost = 1, NoStreet = 5, Cut = 8;

        /// <summary>손봐야 할 까닭(0 = 없음): 길을 못 찾음 → 목적지까지 끊김(Cut + 줄) → 자동 채우기가 비워 둔 칸(2 ~ 4). measuring = 거리를 아직 재는 중이라 0 을 믿지 않음.</summary>
        internal static int Ails(Sign s, bool measuring)
        {
            if (s.Astray) return Lost;
            for (int i = 0; i < s.To.Length && !measuring; i++)
                if (s.To[i].Set && s.To[i].Distance == 0) return Cut + i;
            if (s.Sub != 0 && s.Goal.Set && s.Distance == 0 && !measuring) return Cut;
            for (int n = 0; n < 3; n++)
                if (Numbers.Gap(s, n) != null) return Faces.Street(s.Kind) ? NoStreet : 2 + n;
            return 0;
        }

        internal static string Ail(Sign s, int why)
        {
            if (why >= Cut && s.To.Length == 0) return "찍은 자리까지 길이 끊겼어요";
            if (why >= Cut)
            {
                string name = s.Text[(why - Cut) * (s.Text.Length / s.To.Length) + Faces.NameAt(s.Kind)];
                return (name.Length > 0 ? name : "목적지 " + (why - Cut + 1)) + "까지 길이 끊겼어요";
            }
            return why switch
            {
                0 => null,
                Lost => "서 있던 길을 못 찾아요",
                2 => "노선 번호가 비어 있어요",
                3 => "지명이 비어 있어요",
                4 => "분기점 · 나들목 이름이 비어 있어요",
                _ => "도로 이름이 비어 있어요",
            };
        }

        internal static bool Hit(string hay, string find) => hay.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0;

        // ---------------- 줄 만들기 · 거르기

        static string About(Sign s) =>
            (Faces.Korean(s.Kind) ? "한국 " : "일본 ") + (Faces.Notice(s.Kind) ? NoticeGroups[NoticeArt.Find(s.Text[0]).Group] + " 표지" : Faces.Street(s.Kind) ? PaneNames[(int)Pane.Street] : Faces.Led(s.Kind) ? "전광판" : Faces.Stand(s.Kind) > 0 ? PaneNames[(int)Pane.Highway] : Faces.Stop(s.Kind) ? PaneNames[(int)(Faces.Rest(s.Kind) ? Pane.Rest : Pane.Toll)] : Faces.Exit(s.Kind) ? PaneNames[(int)(s.Kind == Kind.KrAhead ? Pane.Ahead : Pane.Fork)] : s.Kind >= Kind.KrOut ? SmallNames[s.Kind - Kind.KrOut] : PaneNames[(int)s.Kind / 2]) + (s.Set != 0 ? " · 세트" : "");

        static void Listing(Sign[] all)
        {
            if (listFrom == all) return;
            listFrom = all;
            rows = new Row[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].Seen && Faces.Miles(all[i].Kind)) Locate(all[i]); // 종류가 길에 달린 것은 바로
                rows[i] = new Row { Of = all[i], Name = all[i].Title, About = About(all[i]) };
                Judged(rows[i]);
            }
            var kept = new HashSet<Sign>(all);
            foreach (var s in new List<Sign>(shots.Keys))
            {
                if (kept.Contains(s))
                {
                    shots[s].Stale = true;
                    continue;
                }
                Wipe(shots[s]);
                shots.Remove(s);
            }
            Sift();
        }

        /// <summary>줄의 종류와 까닭을 다시 봄. 달라졌으면 true.</summary>
        static bool Judged(Row r)
        {
            int ail = Ails(r.Of, Route.Pending(r.Of)), group = Group(r.Of);
            if (ail == r.Ail && group == r.Group) return false;
            r.Ail = ail;
            r.Why = Ail(r.Of, ail);
            r.Group = group;
            return true;
        }

        /// <summary>서 있는 길을 찾아 둠: 못 찾는지, 고속도로인지.</summary>
        static void Locate(Sign s)
        {
            s.Seen = true;
            s.Astray = !Route.Road(s, out ushort seg, out _, out _);
            if (!s.Astray) s.Fast = Singleton<NetManager>.instance.m_segments.m_buffer[seg].Info.m_netAI is RoadBaseAI { m_highwayRules: true };
        }

        /// <summary>목록이 보이는 동안 프레임마다 몇 줄씩 길을 다시 찾아봄(한꺼번에 찾으면 목록을 열 때 멈칫함).</summary>
        static void Seek()
        {
            if (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)) return; // 누르는 사이에 줄이 밀리면 다른 판이 눌림
            bool other = false;
            for (int n = Mathf.Min(Survey, rows.Length); n > 0; n--)
            {
                surveyAt = (surveyAt + 1) % rows.Length;
                Locate(rows[surveyAt].Of);
                other |= Judged(rows[surveyAt]);
            }
            if (other) Sift();
        }

        static void Sift()
        {
            string find = listFind.Trim();
            int need = 0;
            hits.Clear();
            listTall = 0f;
            foreach (var r in rows)
            {
                if (r.Ail != 0) need++;
                if (listKind > 0 && r.Group != listKind || listNeed && r.Ail == 0 || find.Length > 0 && !Hit(r.Hay ??= Hay(r.Of), find)) continue;
                r.Y = listTall;
                r.H = Ux.Step56 + (r.Ail != 0 ? Ux.LineCaption : 0f);
                listTall += r.H;
                hits.Add(r);
            }
            bool whole = find.Length == 0 && listKind == 0 && !listNeed;
            listCount = whole ? rows.Length + "개 · 고르면 그 자리로 가요" : rows.Length + "개 가운데 " + hits.Count + "개";
            listNeeds = need > 0 ? "확인 필요 " + need : "확인 필요";
            listFill = whole ? "모두 자동 채우기" : "보이는 " + hits.Count + "개 자동 채우기";
            listNone = rows.Length == 0 ? "아직 놓은 안내판이 없어요." : listNeed && need == 0 ? "확인이 필요한 안내판이 없어요." : "찾는 안내판이 없어요.";
        }

        static void Sifted()
        {
            ScrollArea.Reset("rmList");
            Sift();
        }

        // ---------------- 그리기

        /// <summary>찾는 칸은 위에, 채우기 단추는 아래에 붙여 두고 줄만 굴림.</summary>
        static void ListPanel()
        {
            Listing(SignSave.All);
            bool any = rows.Length > 0;
            float w = ListW - Pad * 2f, x = MenuW + Pad * 2f, top = Pad + Ux.LineTitle + Ux.Step12, head = any ? top + (FieldH + Gap) * 2f + Ux.LineCaption + Ux.Step4 : top, foot = any ? Ux.Step12 + Ux.BtnH + Pad : Pad;
            float body = hits.Count > 0 ? listTall : Ux.LineBody, h = Mathf.Min(body, Draw.Height - Pad * 2f - head - foot);
            panel = new Rect(MenuW + Pad, Pad, ListW, head + h + foot);
            if (Draw.Repaint)
            {
                Draw.Box(panel, Pal.GroundCard, Pal.Hairline, Ux.RadiusCard);
                Draw.TextFit(new Rect(x, panel.y + Pad, w, Ux.LineTitle), PaneNames[(int)Pane.List], Ux.FontTitle, Pal.InkTxt, true);
                if (hits.Count == 0) Draw.TextFit(new Rect(x, panel.y + head, w, Ux.LineBody), listNone, Ux.FontBody, Pal.InkSub);
            }
            if (!any) return;
            float y = panel.y + top;
            string find = Textfield.In(new Rect(x, y, w, FieldH), listFind, 40, "지명 · 노선 번호", Icons.Search, name: "rmFind", font: Ux.FontBody, clearable: true);
            if (find != listFind)
            {
                listFind = find;
                Sifted();
            }
            y += FieldH + Gap;
            float chip = Chip.Width(listNeeds, false);
            Select.In(new Rect(x, y, w - chip - Gap, FieldH), ListKinds[listKind], null, ListKinds, null, listKind, k =>
            {
                listKind = k;
                Sifted();
            }, tip: "안내판 종류");
            Chip.At(x + w - chip, y + FieldH * 0.5f, listNeeds, listNeed, () =>
            {
                listNeed = !listNeed;
                Sifted();
            }, tip: "길을 못 찾거나 빈 칸이 남은 안내판만");
            y += FieldH + Gap;
            if (Draw.Repaint) Draw.TextFit(new Rect(x, y, w, Ux.LineCaption), listCount, Ux.FontCaption, Pal.InkSub);
            if (hits.Count > 0) ScrollArea.In(new Rect(panel.x, panel.y + head, ListW, h), "rmList", listTall, true, ListRows);
            if (Button.Paint(new Rect(x, panel.yMax - Pad - Ux.BtnH, w, Ux.BtnH), listFill, Tone.Neutral, default, default, enabled: hits.Count > 0, tip: "빈 칸만 채우고 직접 적은 글은 그대로 둬요")) AutoFill(hits);
        }

        static void ListRows(Rect view)
        {
            const float left = Pad + ShotW + Ux.Step12;
            foreach (var row in hits)
            {
                if (row.Y + row.H < view.y) continue;
                if (row.Y > view.yMax) break;
                var s = row.Of;
                var r = new Rect(Pad - Gap, row.Y, ListW - Pad * 2f + Gap * 2f, row.H);
                if (Draw.Repaint)
                {
                    bool on = s == lastSeen;
                    if (on) Draw.Round(r, Look.PastelFill, Ux.RadiusCtrl);
                    else if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                    Shot(s, new Rect(Pad, Mathf.Round(r.center.y - ShotH * 0.5f), ShotW, ShotH));
                    float w = r.xMax - Gap - left, y = r.y + Gap;
                    Draw.TextFit(new Rect(left, y, w, Ux.LineBody), row.Name, Ux.FontBody, on ? Look.PastelInk : Pal.InkTxt, on);
                    y += Ux.LineBody;
                    Draw.TextFit(new Rect(left, y, w, Ux.LineCaption), row.About, Ux.FontCaption, on ? Look.PastelInk : Pal.InkSub);
                    y += Ux.LineCaption;
                    if (row.Ail != 0)
                    {
                        Color ink = on ? Look.PastelInk : Look.WarnInk;
                        Draw.Icon(Icons.Warn, new Rect(left, y, Ux.IconS, Ux.IconS), ink, Ux.IconBox, Ux.IconLine);
                        Draw.TextFit(new Rect(left + Ux.IconS + Ux.Step4, y, w - Ux.IconS - Ux.Step4, Ux.LineCaption), row.Why, Ux.FontCaption, ink);
                    }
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

        /// <summary>줄의 작은 판 그림. 한 프레임에 하나씩 그려 목록을 열거나 굴릴 때 멈칫하지 않게.</summary>
        static void Shot(Sign s, Rect r)
        {
            if (Faces.Notice(s.Kind))
            {
                Pictured(r, NoticeArt.Find(s.Text[0]), ShotH);
                return;
            }
            if (Faces.Led(s.Kind))
            {
                float tall = LedTall(r.width, s.Kind);
                LedPicture(new Rect(r.x, Mathf.Round(r.center.y - tall * 0.5f), r.width, 0f), s, Leds.Turn(s), out _);
                return;
            }
            if (!shots.TryGetValue(s, out var f)) shots[s] = f = new Face { Stale = true };
            if (f.Stale && shotAt != Time.frameCount)
            {
                shotAt = Time.frameCount;
                Repreview(f, Posed(f, s));
            }
            if (f.Pics.Length == 0) return;
            var m = Bounds(f);
            float k = Fit(m), x = r.center.x - m.width * k * 0.5f, y = r.center.y - m.height * k * 0.5f;
            for (int i = 0; i < f.Pics.Length; i++)
            {
                var q = Extent(f.All[i]);
                Draw.Image(new Rect(x + (q.x - m.x) * k, y + (m.yMax - q.yMax) * k, q.width * k, q.height * k), f.Pics[i], 1f, ScaleMode.StretchToFill);
            }
        }

        static float Fit(Rect m) => Mathf.Min(ShotW / m.width, ShotH / m.height);

        /// <summary>작은 그림에 넣을 판들을 놓고 배율을 돌려줌.</summary>
        static float Posed(Face f, Sign s)
        {
            f.Of = s.Copy();
            if (Faces.Gantry(s.Kind)) Widen(f.Of);
            f.All = Hung(f.Of);
            return Fit(Bounds(f));
        }

        /// <summary>자가 검사(문제 없으면 null): 가장 낮은 해상도에서도 작은 그림의 판마다 점이 있음.</summary>
        internal static string ShotCheck(Sign s)
        {
            if (Faces.Led(s.Kind) || Faces.Notice(s.Kind)) return null;
            var f = new Face();
            float k = Posed(f, s);
            foreach (var p in f.All)
            {
                var a = SignModel.Paint(p.Plate, Faces.Korean(s.Kind), Mathf.RoundToInt(p.Width * k * 0.5f));
                bool none = a.W < 1 || a.H < 1;
                a.Done();
                if (none) return "작은 그림 " + p.Width * k;
            }
            return null;
        }

        // ---------------- 같은 모양으로 놓기

        /// <summary>이런 판을 새로 놓는 화면. 세트로만 세우는 작은 판(나가는 곳 · 입구 · 진입부)은 없음(List).</summary>
        static Pane Maker(Sign s) => s.Kind switch
        {
            Kind.KrNotice or Kind.JpNotice => Pane.Notice,
            Kind.KrStreet or Kind.JpStreet or Kind.KrRoads => Pane.Street,
            Kind.KrLedGantry or Kind.JpLedGantry => Pane.FastLed,
            Kind.KrLedPost or Kind.JpLedPost => Pane.Led,
            Kind.KrRest or Kind.JpRest => Pane.Rest,
            Kind.KrToll or Kind.JpToll => Pane.Toll,
            Kind.KrMiles or Kind.JpMiles => s.Fast ? Pane.FastMiles : Pane.Miles,
            Kind.KrAhead => Pane.Ahead,
            Kind.JpAhead or Kind.KrFork => Pane.Fork,
            Kind.KrGuide or Kind.JpGuide => Pane.Guide,
            _ => Faces.Gore(s.Kind) || Faces.Twin(s.Kind) ? Pane.Highway : Pane.List,
        };

        /// <summary>모양만 가져와 새로 놓기로. 글과 거리는 새 자리의 길을 보고 채움.</summary>
        static void PutAlike(Sign s)
        {
            Locate(s);
            pane = Maker(s);
            japan = !Faces.Korean(s.Kind);
            if (s.Kind is Kind.KrStreet or Kind.KrRoads) streetShape = s.Kind == Kind.KrRoads ? 1 : 0;
            StopTyping();
            Drop(ref Draft);
            Draft = alike = s.Alike();
            Show(pane);
        }
    }
}
