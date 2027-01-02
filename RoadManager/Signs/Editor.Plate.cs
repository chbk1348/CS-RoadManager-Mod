using System;
using System.Collections.Generic;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>표지판에 바로 적기: 설정 판의 표지판 그림이나 길 위의 판에서 글자를 누르면 그 자리에 글 칸이 열림.</summary>
    internal static partial class Editor
    {
        /// <summary>설정 판에 그리는 안내판 하나.</summary>
        sealed class Face
        {
            /// <summary>빈 칸에 자리 글을 넣은 사본.</summary>
            public Sign Of;
            /// <summary>판의 칸 → 글을 받는 칸(세트의 글은 여러 판에 나뉨). null = 같은 칸.</summary>
            public int[] Map;
            /// <summary>자리 글인 칸(비트).</summary>
            public int Faint;
            public SignModel.Panel[] All;
            public Texture2D[] Pics = new Texture2D[0];
            public Dictionary<int, float[]>[] Spots = new Dictionary<int, float[]>[0], Stops = new Dictionary<int, float[]>[0];
            public string Key;
            public bool Stale;

            public int Field(int i) => Map == null ? i : i < Map.Length ? Map[i] : -1;
        }

        const string Focus = "rmSign";

        static Face[] faces = new Face[0];
        static Sign facesOf;
        static float previewAt;
        /// <summary>빈 칸에 자리 글을 흐리게 보임(끄면 길 위의 판과 같은 모양).</summary>
        static bool blanks = true;

        /// <summary>적고 있는 칸 · 그 글 칸이 열린 그림 · 이 칸을 닫은 뒤에 열 칸(−1 = 없음).</summary>
        static int focused = -1, typeFace, next = -1, nextFace;
        /// <summary>글 칸이 길 위의 판에 열림.</summary>
        static bool onRoad;
        static uint roadGround;
        /// <summary>글 칸이 막 열려 아직 초점을 못 받음.</summary>
        static bool opening;
        static int typeId;
        static Sign typeOf;
        static Rect box;
        /// <summary>조합 중인 한글(그림이 이것까지 그린 글) · 글자를 끌어 고르는 중.</summary>
        static string composing = "";
        static bool choosing;

        static bool Typed(Field f) => f is Field.Text or Field.Roman or Field.Number;

        // ---------------- 글 칸

        static void Edit(int field, int face, bool road)
        {
            bool open = focused >= 0 && !opening;
            if (!open)
            {
                Start(field, face);
                onRoad = road;
                return;
            }
            // 쓰던 칸이 조합 중인 글을 받아 닫힌 뒤에 염
            next = field;
            nextFace = face;
            GUIUtility.keyboardControl = 0;
        }

        static void Start(int field, int face)
        {
            focused = field;
            typeFace = face;
            typeOf = Current;
            opening = true;
            next = -1;
            previewAt = 0f;
        }

        static void StopTyping()
        {
            focused = next = -1;
            opening = onRoad = choosing = false;
        }

        /// <summary>지도를 누르면 도구가 글 칸보다 먼저 일함: 조합 중인 글을 넣고 닫음.</summary>
        static void Settle()
        {
            if (focused < 0 || typeOf == null) return;
            string was = typeOf.Text[focused], now = Live(was);
            int most = Most(Faces.Defs(typeOf.Kind)[focused].Type);
            if (now.Length > most) now = now.Substring(0, most);
            if (now != was)
            {
                Write(typeOf, focused, was, now);
                Input.imeCompositionMode = IMECompositionMode.Off; // 남은 조합이 다음 칸으로 새지 않게
            }
            StopTyping();
            GUIUtility.keyboardControl = 0;
        }

        static int Most(Field f) => f == Field.Number ? 4 : f == Field.Roman ? 32 : 20;

        static TextEditor Typer => opening || focused < 0 ? null : GUIUtility.QueryStateObject(typeof(TextEditor), typeId) as TextEditor;

        /// <summary>조합 중인 글까지 넣은 글.</summary>
        static string Live(string t)
        {
            var te = composing.Length > 0 ? Typer : null;
            return te == null ? t : Draw.Commit(t, composing, te.cursorIndex, te.selectIndex, -1);
        }

        /// <summary>
        /// 판의 글자 자리에서 바로 적음. 글 칸은 보이지 않게 두고(키 · 한글 조합만 받음) 글자는 표지판 그림이 그린 것을, 커서와 고른 자리는 여기서 그림.
        /// stops = 그림의 글자 끝 자리(판 단위), from + 자리 × u = 화면. null 이면 길 위의 판이라 글자도 여기서 그림.
        /// 초점을 잃으면 한 번 더 그려 조합 중이던 글을 받고 닫음.
        /// </summary>
        static void TypeIn(Sign s, Rect at, float[] stops, float from, float u, uint ground)
        {
            var d = Faces.Defs(s.Kind);
            string was = s.Text[focused], name = Focus + focused, seen = Live(was);
            float size = Mathf.Clamp(at.height * 0.85f, Ux.FontCaption, 64f), wide = stops == null ? Draw.TextWidth(seen, size, true) : 0f;
            if (stops == null)
            {
                float w = Mathf.Max(wide + Ux.Step12, Ux.Step24), h = Mathf.Max(at.height, Ux.LineCaption);
                at = new Rect(at.center.x - w * 0.5f, at.center.y - h * 0.5f, w, h);
            }
            float X(int i) => stops == null ? at.center.x - wide * 0.5f + Draw.TextWidth(seen.Substring(0, Mathf.Clamp(i, 0, seen.Length)), size, true) : from + stops[Mathf.Clamp(i, 0, stops.Length - 1)] * u;
            bool lost = !opening && GUIUtility.keyboardControl != typeId;
            var e = Event.current;
            var te = lost ? null : Typer;
            if (!lost && !opening && e.type == EventType.KeyDown)
            {
                // 키 하나가 키 번호와 글자로 두 번 옴: 번호에서만 움직이고 글자는 버림
                if (e.keyCode == KeyCode.Tab) After(e.shift ? -1 : 1);
                if (e.keyCode is KeyCode.Tab or KeyCode.Return or KeyCode.KeypadEnter) GUIUtility.keyboardControl = 0;
                if (e.keyCode is KeyCode.Tab or KeyCode.Return or KeyCode.KeypadEnter || e.character is '\t' or '\n') e.Use();
            }
            if (e.rawType == EventType.MouseUp) choosing = false;
            if (te != null && e.button == 0 && (e.type == EventType.MouseDown && Grown(at).Contains(Draw.Mouse) || e.type == EventType.MouseDrag && choosing))
            {
                // 보이지 않는 글 칸은 글자 크기가 달라, 누른 자리의 글자를 직접 찾음
                int i = 0;
                while (i < was.Length && (X(i) + X(i + 1)) * 0.5f < Draw.Mouse.x) i++;
                te.cursorIndex = i;
                if (e.type == EventType.MouseDown) te.selectIndex = i;
                if (e.type == EventType.MouseDown && e.clickCount > 1) te.SelectAll();
                choosing = true;
                e.Use();
            }
            // 단추가 먼저 쓴 누름에도 닫음(rawType): 그 단추가 일하기 전에 조합 중인 글을 받음
            else if (!lost && !opening && e.rawType == EventType.MouseDown) GUIUtility.keyboardControl = 0;
            // 조합 중인 글은 앞에 그린 자리와 같은 자리로 불러야 돌려받음(Draw.Field)
            if (!opening && GUIUtility.keyboardControl != typeId) at = box;
            box = at;
            Color ink = GUI.contentColor, caret = GUI.skin.settings.cursorColor, pick = GUI.skin.settings.selectionColor;
            GUI.contentColor = GUI.skin.settings.cursorColor = GUI.skin.settings.selectionColor = Color.clear;
            GUI.SetNextControlName(name);
            string now = Draw.Field(at, was, Ux.FontBody, Most(d[focused].Type));
            GUI.contentColor = ink;
            GUI.skin.settings.cursorColor = caret;
            GUI.skin.settings.selectionColor = pick;
            if (Draw.Repaint)
            {
                if (stops == null)
                {
                    Draw.Fill(Grown(at), SignModel.Seen(ground, ground));
                    Draw.Text(at, seen, size, Color.white, true, TextAnchor.MiddleCenter);
                }
                Draw.RoundOutline(Grown(at), Pal.Yellow, Ux.RadiusTag, 2f);
                if (te != null)
                {
                    int a = Mathf.Min(te.cursorIndex, te.selectIndex), b = Mathf.Max(te.cursorIndex, te.selectIndex), to = composing.Length > 0 ? a + composing.Length : te.cursorIndex;
                    if (was.Length == 0 && composing.Length == 0) to = 0; // 자리 글 앞
                    else if (b > a && composing.Length == 0) Draw.Fill(Rect.MinMaxRect(X(a), at.y, X(b), at.yMax), Draw.Alpha(Pal.Yellow, 0.35f));
                    if (Time.realtimeSinceStartup % 1f < 0.6f) Draw.Fill(new Rect(X(to) - 1f, at.y, 2f, at.height), Pal.Yellow);
                }
            }
            if (now != was) Write(s, focused, was, now);
            if (opening)
            {
                GUI.FocusControl(name);
                if (GUI.GetNameOfFocusedControl() != name || GUIUtility.keyboardControl == 0) return;
                typeId = GUIUtility.keyboardControl;
                opening = false;
            }
            else if (lost)
            {
                int then = next, face = nextFace;
                StopTyping();
                previewAt = 0f; // 일본형은 이제 일본어로
                if (then < 0) return;
                Start(then, face);
                onRoad = face < 0;
            }
        }

        static void Write(Sign s, int i, string was, string now)
        {
            var d = Faces.Defs(s.Kind);
            s.Text[i] = Clean(now);
            if (d[i].Type == Field.Text && i + 1 < d.Length && d[i + 1].Type == Field.Roman) s.Text[i + 1] = Reading.Follow(was, s.Text[i], s.Text[i + 1], Faces.Korean(s.Kind));
            // 번호만 적고 종류를 안 고르면 판에 안 그려짐: 자리 글로 보이던 종류로
            if (was.Length == 0 && i > 0 && d[i - 1].Type == Field.Route && s.Text[i - 1].Length == 0) s.Text[i - 1] = Usual(d[i - 1]);
            Links.Untie(s, i);
            Places.Untie(s, i);
            Numbers.Untie(s, i);
            Changed();
        }

        /// <summary>다음(앞) 글자로: 그림에 보이는 칸들을 차례로 돎.</summary>
        static void After(int step)
        {
            var all = new List<int>();
            var d = Faces.Defs(typeOf.Kind);
            for (int f = 0; f < faces.Length; f++)
                for (int i = 0; i < 32; i++)
                    foreach (var spots in faces[f].Spots)
                        if (spots.ContainsKey(i) && faces[f].Field(i) >= 0 && Typed(d[faces[f].Field(i)].Type) && !all.Exists(k => k % 100 == faces[f].Field(i))) all.Add(f * 100 + faces[f].Field(i));
            if (all.Count == 0) return;
            int at = all.FindIndex(k => k % 100 == focused), to = all[((at < 0 ? 0 : at + step) + all.Count) % all.Count];
            next = to % 100;
            nextFace = onRoad ? -1 : to / 100;
        }

        // ---------------- 설정 판의 표지판 그림

        /// <summary>번호만 적었을 때의 노선 종류.</summary>
        static string Usual(FieldDef d) => d.Default.Length > 0 ? d.Default : "n";

        static string Hint(FieldDef d, bool kor)
        {
            if (d.Type == Field.Number) return "0";
            if (d.Type == Field.Roman) return "Name";
            if (kor) return d.Name;
            return d.Name switch { "지명" => "地名", "도로 이름" or "노선 이름" => "道路名", "글" => "文字", _ => "名称" };
        }

        /// <summary>빈 칸에 자리 글을 넣은 사본. 문형은 차로를 고정해 크기가 길에 따라 흔들리지 않게.</summary>
        static Sign Filled(Sign s, int[] map, out int faint)
        {
            var d = Faces.Defs(s.Kind);
            bool kor = Faces.Korean(s.Kind);
            var made = s.Copy();
            faint = 0;
            for (int i = 0; i < d.Length; i++)
            {
                int to = map == null ? i : map[i];
                if (!Typed(d[i].Type) || s.Text[i].Length > 0 || to < 0 || !blanks && to != focused) continue;
                // 노선 이름은 번호를 E6 처럼 적은 줄에서만(나들목 번호 줄까지 노선 모양으로 바뀌지 않게)
                if (d[i].Name == "노선 이름" && !(made.Text[i - 1].Length > 0 && char.IsLetter(made.Text[i - 1][0])) || i > 0 && d[i - 1].Name == "노선 이름" && made.Text[i - 1].Length == 0) { if (to != focused) continue; }
                if (i > 0 && d[i - 1].Type == Field.Route && made.Text[i - 1].Length == 0) made.Text[i - 1] = Usual(d[i - 1]);
                made.Text[i] = Hint(d[i], kor);
                faint |= 1 << i;
            }
            for (int i = 0; i < d.Length && focused >= 0 && !onRoad; i++)
            {
                if ((map == null ? i : map[i]) != focused) continue;
                made.Raw = i;
                string live = Live(s.Text[i]);
                if (live.Length == 0) continue;
                made.Text[i] = live;
                faint &= ~(1 << i);
            }
            if (Faces.Gantry(s.Kind)) Widen(made);
            return made;
        }

        /// <summary>그림으로 보일 문형: 서 있는 길과 상관없이 표준 차로 폭으로.</summary>
        static void Widen(Sign s)
        {
            s.Lanes = Mathf.Clamp(s.Lanes == 0 ? 3 : s.Lanes, 2, 4);
            s.LaneR = s.Lanes * 1.8f;
            s.LaneL = -s.LaneR;
            s.PostR = s.LaneR + 1.9f;
            s.PostL = -s.PostR;
        }

        /// <summary>창에 그릴 판들.</summary>
        static SignModel.Panel[] Hung(Sign s) =>
            Faces.Gantry(s.Kind) ? Packed(SignModel.Arrange(s), !Faces.Korean(s.Kind)) : Faces.Twin(s.Kind) ? Packed(SignModel.Mast(s, float.MaxValue), false) : SignModel.Mast(s, float.MaxValue);

        /// <summary>자가 검사(문제 없으면 null): 빈 판에서도 모든 글 칸을 누를 수 있고, 커서 자리가 맞고, 판이 겹치지 않음.</summary>
        internal static string PlateCheck(Sign s)
        {
            if (Faces.Led(s.Kind) || Faces.Notice(s.Kind)) return null;
            var d = Faces.Defs(s.Kind);
            for (int i = 0; s.Kind == Kind.JpMiles && i < d.Length; i += 6) s.Text[i] = "E6";
            var of = Filled(s, null, out int faint);
            var all = Hung(of);
            int seen = 0;
            for (int i = 0; i < all.Length; i++)
            {
                for (int j = 0; j < i; j++)
                    if (Extent(all[i]).Overlaps(Extent(all[j]))) return $"판 {j} · {i} 겹침";
                var a = SignModel.Paint(all[i].Plate, Faces.Korean(s.Kind), 128, faint: faint);
                foreach (var spot in a.Spots)
                {
                    if (!Typed(d[spot.Key].Type)) continue;
                    seen |= 1 << spot.Key;
                    var x = a.Stops[spot.Key];
                    if (x.Length < of.Text[spot.Key].Length + 1) return "커서 자리 수 " + spot.Key;
                    for (int k = 1; k < x.Length; k++)
                        if (x[k] <= x[k - 1]) return "커서 차례 " + spot.Key;
                }
                a.Done();
            }
            // 기둥 한쪽에는 곧은 쪽 판이 없어 그 글은 문형 · 기둥 양쪽에서만 적음
            for (int i = 0; i < d.Length && !Faces.Pole(s.Kind); i++)
                if (Typed(d[i].Type) && (seen >> i & 1) == 0) return "누를 수 없는 칸 " + i;
            return null;
        }

        static void Rebuild(Sign s)
        {
            previewAt = Time.realtimeSinceStartup + 0.15f;
            var sites = OnSet ? Bundle.Shown(gate, japan, s) : null;
            int n = sites?.Length ?? 1;
            if (facesOf != s || faces.Length != n)
            {
                DropPreview();
                if (typeOf != s) StopTyping();
                facesOf = s;
                faces = new Face[n];
                for (int i = 0; i < n; i++) faces[i] = new Face();
            }
            for (int i = 0; i < n; i++)
            {
                var f = faces[i];
                f.Map = sites?[i].Map;
                f.Of = Filled(sites != null ? sites[i].Sign : s, f.Map, out f.Faint);
                f.All = Hung(f.Of);
                f.Stale = true;
            }
        }

        /// <summary>문형과 기둥 양쪽의 판들을 길 폭과 상관없이 붙여 놓음. between = 이름판을 두 판 사이 위에(일본 문형), 아니면 나가는 쪽 판 위에.</summary>
        static SignModel.Panel[] Packed(SignModel.Panel[] all, bool between)
        {
            const float Space = 0.15f;
            float low = all[0].Y, top = low;
            foreach (var p in all)
            {
                low = Mathf.Min(low, p.Y);
                if (p.Y <= low) top = Mathf.Max(top, p.Y + p.Plate.Tall(p.Width));
            }
            int a = -1, b = -1, tag = -1;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].Y > low + 0.01f) tag = i;
                else if (a < 0) a = i;
                else b = i;
            }
            if (b < 0) return all;
            if (all[a].X > all[b].X)
            {
                int t = a;
                a = b;
                b = t;
            }
            bool mid = tag >= 0 && between;
            float was = all[0].X, room = mid ? all[tag].Width + Space * 2f : Space;
            all[a].X = -(room + all[a].Width) * 0.5f;
            all[b].X = (room + all[b].Width) * 0.5f;
            if (mid)
            {
                all[tag].X = 0f;
                all[tag].Y = top - all[tag].Plate.Tall(all[tag].Width);
            }
            else if (tag >= 0) all[tag].X += all[0].X - was; // 첫 판이 나가는 쪽
            return all;
        }

        static Rect Bounds(Face f)
        {
            Rect m = Extent(f.All[0]);
            foreach (var p in f.All)
            {
                var q = Extent(p);
                m = Rect.MinMaxRect(Mathf.Min(m.x, q.x), Mathf.Min(m.y, q.y), Mathf.Max(m.xMax, q.xMax), Mathf.Max(m.yMax, q.yMax));
            }
            return m;
        }

        /// <summary>창 가운데에 안내판을 그림. 세트는 판마다 이름을 달아 같은 높이로 나란히.</summary>
        static void Plates(Sign s, Rect area)
        {
            string now = focused >= 0 && !opening ? Input.compositionString : "";
            if (now != composing)
            {
                composing = now;
                previewAt = 0f;
            }
            // 그릴 때마다 판과 열쇠 글을 새로 만들지 않게 0.15초에 한 번만 다시 봄
            if (facesOf != s || faces.Length == 0 || Draw.Repaint && Time.realtimeSinceStartup > previewAt) Rebuild(s);
            float sum = 0f, caption = OnSet ? Ux.Step8 + Ux.LineCaption : 0f;
            foreach (var f in faces)
            {
                var m = Bounds(f);
                sum += m.width / m.height;
            }
            float h = Mathf.Min(area.height - caption, (area.width - Ux.Step16 * (faces.Length - 1)) / sum), x = area.center.x - (h * sum + Ux.Step16 * (faces.Length - 1)) * 0.5f, y = Mathf.Round(area.center.y - (h + caption) * 0.5f);
            for (int i = 0; i < faces.Length; i++)
            {
                var m = Bounds(faces[i]);
                var r = new Rect(Mathf.Round(x), y, h * m.width / m.height, h);
                x += r.width + Ux.Step16;
                if (OnSet && Draw.Repaint) Draw.TextFit(new Rect(r.x, r.yMax + Ux.Step8, r.width, Ux.LineCaption), SetNames[FormAt][i], Ux.FontCaption, Pal.InkTxt, false, TextAnchor.MiddleCenter);
                Board(s, faces[i], i, r, m);
            }
        }

        static readonly string[][] SetNames = { new[] { "출구 예고 · 출구점" }, new[] { "갈림목" }, new[] { "방향 예고", "진입부", "갈림목" }, new[] { "입구", "갈림목" } };

        /// <summary>안내판 하나를 그리고, 누른 글자를 바로 적게 함.</summary>
        static void Board(Sign s, Face f, int at, Rect area, Rect m)
        {
            float k = area.height / m.height;
            if (Draw.Repaint && f.Stale) Repreview(f, k);
            int hot = -1;
            Rect hotAt = default, typeAt = default;
            float[] stops = null;
            float typeX = 0f, typeU = 1f;
            float near = Ux.Step16;
            bool over = Draw.Hover(area), typing = focused >= 0 && !onRoad && typeFace == at && typeOf == s, found = false;
            for (int i = 0; i < f.Pics.Length && i < f.All.Length; i++)
            {
                if (f.Pics[i] == null) continue;
                var q = Extent(f.All[i]);
                var r = new Rect(area.x + (q.x - m.x) * k, area.y + (m.yMax - q.yMax) * k, q.width * k, q.height * k);
                if (Draw.Repaint) Draw.Image(r, f.Pics[i], 1f, ScaleMode.StretchToFill);
                float u = r.width / f.All[i].Plate.W;
                foreach (var spot in f.Spots[i])
                {
                    int field = f.Field(spot.Key);
                    if (field < 0) continue;
                    var h = spot.Value;
                    var c = Rect.MinMaxRect(r.x + h[0] * u, r.y + h[1] * u, r.x + h[2] * u, r.y + h[3] * u);
                    if (typing && field == focused)
                    {
                        typeAt = c;
                        typeX = r.x;
                        typeU = u;
                        stops = f.Stops[i].TryGetValue(spot.Key, out var t) ? t : null;
                        found = true;
                        continue;
                    }
                    if (Draw.Repaint && field == focused) Draw.RoundOutline(Grown(c), Pal.Yellow, Ux.RadiusTag, 2f);
                    if (!over || !Typed(Faces.Defs(s.Kind)[field].Type)) continue;
                    float far = Vector2.Distance(Draw.Mouse, new Vector2(Mathf.Clamp(Draw.Mouse.x, c.x, c.xMax), Mathf.Clamp(Draw.Mouse.y, c.y, c.yMax)));
                    if (far >= near) continue;
                    near = far;
                    hot = field;
                    hotAt = c;
                }
            }
            // 글을 지워 자리가 잠깐 없어져도 열린 칸은 그 자리에
            if (typing && (found || !opening)) TypeIn(s, found ? typeAt : box, stops ?? noStops, found ? typeX : box.x, typeU, 0);
            if (typing && box.Contains(Draw.Mouse)) hot = -1;
            if (hot >= 0 && Draw.Repaint) Draw.RoundOutline(Grown(hotAt), Color.white, Ux.RadiusTag, 2f);
            if (Draw.Button(area) && hot >= 0) Edit(hot, at, false);
        }

        static readonly float[] noStops = { 0f };

        static Rect Grown(Rect r) => Rect.MinMaxRect(r.x - Ux.Step4, r.y - 2f, r.xMax + Ux.Step4, r.yMax + 2f);

        /// <summary>글이나 크기가 달라졌으면 그림을 다시 그림.</summary>
        static void Repreview(Face f, float k)
        {
            f.Stale = false;
            var s = f.Of;
            string key = (int)s.Kind + (s.Blue ? "b" : "g") + (s.Left ? "l" : "r") + (s.ExitLeft ? "l" : "r") + (s.Etc ? "e" : "") + (int)s.Off + "o" + s.Raw + "f" + f.Faint + s.DistanceText + "\n" + string.Join("\n", s.Text) + "\n" + Mathf.RoundToInt(f.All[0].Width * k * Draw.S);
            foreach (var t in s.To) key += "\n" + t.Distance;
            if (key == f.Key) return;
            Wipe(f);
            f.Key = key;
            f.Pics = new Texture2D[f.All.Length];
            f.Spots = new Dictionary<int, float[]>[f.All.Length];
            f.Stops = new Dictionary<int, float[]>[f.All.Length];
            for (int i = 0; i < f.All.Length; i++)
            {
                var a = SignModel.Paint(f.All[i].Plate, Faces.Korean(s.Kind), Mathf.RoundToInt(f.All[i].Width * k * Draw.S), faint: f.Faint);
                f.Spots[i] = a.Spots;
                f.Stops[i] = a.Stops;
                f.Pics[i] = SignModel.Picture(a);
            }
        }

        /// <summary>판이 차지하는 자리(m, 위가 +).</summary>
        static Rect Extent(SignModel.Panel p) => new(p.X - p.Width * 0.5f, p.Y, p.Width, p.Plate.Tall(p.Width));

        static void Wipe(Face f)
        {
            foreach (var t in f.Pics)
                if (t != null) UnityEngine.Object.Destroy(t);
        }

        static void DropPreview()
        {
            foreach (var f in faces) Wipe(f);
            faces = new Face[0];
            facesOf = null;
        }

        // ---------------- 길 위의 판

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

        /// <summary>길 위의 판에서 고치는 곳을 짚거나, 그 판을 눌러 고치는 중이면 글 칸을 그림.</summary>
        static void Spots()
        {
            if (focused < 0) return;
            var s = Current;
            var cam = Camera.main;
            if (cam == null || s == null || typeOf != s)
            {
                StopTyping();
                return;
            }
            if (onRoad)
            {
                if (Find(cam, s, focused, out var r, out _, out uint ground)) TypeIn(s, r, null, 0f, 1f, roadGround = ground);
                else if (!opening) TypeIn(s, box, null, 0f, 1f, roadGround); // 다시 그리는 동안이나 글을 지운 동안은 있던 자리에
                else
                {
                    // 길 위의 판에 아직 글자가 없는 칸은 설정 판의 그림에서
                    onRoad = false;
                    typeFace = 0;
                }
                return;
            }
            if (!Draw.Repaint) return;
            if (!OnSet)
            {
                if ((pane == Pane.List || tool.Placed) && Find(cam, s, focused, out var r, out float top, out _)) Here(r, top);
                return;
            }
            // 한 벌은 이 글이 들어가는 판마다
            foreach (var site in sites)
                for (int i = 0; site.Sign != null && !off[FormAt, site.No] && i < site.Map.Length; i++)
                    if (site.Map[i] == focused && Find(cam, site.Sign, i, out var r, out float top, out _)) Here(r, top);
        }

        /// <summary>안내판을 끌지 않고 누름: 누른 자리에 글자가 있으면 거기서 바로 고침.</summary>
        static void Touch(Camera cam, Sign s)
        {
            var mouse = Point(Input.mousePosition);
            var d = Faces.Defs(s.Kind);
            for (int i = 0; i < d.Length; i++)
                if (Typed(d[i].Type) && !Faces.Led(s.Kind) && Find(cam, s, i, out var r, out _, out _) && Grown(r).Contains(mouse))
                {
                    Edit(i, -1, true);
                    return;
                }
        }

        /// <summary>길 위의 판에서 이 칸의 글자가 화면에 보이는 자리. 판이 안 보이거나 뒤를 보면 false.</summary>
        static bool Find(Camera cam, Sign s, int field, out Rect r, out float top, out uint ground)
        {
            ground = 0;
            r = default;
            top = float.MaxValue;
            if (s?.Model == null || !s.Model.Ready) return false;
            var turn = Quaternion.Euler(0f, s.Face, 0f);
            if (Vector3.Dot(cam.transform.forward, turn * Vector3.forward) <= 0f) return false;
            var foot = s.Spot;
            foreach (var p in s.Model.Panels)
            {
                if (!p.Spots.TryGetValue(field, out var q)) continue;
                float k = p.Width / p.Plate.W, tall = p.Plate.Tall(p.Width);
                Vector2 lo = Vector2.one * float.MaxValue, hi = Vector2.one * float.MinValue;
                Vector3 On(float x, float y) => cam.WorldToScreenPoint(foot + turn * new Vector3(p.X - p.Width * 0.5f + x * k, p.Y + tall - y * k, p.Z));
                for (int i = 0; i < 4; i++)
                {
                    var v = On(q[i % 2 == 0 ? 0 : 2], q[i < 2 ? 1 : 3]);
                    if (v.z <= 0f) return false;
                    var g = Point(v);
                    lo = Vector2.Min(lo, g);
                    hi = Vector2.Max(hi, g);
                    top = Mathf.Min(top, Point(On(i % 2 == 0 ? 0f : p.Plate.W, 0f)).y);
                }
                r = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
                ground = p.Plate.Ground;
                return true;
            }
            return false;
        }
    }
}
