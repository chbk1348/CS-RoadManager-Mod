using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Fixtures;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>시설물 화면(같은 캔버스의 '도로 시설물 선 긋기'): 시작과 끝을 누르면 길을 따라 한 번에 섬. 놓은 것은 눌러서 고치고 지움.</summary>
    internal static partial class Editor
    {
        const string IcFixture = "M3 8h18v3H3zM3 13h18v3H3zM6 8V5M6 20v-4M12 20v-4M18 20v-4M12 8V5M18 8V5";

        /// <summary>종류 칸의 그림: 두 줄 보와 기둥 · 분리대 단면과 방지판 · 아래만 막힌 판과 기둥 · 울타리.</summary>
        static readonly string[] fixPictures = { "M1 8h22v3H1zM1 12h22v3H1zM5 15v5M12 15v5M19 15v5", "M5 21l3-3l2-9h4l2 9l3 3zM11 9V2h2v7", "M3 3v18M12 3v18M21 3v18M3 4h18M3 13h18M3 17h18M3 20h18", "M4 21V8l2-3l2 3v13zM10 21V8l2-3l2 3v13zM16 21V8l2-3l2 3v13zM2 11h2M8 11h2M14 11h2M20 11h2M2 17h2M8 17h2M14 17h2M20 17h2" };
        static readonly string[] FixNames = { "가드레일", "중앙분리대", "방음벽", "울타리 에셋" }, Along = { "가장자리", "가운데" }, Boards = { "투명판", "금속판" }, Heights = { "2m", "3m", "5m" };
        static readonly byte[] heights = { 2, 3, 5 };

        /// <summary>새로 그을 것의 모양 · 끝선에서 떨어진 거리(울타리 에셋만 고침, 0.1m 단위).</summary>
        static readonly Fixture fixDraft = new();
        static int fixGap = 4;
        static Tracer trace;
        static Fixture fixPick, fixHover;
        static ushort fixSeg;
        static Vector3 fixAt, fixSolved;
        static float fixTime;
        static bool fixAimed, fixStale;

        internal static bool OnFixture => Open && pane == Pane.Fixture;

        static void LeaveFixture()
        {
            trace = null;
            fixPick = fixHover = null;
            fixAimed = false;
            fixFound = null;
            found.Clear();
        }

        /// <summary>도구에서 프레임마다. ray 가 놓은 시설물을 스치면 그것을 짚음.</summary>
        internal static void AimFixture(ushort seg, Vector3 hit, Ray ray, bool click)
        {
            if (trace != null && !trace.Alive) trace = null;
            fixHover = trace == null ? FixUnder(ray, hit) : null;
            fixAimed = fixHover == null && seg != 0 && Route.Ways(seg) != 0;
            if (fixAimed)
            {
                fixAt = Singleton<NetManager>.instance.m_segments.m_buffer[seg].GetClosestPosition(hit);
                fixSeg = seg;
            }
            if (trace != null)
            {
                trace.Tick();
                // 긴 길은 다시 구하는 데 시간이 걸려 커서를 옮겼을 때만, 많아야 0.2초에 한 번
                bool due = fixStale || Vector3.Distance(fixSolved, fixAt) > 1f || trace.Why == "길을 찾는 중이에요";
                if (fixAimed && (click || due && Time.realtimeSinceStartup > fixTime + 0.2f)) Solve(seg);
            }
            if (!click) return;
            if (fixHover != null)
            {
                fixPick = fixHover;
                return;
            }
            if (!fixAimed)
            {
                Toast.Show(seg == 0 ? "길에서 멀어요" : "차가 다니지 않는 길이에요", ToastKind.Info);
                return;
            }
            if (fixDraft.Kind == FixKind.Asset && PrefabCollection<NetInfo>.FindLoaded(fixDraft.Asset) == null)
            {
                Toast.Show("왼쪽 목록에서 에셋을 먼저 고르세요", ToastKind.Info);
                return;
            }
            if (trace == null)
            {
                fixPick = null;
                trace = new Tracer(seg, hit);
                fixSolved = fixAt;
                fixStale = false;
                return;
            }
            if (trace.Why != null)
            {
                Toast.Show(trace.Why, ToastKind.Info);
                return;
            }
            string cannot = fixDraft.Kind == FixKind.Asset ? Walls.Why(PrefabCollection<NetInfo>.FindLoaded(fixDraft.Asset), trace.Runs) : null;
            if (cannot != null)
            {
                Toast.Show(cannot, ToastKind.Info);
                return;
            }
            var made = new Fixture { Kind = fixDraft.Kind, Japan = japan, Glare = fixDraft.Glare, Metal = fixDraft.Metal, Height = fixDraft.Height, Right = trace.Right, Asset = fixDraft.Asset, Centre = fixDraft.Centre, Flip = fixDraft.Flip, Runs = trace.Runs };
            trace = null;
            FixtureSave.All = new List<Fixture>(FixtureSave.All) { made }.ToArray();
            if (made.Kind == FixKind.Asset) Walls.Put(made);
            Toast.Show(FixNames[(int)made.Kind] + " " + Far(made.Length) + "를 세웠어요", ToastKind.Success, "되돌리기", null, () => TakeFixture(made));
        }

        static void Solve(ushort seg)
        {
            var k = fixDraft.Kind;
            trace.To(seg, fixAt, k == FixKind.Median || k == FixKind.Asset && fixDraft.Centre, k == FixKind.Asset ? fixGap * 0.1f : k == FixKind.Wall ? 0.8f : 0.4f, k != FixKind.Asset);
            fixSolved = fixAt;
            fixStale = false;
            fixTime = Time.realtimeSinceStartup;
        }

        /// <summary>시선이 스치는 시설물(가까운 것).</summary>
        static Fixture FixUnder(Ray ray, Vector3 hit)
        {
            Fixture best = null;
            float min = 1.2f, reach = Vector3.Distance(ray.origin, hit) + 40f;
            foreach (var f in FixtureSave.All)
            {
                float high = f.Kind == FixKind.Wall ? f.Height * 0.5f : 0.5f;
                foreach (var r in f.Runs)
                    for (int i = 0; i + 1 < r.Length; i++)
                    {
                        // 4m 칸의 가운데 높이에서 시선까지. 칸 길이의 반은 봐줌
                        Vector3 a = r[i] - ray.origin, d = r[i + 1] - r[i];
                        a.y += high;
                        float t = Vector3.Dot(a + d * 0.5f, ray.direction);
                        Vector3 p = ray.direction * t - a;
                        float k = Mathf.Clamp01(Vector3.Dot(p, d) / d.sqrMagnitude), off = (p - d * k).magnitude - (f.Kind == FixKind.Wall ? high * 0.6f : 0f);
                        // 멀리 떨어진 곳은 그만큼 건너뜀(점 사이가 5m 를 안 넘음)
                        if (off > 11f) i += (int)((off - 6f) / 5f);
                        if (t < 0f || t > reach || off >= min) continue;
                        min = off;
                        best = f;
                    }
            }
            return best;
        }

        static int TakeFixture(Fixture f)
        {
            var all = new List<Fixture>(FixtureSave.All);
            int at = all.IndexOf(f);
            all.Remove(f);
            FixtureSave.All = all.ToArray();
            Fences.Free(f);
            if (f.Kind == FixKind.Asset) Walls.Take(f);
            if (fixPick == f) fixPick = null;
            return at;
        }

        static void RemoveFixture(Fixture f)
        {
            int at = TakeFixture(f);
            Toast.Show(FixNames[(int)f.Kind] + (f.Kind == FixKind.Median ? "를" : "을") + " 지웠어요", ToastKind.Info, "되돌리기", null, () =>
            {
                var back = new List<Fixture>(FixtureSave.All);
                back.Insert(Mathf.Clamp(at, 0, back.Count), f);
                FixtureSave.All = back.ToArray();
                if (f.Kind == FixKind.Asset) Walls.Put(f);
            });
        }

        /// <summary>오른쪽 클릭 · Esc: 긋기 그만두기 → 고른 것 풀기.</summary>
        static bool FixtureBack()
        {
            if (!OnFixture || trace == null && fixPick == null) return false;
            if (trace != null) trace = null;
            else fixPick = null;
            return true;
        }

        // ---------------- 지도

        static readonly List<Vector3> thin = new();

        internal static void FixtureOverlay(RenderManager.CameraInfo cam)
        {
            float w = MapStroke.Width(0.5f, 12f);
            var s = fixHover ?? fixPick;
            if (s != null) Strokes(cam, s.Runs, w);
            if (trace != null)
            {
                Strokes(cam, trace.Runs, w);
                CSModernUX.Marks.Disc(cam, Pal.MapHandle, trace.Runs.Length > 0 ? trace.Runs[0][0] : trace.Mid, CSModernUX.Marks.Tier.M);
                if (trace.Runs.Length > 0)
                {
                    var last = trace.Runs[trace.Runs.Length - 1];
                    CSModernUX.Marks.Disc(cam, Pal.MapArea, last[last.Length - 1], CSModernUX.Marks.Tier.M);
                }
            }
            else if (fixAimed) CSModernUX.Marks.Ring(cam, Pal.MapArea, fixAt, CSModernUX.Marks.Tier.L);
        }

        /// <summary>토막마다 한 줄(점을 솎아 그리는 수를 줄임).</summary>
        static void Strokes(RenderManager.CameraInfo cam, Vector3[][] runs, float w)
        {
            int all = 0;
            foreach (var r in runs) all += r.Length;
            int each = Mathf.Max(2, all / 150);
            foreach (var r in runs)
            {
                thin.Clear();
                for (int i = 0; i < r.Length - 1; i += each) thin.Add(r[i]);
                thin.Add(r[r.Length - 1]);
                MapStroke.Outline(cam, thin, thin.Count, false, Pal.MapArea, w, true);
            }
        }

        static void FixtureLabel()
        {
            if (!Draw.Repaint || trace == null || trace.Runs.Length == 0) return;
            var last = trace.Runs[trace.Runs.Length - 1];
            MapLabel.Put(Camera.main, last[last.Length - 1], FixNames[(int)fixDraft.Kind], Far(trace.Length));
        }

        // ---------------- 판

        static void FixtureBody(float w)
        {
            var f = fixPick ?? fixDraft;
            bool placed = fixPick != null, jp = placed ? f.Japan : japan;
            Note(w, placed ? "고치면 길 위의 시설물이 바로 바뀌어요." : trace == null ? "시작과 끝을 누르면 길을 따라 이어져요." : "끝을 누르면 세워요.");
            if (!placed)
            {
                float each = (w - Ux.Step4 * 3f) / 4f;
                for (int i = 0; i < 4; i++)
                {
                    var r = new Rect(Pad + i * (each + Ux.Step4), fy, each, 88f);
                    bool on = (int)f.Kind == i;
                    int n = i;
                    if (!Tile.In(r, on, true, null, () => Picture(r, n, on)) || on) continue;
                    f.Kind = (FixKind)i;
                    fixStale = true;
                }
                fy += 88f + Ux.Step16;
            }
            if (f.Kind is FixKind.Rail or FixKind.Median)
            {
                Segmented.In(new Rect(Pad, fy, w, FieldH), Countries, jp ? 1 : 0, out int c, true);
                if (c >= 0 && c == 1 != jp)
                {
                    if (placed) f.Japan = c == 1;
                    else japan = c == 1;
                    Reshape(f);
                }
                fy += FieldH + Ux.Step16;
            }
            if (f.Kind == FixKind.Median && SwitchRow(w, "눈부심 방지판", f.Glare))
            {
                f.Glare = !f.Glare;
                Reshape(f);
            }
            if (f.Kind == FixKind.Median && !jp) Small(w, f.Glare ? "높이 81cm에 방지판을 얹어요." : "방지판 없이 127cm로 높인 형이에요.");
            if (f.Kind == FixKind.Wall)
            {
                Segmented.In(Labelled("판", w), Boards, f.Metal ? 1 : 0, out int m, true);
                if (m >= 0 && m == 1 != f.Metal)
                {
                    f.Metal = m == 1;
                    Reshape(f);
                }
                Segmented.In(Labelled("높이", w), Heights, System.Array.IndexOf(heights, f.Height), out int h, true);
                if (h >= 0 && heights[h] != f.Height)
                {
                    f.Height = heights[h];
                    Reshape(f);
                }
            }
            if (f.Kind == FixKind.Asset) AssetForm(f, w, placed);
            Line(w);
            if (placed)
            {
                Measured(w, "길이", Far(f.Length));
                Measured(w, "끊기는 곳", f.Runs.Length > 1 ? f.Runs.Length - 1 + "곳" : "없음");
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "지우기", Tone.Danger, default, default, IcDel)) RemoveFixture(f);
                fy += Ux.BtnH;
                if (f.Kind == FixKind.Asset) AssetList(f, w, true);
                return;
            }
            if (trace != null)
            {
                Measured(w, "자리", trace.Why == null ? trace.Place : trace.Why);
                Measured(w, "길이", trace.Length > 0f ? Far(trace.Length) : "-");
                Measured(w, "끊기는 곳", trace.Cuts > 0 ? trace.Cuts + "곳" : "없음");
            }
            Small(w, f.Kind == FixKind.Median || f.Kind == FixKind.Asset && f.Centre ? "상행과 하행 사이 가운데에 서요. 교차로와 갈림길에서는 저절로 끊겨요." : "누른 쪽 가장자리에 서요. 교차로와 갈림길에서는 저절로 끊겨요. 놓은 것을 누르면 고칠 수 있어요.");
            if (f.Kind == FixKind.Asset) AssetList(f, w, false);
        }

        // ---------------- 울타리 에셋

        static string fixFind = "", fixFound;
        static readonly List<Walls.Asset> found = new();

        static void AssetForm(Fixture f, float w, bool placed)
        {
            if (!placed)
            {
                Segmented.In(Labelled("자리", w), Along, f.Centre ? 1 : 0, out int c, true);
                if (c >= 0 && c == 1 != f.Centre)
                {
                    f.Centre = c == 1;
                    fixStale = true;
                }
                if (!f.Centre)
                    Stepper.In(Labelled("떨어짐", w), (fixGap * 0.1f).ToString("0.0") + "m", () => Shift(-1), () => Shift(1), "길 쪽으로", "길 바깥으로", canMinus: fixGap > -30, canPlus: fixGap < 100);
            }
            if (!SwitchRow(w, "앞뒤 뒤집기", f.Flip)) return;
            f.Flip = !f.Flip;
            if (placed) Walls.Again(f, f.Asset);
        }

        static void Shift(int by)
        {
            fixGap += by;
            fixStale = true;
        }

        /// <summary>설치된 울타리 · 벽 네트워크. 놓은 것을 고치는 중이면 고르는 대로 바꿔 놓음.</summary>
        static void AssetList(Fixture f, float w, bool placed)
        {
            Line(w);
            fixFind = Textfield.In(new Rect(Pad, fy, w, FieldH), fixFind, 40, "에셋 이름 찾기", Icons.Search, name: "rmFixFind", font: Ux.FontBody, clearable: true);
            fy += FieldH + Ux.Step12;
            if (fixFound != fixFind)
            {
                fixFound = fixFind;
                found.Clear();
                foreach (var p in Walls.All)
                    if (p.Title.IndexOf(fixFind.Trim(), System.StringComparison.OrdinalIgnoreCase) >= 0) found.Add(p);
            }
            Small(w, found.Count > 0 ? "울타리 · 벽 네트워크 " + found.Count + "개" : Walls.All.Length == 0 ? "설치된 울타리 네트워크 에셋이 없어요." : "찾는 에셋이 없어요.");
            const float Shot = Ux.Step40;
            foreach (var one in found)
            {
                var p = one.Info;
                var r = new Rect(Pad - Gap, fy, w + Gap * 2f, Shot + Gap * 2f);
                fy += r.height;
                bool on = f.Asset == p.name;
                if (Draw.Repaint)
                {
                    if (on) Draw.Round(r, Look.PastelFill, Ux.RadiusCtrl);
                    else if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                    Thumb(new Rect(Pad, r.y + Gap, Shot, Shot), p);
                    float x = Pad + Shot + Ux.Step12;
                    Draw.TextFit(new Rect(x, r.y, r.xMax - Gap - x, r.height), one.Title, Ux.FontBody, on ? Look.PastelInk : Pal.InkTxt, on);
                }
                if (!Draw.Button(r) || on) continue;
                string cannot = placed ? Walls.Why(p, f.Runs) : null;
                if (cannot != null)
                {
                    Toast.Show(cannot, ToastKind.Info);
                    continue;
                }
                string was = f.Asset;
                f.Asset = p.name;
                if (placed) Walls.Again(f, was);
            }
        }

        /// <summary>에셋 그림(게임 · 창작마당 그림판의 그 칸). 없으면 빈 칸.</summary>
        static void Thumb(Rect r, PrefabInfo p)
        {
            Draw.Round(r, Look.Tone0, Ux.RadiusCtrl);
            var tex = p.m_Atlas?.texture;
            var sprite = tex == null || string.IsNullOrEmpty(p.m_Thumbnail) ? null : p.m_Atlas[p.m_Thumbnail];
            if (sprite == null) return;
            var uv = sprite.region;
            float sw = uv.width * tex.width, sh = uv.height * tex.height, k = Mathf.Min(r.width / sw, r.height / sh);
            var old = GUI.color;
            var tint = Color.white;
            tint.a = old.a * Draw.Opacity;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(Draw.ToScreen(new Rect(r.center.x - sw * k * 0.5f, r.center.y - sh * k * 0.5f, sw * k, sh * k)), tex, uv);
            GUI.color = old;
        }

        static void Picture(Rect r, int kind, bool on)
        {
            if (!Draw.Repaint) return;
            const float Size = 44f;
            Draw.Icon(fixPictures[kind], new Rect(Mathf.Round(r.center.x - Size * 0.5f), r.y + Ux.Step8, Size, Size), Tile.Ink(on), 24f, 1.2f);
            Draw.Text(new Rect(r.x, r.yMax - Ux.Step8 - Ux.LineCaption, r.width, Ux.LineCaption), FixNames[kind], Ux.FontCaption, Tile.Ink(on), on, TextAnchor.MiddleCenter);
        }

        static void Reshape(Fixture f)
        {
            if (f != fixDraft) Fences.Free(f);
        }
    }
}
