using System;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>분기점 · 나들목 화면: 저절로 찾은 곳의 목록, 번호와 이름 적기, 종류 고치기, 직접 찍기.</summary>
    internal static partial class Editor
    {
        const string IcPlace = "M12 21V11M12 11L6 5M12 11l6-6M6 9V5h4M14 5h4v4";

        static readonly string[] PlaceNames = { "분기점(JCT)", "나들목(IC)", "휴게소(SA)", "주차 구역(PA)", "요금소", "아님(숨김)" };

        /// <summary>고치는 중인 곳 · 지도에서 새로 찍는 중.</summary>
        static Place place;
        static bool adding, placeAimed;
        static Vector3 placeAt;
        static readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Rect, Place>> placeHits = new();

        internal static bool OnPlaces => Open && pane == Pane.Places;
        internal static bool AddingPlace => adding;

        /// <summary>지도 위 분기점 · 나들목 · 휴게소 오버레이를 직접 클릭해 선택(숨김 · 상/하행 별도 라벨 · 레이캐스트 빗나감 포함).</summary>
        internal static bool ClickPlaceOverlay()
        {
            var p = Input.mousePosition;
            var m = new Vector2(p.x, Screen.height - p.y) / Draw.S;
            for (int i = placeHits.Count - 1; i >= 0; i--)
            {
                if (!placeHits[i].Key.Contains(m)) continue;
                place = placeHits[i].Value;
                GUIUtility.keyboardControl = 0;
                return true;
            }
            return false;
        }

        static void ShiftPlaceMark(int delta)
        {
            Setting.Current.PlaceMarkSize = Mathf.Clamp(Setting.Current.PlaceMarkSize + delta, 70, 140);
            Setting.Save();
        }

        static void LeavePlaces()
        {
            place = null;
            adding = false;
            placeHits.Clear();
        }

        static bool PlaceBack()
        {
            if (!OnPlaces || !adding && place == null) return false;
            if (adding) adding = false;
            else place = null;
            GUIUtility.keyboardControl = 0;
            return true;
        }

        static int Placed()
        {
            int n = 0;
            foreach (var p in Places.All)
                if (p.Kind != PlaceKind.Not) n++;
            return n;
        }

        internal static void PlaceOverlay(RenderManager.CameraInfo cam)
        {
            if (adding && placeAimed) CSModernUX.Marks.Ring(cam, Pal.MapArea, placeAt, CSModernUX.Marks.Tier.L);
        }

        /// <summary>도구에서 프레임마다: 찍는 중이면 그 길에 새로 두고, 아니면 가까운 곳을 고름.</summary>
        internal static void AimPlace(ushort seg, Vector3 hit, bool click)
        {
            placeAimed = adding && seg != 0;
            placeAt = hit;
            if (!click) return;
            GUIUtility.keyboardControl = 0;
            if (!adding)
            {
                place = Places.Near(hit, 500f, lost: true) ?? place;
                return;
            }
            if (seg == 0)
            {
                Toast.Show("길에서 멀어요", ToastKind.Info);
                return;
            }
            adding = false;
            var made = new Place { Id = Places.Next++, Kind = PlaceKind.Ic, Judged = PlaceKind.Ic, Fixed = true, Added = true, At = hit };
            Swap(all => all.Add(made));
            place = made;
        }

        static void Swap(Action<System.Collections.Generic.List<Place>> change)
        {
            var all = new System.Collections.Generic.List<Place>(Places.All);
            change(all);
            Places.All = all.ToArray();
        }

        static void PlaceLabels()
        {
            var cam = Camera.main;
            if (!Draw.Repaint || cam == null) return;
            placeHits.Clear();
            foreach (var p in Places.All)
            {
                if (p.Kind == PlaceKind.Not && p != place) continue;
                for (int i = 0; i < p.Spots; i++)
                {
                    if (!p.Spot(i, out var at, out byte way)) continue;
                    var s = cam.WorldToScreenPoint(at);
                    if (s.z <= 0f) continue;
                    var t = p.Label(Setting.Current.Korean, way);
                    var r = PlaceRect(s, t);
                    if (OnPlaces && !adding) placeHits.Add(new System.Collections.Generic.KeyValuePair<Rect, Place>(r, p));
                    PaintPlace(r, t, p.Kind == PlaceKind.Not, p == place || (OnPlaces && !adding && Draw.Hover(r)));
                }
            }
        }

        /// <summary>지도 앱의 고속도로 표지처럼: 작은 녹색 네모에 흰 굵은 글 두 줄, 자리 한가운데에.</summary>
        static readonly Color PlaceGreen = Color.Lerp(Pal.Grass, Pal.RoadSignGreen, 0.25f);

        static float PlaceScale => Mathf.Clamp(Setting.Current.PlaceMarkSize, 70, 140) / 100f;
        static int PlaceFont => Mathf.Max(8, Mathf.RoundToInt(Ux.FontCaption * PlaceScale));
        static float PlaceLineH => Mathf.Round(PlaceLine * PlaceScale);

        static Rect PlaceRect(Vector3 screen, string[] text)
        {
            int font = PlaceFont;
            float lineH = PlaceLineH, padX = Gap * 1.5f * PlaceScale, padY = Gap * 0.5f * PlaceScale;
            float w = 0f;
            foreach (string t in text) w = Mathf.Max(w, Draw.TextWidth(t, font, true));
            w = Mathf.Ceil(w) + padX;
            float h = text.Length * lineH + padY;
            return new Rect(Mathf.Round(screen.x / Draw.S - w * 0.5f), Mathf.Round((Screen.height - screen.y) / Draw.S - h * 0.5f), w, h);
        }

        const float PlaceLine = 15f;

        static void PaintPlace(Rect r, string[] text, bool hidden, bool hot)
        {
            int font = PlaceFont;
            float lineH = PlaceLineH, top = Gap * 0.25f * PlaceScale;
            if (hot) Draw.Round(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), Pal.RoadSignInk, Ux.RadiusTag);
            Draw.Fill(r, hidden ? Pal.TagIntercity : PlaceGreen);
            for (int i = 0; i < text.Length; i++) Draw.Text(new Rect(r.x, r.y + top + lineH * i, r.width, lineH), text[i], font, Pal.RoadSignInk, true, TextAnchor.MiddleCenter);
        }

        /// <summary>평소 지도의 분기점 · 나들목 · 휴게소 이름표. 가까운 것이 겹치면 그 차례로 먼저.</summary>
        static void PlaceMarks()
        {
            var cam = Camera.main;
            if (!Draw.Repaint || cam == null) return;
            for (var kind = PlaceKind.Jct; kind <= PlaceKind.Pa; kind++)
                foreach (var p in Places.All)
                {
                    if (p.Kind != kind || p.Lost) continue;
                    for (int i = 0; i < p.Spots; i++)
                    {
                        if (!p.Spot(i, out var at, out byte way)) continue;
                        var s = cam.WorldToScreenPoint(at);
                        if (s.z <= 0f || !Open && Draw.IsOccludedByGame(s)) continue;
                        var t = p.Label(Setting.Current.Korean, way);
                        var r = PlaceRect(s, t);
                        if (r.xMax < 0f || r.x > Draw.Width || r.yMax < 0f || r.y > Draw.Height || Crowded(r)) continue;
                        placed.Add(r);
                        PaintPlace(r, t, false, false);
                    }
                }
        }

        static void PlaceBody(float w)
        {
            if (place != null && Array.IndexOf(Places.All, place) < 0) place = null; // 다시 훑으며 없어짐
            if (place != null) PlaceForm(place, w);
            else PlaceList(w);
        }

        static void PlaceList(float w)
        {
            var all = Places.All;
            Note(w, adding ? "지도에서 길을 누르세요." : !Places.Ready ? "고속도로를 훑는 중이에요." : all.Length == 0 ? "고속도로가 갈라지는 곳을 못 찾았어요." : "고르면 번호와 이름을 적을 수 있어요.");
            for (var kind = PlaceKind.Jct; kind <= PlaceKind.Not; kind++)
                foreach (var p in all)
                {
                    if (p.Kind != kind) continue;
                    var r = new Rect(Pad - Gap, fy, w + Gap * 2f, Ux.Step56);
                    fy += r.height;
                    if (Draw.Repaint)
                    {
                        if (Draw.Hover(r)) Draw.Round(r, Pal.GroundRaised, Ux.RadiusCtrl);
                        Draw.TextFit(new Rect(Pad, r.y + Gap, w, Ux.LineBody), p.Title, Ux.FontBody, p.Named ? Pal.InkTxt : Pal.InkSub);
                        Draw.TextFit(new Rect(Pad, r.y + Gap + Ux.LineBody, w, Ux.LineCaption), AboutPlace(p), Ux.FontCaption, Pal.InkSub);
                    }
                    if (!Draw.Button(r)) continue;
                    place = p;
                    GUIUtility.keyboardControl = 0;
                    var cam = ToolsModifierControl.cameraController;
                    if (cam == null) continue;
                    cam.ClearTarget();
                    cam.m_targetPosition = p.At;
                    cam.m_targetSize = 900f;
                }
            Line(w);
            if (SwitchRow(w, "평소에도 지도에 분기점 · 나들목 · 휴게소 보이기", Setting.Current.PlaceMarks))
            {
                Setting.Current.PlaceMarks = !Setting.Current.PlaceMarks;
                Setting.Save();
            }
            int placeSize = Mathf.Clamp(Setting.Current.PlaceMarkSize, 70, 140);
            Stepper.In(Labelled("표지 크기", w), placeSize + "%", () => ShiftPlaceMark(-10), () => ShiftPlaceMark(10), "작게", "크게", canMinus: placeSize > 70, canPlus: placeSize < 140);
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), adding ? "찍기 그만두기" : "직접 찍기", Tone.Neutral, default, default)) adding = !adding;
            fy += Ux.BtnH;
        }

        static string AboutPlace(Place p) => PlaceNames[(int)p.Kind] + (p.Added ? " · 직접 찍음" : p.Lost ? " · 길에서 못 찾음" : p.Fixed ? " · 직접 고침" : "");

        static void PlaceForm(Place p, float w)
        {
            Note(w, "적은 것은 안내판과 이정표에 들어가요.");
            Select.In(Labelled("종류", w), PlaceNames[(int)p.Kind], null, PlaceNames, null, (int)p.Kind, k =>
            {
                p.Kind = (PlaceKind)k;
                p.Fixed = p.Added || p.Kind != p.Judged;
                Told(p);
            });
            if (p.Fixed && !p.Added) Small(w, $"길로 본 판정은 {PlaceNames[(int)p.Judged]}이에요.");
            const float NoW = 64f;
            float half = Mathf.Floor((w - NoW - Gap * 2f) * 0.5f);
            string no = LineField(new Rect(Pad, fy, NoW, FieldH), p.No, 4, "번호", "rmPlaceNo"), name = LineField(new Rect(Pad + NoW + Gap, fy, half, FieldH), p.Name, 20, "이름", "rmPlaceName"), roman = LineField(new Rect(Pad + NoW + Gap * 2f + half, fy, half, FieldH), p.Roman, 32, "로마자", "rmPlaceRoman");
            fy += FieldH + Gap;
            if (no != p.No || name != p.Name || roman != p.Roman)
            {
                p.No = no;
                p.Roman = Reading.Follow(p.Name, name, roman, Setting.Current.Korean);
                p.Name = name;
                p.Edited = true;
                Told(p);
            }
            if (p.Kind is PlaceKind.Jct or PlaceKind.Sa or PlaceKind.Pa && p.Name.Trim().Length > 0) Small(w, $"안내판에는 '{p.Called(true)}', 일본형에는 '{Reading.Japanese(p.Called(false))}'로 적혀요.");
            Measured(w, "이어진 안내판", Places.Count(p) + "개");
            if (!p.Added && !p.Lost) return;
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "지우기", Tone.Danger, default, default, IcDel))
            {
                Swap(all => all.Remove(p));
                place = null;
                Toast.Show("분기점 · 나들목을 지웠어요", ToastKind.Info, "되돌리기", null, () => Swap(all => all.Add(p)));
            }
            fy += Ux.BtnH;
        }

        /// <summary>마지막으로 고친 때(글을 다 적은 뒤 한 번만 모든 판을 훑음).</summary>
        static float toldAt = -1f;

        /// <summary>고친 것을 이어진 판과 적는 중인 틀에 바로.</summary>
        static void Told(Place p)
        {
            Places.Refresh(p);
            foreach (var f in forms)
                if (f != null && f.Place == p.Id) Numbers.Put(f, new Numbers.Found { Place = p }, false, false);
            toldAt = Time.realtimeSinceStartup;
        }
    }
}
