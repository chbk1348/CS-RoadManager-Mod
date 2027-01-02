using System;
using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>
    /// 노선 화면(같은 캔버스의 '노선 긋기' · '노선 목록'): 도로를 눌러 노선을 긋고, 목록에서 고치고 지움.
    /// 다 그은 노선은 선을 보이지 않고 길 위에 마크와 번호만 띄움. 선은 긋는 중 · 고른 노선에만.
    /// </summary>
    internal static partial class Editor
    {
        const float LineW = 352f;
        const string IcLine = "M6 19a2 2 0 1 0 0-4a2 2 0 0 0 0 4M18 9a2 2 0 1 0 0-4a2 2 0 0 0 0 4M8 17h6a3 3 0 0 0 0-6h-4a3 3 0 0 1 0-6h6";

        static readonly string[] KindNames = { "고속도로", "국도", "지방도" }, PointNames = { "시작", "지나갈 점", "끝" };

        /// <summary>긋거나 고치는 중인 것(사본) · 고치기 전의 것(새로 긋는 중이면 null) · 목록에서 고른 것.</summary>
        static Line line, editing, chosen;
        static readonly List<Vector3[]> undo = new();
        static bool aimed, namingHighway;
        static Vector3 aim;

        internal static bool OnLines => Open && pane == Pane.Lines;

        internal static Line Drawing => line;

        static void LeaveLines()
        {
            line = editing = chosen = null;
            undo.Clear();
            routeHits.Clear();
            aimed = false;
            counted = null;
        }

        static void DropBadges()
        {
            foreach (var t in badges.Values)
                if (t != null) UnityEngine.Object.Destroy(t);
            badges.Clear();
        }

        /// <summary>긋던 것을 버리고 목록으로.</summary>
        static void LineList()
        {
            if (line == null) return;
            chosen = editing;
            line = editing = null;
            undo.Clear();
            GUIUtility.keyboardControl = 0;
        }

        /// <summary>오른쪽 클릭 · Esc: 마지막에 한 일 되돌리기 → 긋기 그만두기 → 고른 것 풀기.</summary>
        static bool LineBack()
        {
            if (!OnLines) return false;
            if (line != null && undo.Count > 0)
            {
                line.Points = undo[undo.Count - 1];
                undo.RemoveAt(undo.Count - 1);
                Solve();
            }
            else if (line != null) LineList();
            else if (chosen != null) chosen = null;
            else return false;
            return true;
        }

        static void Begin(Line from)
        {
            namingHighway = false;
            editing = from;
            line = from != null ? from.Copy() : new Line { Japan = japan };
            undo.Clear();
            GUIUtility.keyboardControl = 0;
        }

        static void Solve()
        {
            line.Solved = false;
            Lines.Solve(line, true);
        }

        /// <summary>도구에서 프레임마다: 커서가 가리키는 길. 긋는 중이면 점을 더하고, 아니면 그 길의 노선을 고름.</summary>
        internal static void AimLine(ushort seg, Vector3 hit, bool click)
        {
            aimed = line != null && seg != 0 && Route.Ways(seg) != 0;
            if (aimed) aim = Singleton<NetManager>.instance.m_segments.m_buffer[seg].GetClosestPosition(hit);
            if (!click) return;
            if (line == null)
            {
                Line other = null;
                foreach (var l in Lines.All)
                    if (l != chosen && (On(l.There, seg) || On(l.Back, seg))) other = l;
                if (other != null) chosen = other;
                return;
            }
            if (!aimed)
            {
                Toast.Show(seg == 0 ? "길에서 멀어요" : "차가 다니지 않는 길이에요", ToastKind.Info);
                return;
            }
            if (namingHighway && line.Points.Length == 0)
            {
                var walk = Bundle.Roads();
                if (!walk.Fast(seg))
                {
                    Toast.Show("고속도로를 선택하세요.", ToastKind.Info);
                    return;
                }
                foreach (var existing in Lines.All)
                    if (existing.Kind == LineKind.Highway && (On(existing.There, seg) || On(existing.Back, seg)))
                    {
                        Begin(existing);
                        return;
                    }
                undo.Add(line.Points);
                line.Points = new[] { walk.HighwayEnd(seg, false), walk.HighwayEnd(seg, true) };
                Solve();
                return;
            }
            foreach (var p in line.Points)
                if (Vector3.Distance(p, aim) < 8f) return;
            undo.Add(line.Points);
            line.Points = Lines.Insert(line.Points, aim);
            Solve();
        }

        static bool On(Path p, ushort seg)
        {
            foreach (var s in p.Steps)
                if (s.Seg == seg) return true;
            return false;
        }

        static void Commit()
        {
            line.Id = editing != null ? editing.Id : Lines.Next++;
            var all = new List<Line>(Lines.All);
            int i = editing != null ? all.IndexOf(editing) : -1;
            if (i >= 0) all[i] = line;
            else all.Add(line);
            Lines.All = all.ToArray();
            Links.Refresh(line);
            foreach (var f in forms)
                if (f != null) Links.Refresh(f, line);
            Lines.Changed();
            chosen = line;
            line = editing = null;
            undo.Clear();
            GUIUtility.keyboardControl = 0;
        }

        static void Remove(Line l)
        {
            var all = new List<Line>(Lines.All);
            int at = all.IndexOf(l);
            all.Remove(l);
            Lines.All = all.ToArray();
            Lines.Changed();
            chosen = null;
            // 안내판의 글은 남고 연결만 끊음
            var tied = new List<KeyValuePair<Sign, int>>();
            var texts = new List<string>();
            string Of(Sign s, int i) => string.Join("\n", s.Text, i, Mathf.Max(1, Links.Slot(Faces.Defs(s.Kind), i)));
            foreach (var s in SignSave.All)
                for (int i = 0; i < s.Link.Length; i++)
                    if (s.Link[i] == l.Id)
                    {
                        s.Link[i] = 0;
                        tied.Add(new KeyValuePair<Sign, int>(s, i));
                        texts.Add(Of(s, i));
                    }
            foreach (var f in forms)
                for (int i = 0; f != null && i < f.Link.Length; i++)
                    if (f.Link[i] == l.Id)
                    {
                        f.Link[i] = 0;
                        tied.Add(new KeyValuePair<Sign, int>(f, i));
                        texts.Add(Of(f, i));
                    }
            Toast.Show("노선을 지웠어요", ToastKind.Info, "되돌리기", null, () =>
            {
                var back = new List<Line>(Lines.All);
                back.Insert(Mathf.Clamp(at, 0, back.Count), l);
                Lines.All = back.ToArray();
                // 그 사이 다른 노선을 잇거나 손으로 고친 칸은 그대로 둠
                for (int k = 0; k < tied.Count; k++)
                    if (tied[k].Key.Link[tied[k].Value] == 0 && Of(tied[k].Key, tied[k].Value) == texts[k]) tied[k].Key.Link[tied[k].Value] = l.Id;
                Lines.Solve(l);
                Lines.Changed();
            });
        }

        // ---------------- 지도

        internal static void LineOverlay(RenderManager.CameraInfo cam)
        {
            var hot = line ?? chosen;
            if (hot != null) Stroke(cam, hot.Shown);
            if (aimed) CSModernUX.Marks.Ring(cam, Pal.MapArea, aim, CSModernUX.Marks.Tier.L);
        }

        /// <summary>길을 따라 한 줄로.</summary>
        internal static void Stroke(RenderManager.CameraInfo cam, ColossalFramework.Math.Bezier3[] way)
        {
            float w = MapStroke.Width(3f, 24f);
            int n = 0;
            foreach (var c in way)
                if (cam.Intersect(c.GetBounds())) n++;
            // 조각이 많이 보이면(멀리서 긴 노선) 테두리를 빼 그리는 수를 줄임
            if (n < 200)
                foreach (var c in way)
                    if (cam.Intersect(c.GetBounds())) MapStroke.Curve(cam, c, MapStroke.Halo(Pal.MapArea), MapStroke.HaloWidth(w));
            foreach (var c in way)
                if (cam.Intersect(c.GetBounds())) MapStroke.Curve(cam, c, Pal.MapArea, w);
        }

        static readonly Dictionary<string, Texture2D> badges = new();
        static readonly List<Rect> placed = new();
        static readonly List<KeyValuePair<Rect, Line>> routeHits = new();

        static float RouteMarkPx => Mathf.Clamp(Setting.Current.RouteMarkSize, 20, 56);

        static void ShiftRouteMark(int delta)
        {
            Setting.Current.RouteMarkSize = Mathf.Clamp(Setting.Current.RouteMarkSize + delta, 20, 56);
            Setting.Save();
            DropBadges();
            foreach (var l in Lines.All) l.Badge = null;
        }

        /// <summary>노선 화면에서 지도 위 노선 마크를 직접 클릭해 선택(분리된 고속도로 가운데 마크 · 비스듬한 각도 포함).</summary>
        internal static bool ClickRouteOverlay()
        {
            var p = Input.mousePosition;
            var m = new Vector2(p.x, Screen.height - p.y) / Draw.S;
            for (int i = routeHits.Count - 1; i >= 0; i--)
            {
                if (!routeHits[i].Key.Contains(m)) continue;
                chosen = routeHits[i].Value;
                GUIUtility.keyboardControl = 0;
                return true;
            }
            return false;
        }

        /// <summary>w × h 칸에 꼭 맞는 노선 표시 그림(도안이 없으면 null). 줄이거나 늘려 그리면 번호가 뭉개지므로 화면의 점 수 그대로 만듦.</summary>
        static Texture2D Badge(Line l, float w, float h)
        {
            string key = (l.Japan ? "j" : "k") + (int)l.Kind + l.No + "\n" + Mathf.RoundToInt(w * Draw.S) + " " + Mathf.RoundToInt(h * Draw.S);
            if (badges.TryGetValue(key, out var t)) return t;
            // 글자를 칠 때마다 새 그림이 생기므로 넘치면 비움
            if (badges.Count > 64 + Lines.All.Length) DropBadges();
            World.Busy();
            var p = Faces.Badge(l);
            return badges[key] = p == null ? null : SignModel.Clear(p, !l.Japan, Mathf.Max(8, Mathf.RoundToInt(Mathf.Min(w / p.W, h / p.H) * Draw.S * p.W)));
        }

        /// <summary>그림을 가운데 자리에, 화면의 점에 딱 맞춰.</summary>
        static Rect Sharp(Vector2 mid, Texture2D t) => new(Mathf.Round(mid.x * Draw.S - t.width * 0.5f) / Draw.S, Mathf.Round(mid.y * Draw.S - t.height * 0.5f) / Draw.S, t.width / Draw.S, t.height / Draw.S);

        /// <summary>길 위에 노선 마크와 번호. 멀수록 드문드문, 겹치는 것은 뺌.</summary>
        static void RouteMarks()
        {
            var cam = Camera.main;
            if (!Draw.Repaint || cam == null) return;
            routeHits.Clear();
            float size = RouteMarkPx, stamp = Draw.S * 1000f + size;
            var eye = cam.transform.position;
            bool pickable = OnLines && line == null;
            for (var kind = LineKind.Highway; kind <= LineKind.Local; kind++)
                foreach (var l in Lines.All)
                {
                    if (l.Kind != kind || l == editing || (!pickable && l == chosen)) continue;
                    for (int i = 0; i < l.Marks.Length; i++)
                    {
                        // 화면에서 300px 쯤 떨어지게 둘 · 넷 · 여덟째마다. 카메라가 움직여도 자리는 그대로
                        int each = 1;
                        for (float d = Vector3.Distance(eye, l.Marks[i]); each * Lines.MarkEvery < d * 0.35f; each *= 2) { }
                        if (i % each != (l.Marks.Length > each ? each / 2 : l.Marks.Length / 2)) continue;
                        var s = cam.WorldToScreenPoint(l.Marks[i]);
                        if (s.z <= 0f || !Open && Draw.IsOccludedByGame(s)) continue;
                        if (l.Tag == null || l.Drawn && (l.Badge == null || l.DrawnAt != stamp))
                        {
                            l.Tag = l.Label;
                            l.Badge = Badge(l, size, size);
                            l.DrawnAt = stamp;
                            l.Drawn = l.Badge != null;
                        }
                        var badge = l.Badge;
                        var at = new Vector2(s.x, Screen.height - s.y) / Draw.S;
                        var r = badge == null ? MapLabel.At(at, l.Tag) : Sharp(at, badge);
                        if (r.xMax < 0f || r.x > Draw.Width || r.yMax < 0f || r.y > Draw.Height || Crowded(r)) continue;
                        placed.Add(r);
                        if (pickable)
                        {
                            routeHits.Add(new KeyValuePair<Rect, Line>(r, l));
                            if (l == chosen || Draw.Hover(r))
                                Draw.Round(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), l == chosen ? Pal.MapArea : Pal.RoadSignInk, Ux.RadiusTag);
                        }
                        if (badge != null) Draw.Image(r, badge, 1f, ScaleMode.StretchToFill);
                        else MapLabel.Paint(r, l.Tag);
                    }
                }
        }

        static bool Crowded(Rect r)
        {
            foreach (var p in placed)
                if (p.Overlaps(r)) return true;
            return false;
        }

        /// <summary>찍은 점의 번호, 고른 노선의 이름과 km.</summary>
        static void LineLabels()
        {
            var cam = Camera.main;
            if (!Draw.Repaint || cam == null) return;
            if (line == null)
            {
                if (chosen == null) return;
                for (int i = 0; i < Posts.All.Length; i++)
                    if (Posts.Owner[i] == chosen.Id) MapLabel.Put(cam, Posts.All[i].At, Posts.All[i].Text[0] + "km");
                if (chosen.Marks.Length > 0) MapLabel.Put(cam, chosen.Marks[chosen.Marks.Length / 2], chosen.Label, Km(chosen.Length), MapLabel.State.Hot);
                return;
            }
            const float R = Ux.Step12;
            for (int i = 0; i < line.Points.Length; i++)
            {
                if (i > 0 && i == line.Points.Length - 1 && line.Solved && line.Label.Length > 0) MapLabel.Put(cam, line.Points[i], line.Label, Km(line.Length));
                var s = cam.WorldToScreenPoint(line.Points[i]);
                if (s.z > 0f) Number(new Vector2(s.x, Screen.height - s.y) / Draw.S, R, i + 1, i == 0);
            }
        }

        /// <summary>번호가 든 점. 공통 지도 표시(Marks)와 같게 시작점은 흰 면에 색 테두리, 나머지는 색 면에 흰 테두리.</summary>
        static void Number(Vector2 at, float r, int n, bool start = false)
        {
            Draw.Dot(at, r, start ? Pal.MapArea : Pal.MapEdge);
            Draw.Dot(at, r - Ux.MarkHalo, start ? Pal.MapHandle : Pal.MapArea);
            Draw.Text(new Rect(at.x - r, at.y - r, r * 2f, r * 2f), n.ToString(), Ux.FontCaption, start ? Pal.MapArea : Pal.MapOnArea, true, TextAnchor.MiddleCenter);
        }

        static string Km(float m) => (m / 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "km";

        // ---------------- 판

        static void LineBody(float w)
        {
            if (line != null) LineForm(w);
            else LineList(w);
        }

        static void Title(float w, string text)
        {
            fy += Gap;
            if (Draw.Repaint) Draw.TextFit(new Rect(Pad, fy, w, Ux.LineBody), text, Ux.FontBody, Pal.InkTxt, true);
            fy += Ux.LineBody + Gap;
        }

        static void Small(float w, string text, bool bad = false)
        {
            float h = Mathf.Ceil(Draw.TextHeight(text, Ux.FontCaption, w));
            if (Draw.Repaint) Draw.Text(new Rect(Pad, fy, w, h), text, Ux.FontCaption, bad ? Pal.Red : Pal.InkSub, false, TextAnchor.UpperLeft, true);
            fy += h + Ux.Step12;
        }

        /// <summary>노선 표시를 칸 가운데에.</summary>
        static void PaintBadge(Rect r, Line l)
        {
            var t = Badge(l, r.width, r.height);
            if (t != null) Draw.Image(Sharp(r.center, t), t, 1f, ScaleMode.StretchToFill);
        }

        static bool SwitchRow(float w, string label, bool on)
        {
            var r = new Rect(Pad, fy, w, FieldH);
            if (Draw.Repaint) Draw.Text(r, label, Ux.FontBody, Pal.InkTxt);
            fy += FieldH + Gap;
            return Switch.In(Switch.At(r), on);
        }

        static void LineForm(float w)
        {
            Note(w, namingHighway ? "고속도로를 누르고 양방향 경로를 확인한 뒤 이름을 저장하세요." : "시작과 끝을 누르면 길을 따라 이어져요.");
            Segmented.In(new Rect(Pad, fy, w, FieldH), Countries, line.Japan ? 1 : 0, out int c, true);
            if (c >= 0) japan = line.Japan = c == 1;
            fy += FieldH + Ux.Step16;
            Segmented.In(new Rect(Pad, fy, w, FieldH), KindNames, (int)line.Kind, out c, true);
            if (c >= 0) line.Kind = (LineKind)c;
            fy += FieldH + Gap;
            Title(w, "이름");
            const float NoW = 52f;
            float half = Mathf.Floor((w - NoW - Gap * 2f) * 0.5f);
            line.No = LineField(new Rect(Pad, fy, NoW, FieldH), line.No, 4, "번호", "rmLineNo");
            string was = line.Name;
            line.Name = LineField(new Rect(Pad + NoW + Gap, fy, half, FieldH), line.Name, 20, "이름", "rmLineName");
            line.Roman = Reading.Follow(was, line.Name, line.Roman, !line.Japan);
            line.Roman = LineField(new Rect(Pad + NoW + Gap * 2f + half, fy, half, FieldH), line.Roman, 32, "로마자", "rmLineRoman");
            fy += FieldH + Gap;
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "번호 랜덤으로 정하기", Tone.Neutral, default, default, tip: "이 나라와 도로 종류에 맞고 아직 안 쓴 번호를 골라요"))
            {
                GUIUtility.keyboardControl = 0; // 번호 칸에 커서가 있으면 새 번호가 안 보임
                line.No = Dice.Roll(line, Lines.All, dice);
            }
            fy += Ux.BtnH + Gap;
            string label = line.Label;
            if (label.Length > 0)
            {
                var box = new Rect(Pad, fy, w, Ux.Step64);
                if (Draw.Repaint)
                {
                    Draw.Round(box, Pal.GroundRaised, Ux.RadiusCtrl);
                    var spot = new Rect(box.x + Ux.Step12, box.y + Gap, Ux.Step64 + Ux.Step24, box.height - Gap * 2f);
                    bool mark = Badge(line, spot.width, spot.height) != null;
                    if (mark) PaintBadge(spot, line);
                    float x = mark ? box.x + Ux.Step64 + Ux.Step48 : box.x + Ux.Step16;
                    Draw.TextFit(new Rect(x, box.y, box.xMax - Ux.Step12 - x, box.height), label, Ux.FontBody, Pal.InkTxt);
                }
                fy += box.height + Gap;
            }
            Title(w, "지나는 점");
            if (line.Points.Length == 0) Small(w, "아직 누른 곳이 없어요. 다른 길로 가면 지나갈 점을 더 누르세요.");
            float km = 0f;
            for (int i = 0; i < line.Points.Length; i++)
            {
                var r = new Rect(Pad, fy, w, FieldH);
                fy += FieldH + Gap;
                bool last = i > 0 && i == line.Points.Length - 1, known = line.Solved && line.Legs.Length == line.Points.Length - 1;
                if (known && i > 0) km += line.Legs[i - 1];
                if (Draw.Repaint)
                {
                    Number(new Vector2(r.x + Ux.Step12, r.center.y), Ux.Step12, i + 1, i == 0);
                    Draw.Text(new Rect(r.x + Ux.Step32, r.y, w, r.height), PointNames[i == 0 ? 0 : last ? 2 : 1], Ux.FontBody, Pal.InkTxt);
                    if (known) Draw.Text(new Rect(r.x, r.y, w - r.height - Gap, r.height), i > 0 && line.Legs[i - 1] <= 0f ? "안 이어짐" : Km(km), Ux.FontBody, Pal.InkSub, false, TextAnchor.MiddleRight);
                }
                if (!IconButton.Paint(new Rect(r.xMax - r.height, r.y, r.height, r.height), Icons.Close, "이 점 지우기")) continue;
                undo.Add(line.Points);
                var rest = new List<Vector3>(line.Points);
                rest.RemoveAt(i);
                line.Points = rest.ToArray();
                Solve();
                break;
            }
            Line(w);
            if (SwitchRow(w, "1km마다 거리 표지", line.Posts)) line.Posts = !line.Posts;
            bool ready = false;
            if (line.Points.Length < 2) Small(w, "길을 두 곳 이상 누르세요.");
            else if (!line.Solved) Small(w, "길을 찾는 중이에요.");
            else if (line.Shown.Length == 0) Small(w, "이어지는 길을 못 찾았어요. 다른 곳을 눌러 보세요.", true);
            else
            {
                ready = label.Length > 0;
                if (line.Broken) Small(w, "이어지지 않는 곳이 있어요. 그 사이에 지나갈 점을 더 눌러 보세요.", true);
                else if (line.There.Steps.Length == 0 || line.Back.Steps.Length == 0) Small(w, "돌아오는 길을 못 찾아 한 방향만 이어요.");
                Small(w, ready ? Renames() : "번호나 이름을 적으면 만들 수 있어요.");
            }
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), editing != null ? "저장" : "노선 만들기", Tone.Primary, default, default, enabled: ready)) Commit();
            fy += Ux.BtnH;
        }

        static readonly System.Random dice = new();

        static string LineField(Rect r, string was, int max, string hint, string name)
        {
            string now = Textfield.In(r, was, max, hint, name: name, font: Ux.FontBody);
            return now == was ? was : Clean(now);
        }

        // 바뀔 이름의 수는 길이나 이름이 달라졌을 때만 셈
        static Path counted;
        static string countedLabel, countedText;

        static string Renames()
        {
            if (Names.Off) return "이 도시의 도로 이름은 되돌려 둔 상태예요. 모드 설정에서 다시 붙일 수 있어요.";
            var key = line.There.Steps.Length > 0 ? line.There : line.Back;
            if (counted == key && countedLabel == line.Label) return countedText;
            counted = key;
            countedLabel = line.Label;
            Names.Count(line, out int all, out int own);
            countedText = all == 0 ? "지나는 길의 이름이 이 노선 이름으로 바뀌어요." : $"지나는 길 {all}곳의 이름이 바뀌어요." + (own > 0 ? $" 그중 {own}곳은 직접 지은 이름이에요." : "") + " 노선을 지우면 되돌아와요.";
            return countedText;
        }

        static void LineList(float w)
        {
            var all = Lines.All;
            Note(w, all.Length == 0 ? "아직 그은 노선이 없어요." : "고르면 지도에서 노선을 짚어 줘요.");
            const float MarkW = Ux.Step64;
            foreach (var l in all)
            {
                var r = new Rect(Pad - Gap, fy, w + Gap * 2f, Ux.Step56);
                fy += r.height;
                bool on = l == chosen;
                if (Draw.Repaint)
                {
                    if (on) Draw.Round(r, Look.PastelFill, Ux.RadiusCtrl);
                    else if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                    PaintBadge(new Rect(Pad, r.y + Gap, MarkW, r.height - Gap * 2f), l);
                    float x = Pad + MarkW + Ux.Step12;
                    Draw.TextFit(new Rect(x, r.y + Gap, r.xMax - Gap - x, Ux.LineBody), l.Label, Ux.FontBody, on ? Look.PastelInk : Pal.InkTxt, on);
                    Draw.TextFit(new Rect(x, r.y + Gap + Ux.LineBody, r.xMax - Gap - x, Ux.LineCaption), About(l), Ux.FontCaption, on ? Look.PastelNote : Pal.InkSub);
                }
                if (!Draw.Button(r)) continue;
                chosen = l;
                var cam = ToolsModifierControl.cameraController;
                if (cam != null && l.Marks.Length > 0)
                {
                    cam.ClearTarget();
                    cam.m_targetPosition = l.Marks[l.Marks.Length / 2];
                    cam.m_targetSize = Mathf.Clamp(l.Length * 0.6f, 300f, 4000f);
                }
            }
            if (chosen != null)
            {
                Line(w);
                var l = chosen;
                if (Draw.Repaint) Draw.TextFit(new Rect(Pad, fy, w, Ux.LineBody), l.Label, Ux.FontBody, Pal.InkTxt, true);
                fy += Ux.LineBody + Gap;
                Measured(w, "도로 이름", Names.Off ? "되돌려 둠" : l.Shown.Length + "구간을 바꿈");
                int left = Names.Left(l);
                if (left > 0)
                {
                    Measured(w, "노선 밖의 같은 이름", left + "구간");
                    if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "노선 밖의 이름 지우기", Tone.Neutral, default, default, tip: "노선이 지나지 않는 길에서 이 이름을 지워요. 직접 지은 같은 이름도 지워져요"))
                        Toast.Show($"{left}구간의 이름을 지웠어요", ToastKind.Info, "되돌리기", null, Names.Wipe(l));
                    fy += Ux.BtnH + Gap;
                }
                Measured(w, "연결된 안내판", Links.Count(l) + "개");
                if (SwitchRow(w, "1km마다 거리 표지", l.Posts))
                {
                    l.Posts = !l.Posts;
                    Lines.Changed();
                }
                float half = (w - Gap) * 0.5f;
                bool edit = Button.Paint(new Rect(Pad, fy, half, Ux.BtnH), "고치기", Tone.Neutral, default, default, Icons.Edit), drop = Button.Paint(new Rect(Pad + half + Gap, fy, half, Ux.BtnH), "지우기", Tone.Danger, default, default, IcDel);
                fy += Ux.BtnH + Ux.Step12;
                Small(w, "이름을 고치면 연결된 안내판도 함께 바뀌어요.");
                if (edit) Begin(l);
                else if (drop) Remove(l);
                if (edit || drop) return;
            }
            Line(w);
            if (SwitchRow(w, "평소에도 지도에 노선 마크 보이기", Setting.Current.RouteMarks))
            {
                Setting.Current.RouteMarks = !Setting.Current.RouteMarks;
                Setting.Save();
            }
            int markSize = Mathf.Clamp(Setting.Current.RouteMarkSize, 20, 56);
            Stepper.In(Labelled("마크 크기", w), markSize + "px", () => ShiftRouteMark(-4), () => ShiftRouteMark(4), "작게", "크게", canMinus: markSize > 20, canPlus: markSize < 56);
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "고속도로 이름 지정", Tone.Neutral, default, default))
            {
                Begin(null);
                line.Kind = LineKind.Highway;
                line.Posts = false;
                namingHighway = true;
            }
            fy += Ux.BtnH + Gap;
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "새 노선 긋기", Tone.Primary, default, default)) Begin(null);
            fy += Ux.BtnH;
        }

        static string About(Line l)
        {
            if (!l.Solved) return "길을 찾는 중";
            if (l.Shown.Length == 0) return "지나던 길이 없어졌어요";
            string way = l.There.Steps.Length == 0 || l.Back.Steps.Length == 0 ? "한 방향 " : l.Split ? "상행 · 하행 " : "왕복 ";
            return way + Km(l.Length) + (l.Broken ? " · 끊긴 곳 있음" : "");
        }

        // ---------------- 안내판의 노선 칸

        static Line[] suitFrom;
        static readonly Dictionary<int, Line[]> suits = new();

        /// <summary>이 칸에 넣을 수 있는 노선들(목록이 바뀔 때만 다시 고름).</summary>
        static Line[] Suiting(bool kor, int slot)
        {
            if (suitFrom != Lines.All)
            {
                suitFrom = Lines.All;
                suits.Clear();
            }
            int key = slot * 2 + (kor ? 1 : 0);
            if (!suits.TryGetValue(key, out var list)) suits[key] = list = Array.FindAll(suitFrom, l => Links.Suits(l, kor, slot));
            return list;
        }

        static string[] With(string[] first, Line[] lines)
        {
            var all = new string[first.Length + lines.Length];
            first.CopyTo(all, 0);
            for (int i = 0; i < lines.Length; i++) all[first.Length + i] = lines[i].Label;
            return all;
        }

        static readonly string[] byHand = { "직접 적음" };

        /// <summary>그어 둔 노선에서 고르기. size = 묶음의 칸 수(Links.Slot).</summary>
        static void RoadPick(Rect r, Sign s, int slot, bool kor, int size)
        {
            var lines = Suiting(kor, size);
            int cur = Array.FindIndex(lines, l => l.Id == s.Link[slot]) + 1;
            var names = With(byHand, lines);
            Select.In(r, names[cur], null, names, null, cur, k =>
            {
                if (k > 0) Links.Tie(s, slot, lines[k - 1]);
                else Links.Untie(s, slot);
                Changed();
            }, tip: "그어 둔 노선에서 고르기");
        }
    }
}
