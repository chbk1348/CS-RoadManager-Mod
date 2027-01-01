using System;
using System.Collections.Generic;
using CSModernUX;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>주의 · 지시 표지와 도로명 안내판 화면.</summary>
    internal static partial class Editor
    {
        static readonly string[] NoticeGroups = { "주의", "지시" }, StreetShapes = { "만나는 길", "방향 안내" }, SubNames = { "없음", "앞 거리", "구간" };
        static readonly Sign[] notices = new Sign[2], streets = new Sign[3];
        static int noticeGroup, streetShape;
        /// <summary>묶음을 맞춰 본 표지: 다른 것을 고르면 그 표지가 든 묶음을 먼저 보임.</summary>
        static Sign noticeOf;

        static ref Sign NoticeDraft
        {
            get
            {
                int at = japan ? 1 : 0;
                notices[at] ??= Sign.New(japan ? Kind.JpNotice : Kind.KrNotice);
                return ref notices[at];
            }
        }

        static ref Sign StreetDraft
        {
            get
            {
                int at = japan ? 1 : streetShape * 2;
                streets[at] ??= Sign.New(Kind.KrStreet + at);
                return ref streets[at];
            }
        }

        static void DropNotices()
        {
            for (int i = 0; i < notices.Length; i++) Drop(ref notices[i]);
            for (int i = 0; i < streets.Length; i++) Drop(ref streets[i]);
            noticeOf = null;
            if (subShot != null) UnityEngine.Object.Destroy(subShot);
            subShot = null;
            foreach (var all in icons.Values)
                foreach (var t in all.Values)
                    if (t != null) UnityEngine.Object.Destroy(t);
            icons.Clear();
        }

        // ---------------- 주의 · 지시 표지

        /// <summary>보일 크기(점)마다 도안의 그림.</summary>
        static readonly Dictionary<int, Dictionary<Mark, Texture2D>> icons = new();
        static int iconAt;

        /// <summary>목록의 도안 그림. 한 프레임에 하나씩만 그려 목록을 열 때 멈칫하지 않게.</summary>
        static Texture2D Icon(Mark m, float size)
        {
            int px = Mathf.RoundToInt(size * Draw.S);
            if (!icons.TryGetValue(px, out var all)) icons[px] = all = new Dictionary<Mark, Texture2D>();
            if (all.TryGetValue(m, out var t) || iconAt == Time.frameCount) return t;
            iconAt = Time.frameCount;
            return all[m] = SignModel.Clear(Faces.Icon(m), !m.Japan, px);
        }

        static void NoticeShape(Sign s, float w)
        {
            var now = NoticeArt.Find(s.Text[0]);
            if (noticeOf != s)
            {
                noticeOf = s;
                noticeGroup = now.Group;
            }
            Segmented.In(Capped("종류", w), NoticeGroups, noticeGroup, out int g, true);
            if (g >= 0 && g != noticeGroup)
            {
                noticeGroup = g;
                ScrollArea.Reset("rmMarks");
            }
            Segmented.In(Capped("보조판", w), SubNames, s.Sub, out int b, true);
            if (b < 0 || b == s.Sub) return;
            s.Sub = (byte)b;
            if (b == 0) tool.Row = -1;
            if (s.Distance == 0 && !s.Goal.Set) s.Distance = Sign.SubFirst;
            if (pane == Pane.List && Moving == null) Route.Again(s);
        }

        /// <summary>찍은 곳까지 아직 재는 중.</summary>
        static bool Measuring(Sign s) => s.Waiting || Route.Pending(s);

        // 보조판 값은 길 위의 판이 스스로 알아보고 다시 만듦(SignModel.Fits). Changed 까지 부르면 두 번 만듦

        /// <summary>보조판에 적을 거리: 손으로 정하거나, 지도에서 찍은 곳까지 잼.</summary>
        static void NoticeFar(Sign s, float w)
        {
            const int Most = 5000;
            string name = s.Sub == 2 ? "구간 길이" : "남은 거리";
            void Set(int m) => s.Distance = Mathf.Clamp(m, 10, Most);
            if (!s.Goal.Set) Stepper.In(Capped(name, w), s.DistanceText, () => Set(s.Distance - Rung(s.Distance - 1)), () => Set(s.Distance + Rung(s.Distance)), "줄이기", "늘리기", canMinus: s.Distance > 10, canPlus: s.Distance < Most);
            else Fact(w, name, s.Distance > 0 ? s.DistanceText : Measuring(s) ? "재는 중" : "길이 끊김");
            bool on = tool.Row >= 0;
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), on ? "찍는 중" : s.Goal.Set ? "찍은 자리 지우기" : "지도에서 자리 찍기", on ? Tone.Primary : Tone.Neutral, default, default, s.Goal.Set && !on ? Icons.Close : IcPlace))
            {
                if (on || !s.Goal.Set) tool.Row = on ? -1 : 0;
                else
                {
                    s.Goal = default;
                    s.Waiting = false;
                    if (s.Distance == 0) s.Distance = Sign.SubFirst;
                }
            }
            fy += Ux.BtnH + Ux.Step12;
            // 새로 놓는 중에는 아래의 안내가 같은 말을 함
            if (on && pane != Pane.List) return;
            Small(w, on ? PickHow(s) : s.Goal.Set ? "표지나 도로를 옮기면 거리를 다시 재요." : "찍으면 도로를 따라 거리를 재요.");
        }

        static string PickHow(Sign s) => s.Sub == 2 ? "지도에서 구간이 끝나는 길을 누르세요." : "지도에서 표지가 알리는 곳의 길을 누르세요.";

        /// <summary>이 거리에서 한 칸(SignTool.Round 와 같은 단위).</summary>
        internal static int Rung(int m) => m < 100 ? 10 : m < 1000 ? 50 : 100;

        /// <summary>도안 고르기와 그 오른쪽에 고른 표지(보조판까지). 좁은 화면에서는 고르기만.</summary>
        static void NoticeStage(Sign s, Rect r)
        {
            const float Side = 184f;
            bool wide = r.width > Side * 3f;
            if (wide) NoticeShot(s, new Rect(r.xMax - Pad - Side, r.y + Pad, Side, r.height - Pad * 2f));
            ScrollArea.In(new Rect(r.x, r.y, r.width - (wide ? Side + Pad : 0f), r.height), "rmMarks", markH, true, NoticeMarks);
        }

        static Texture2D subShot;
        static int subWide, subFar, subKind;

        static void NoticeShot(Sign s, Rect r)
        {
            if (!Draw.Repaint) return;
            var m = NoticeArt.Find(s.Text[0]);
            bool kor = Faces.Korean(s.Kind), sub = s.Sub != 0 && s.Distance > 0;
            Draw.Round(r, Pal.GroundPage, Ux.RadiusCtrl);
            var name = new Rect(r.x + Gap, r.yMax - Ux.Step12 - Ux.LineCaption, r.width - Gap * 2f, Ux.LineCaption);
            Draw.TextFit(name, m.Name, Ux.FontCaption, Pal.InkTxt, false, TextAnchor.MiddleCenter);
            const float SubW = 0.6f;
            float subH = sub ? SubW * (kor ? 1f / 3f : 1f / 6f) : 0f, gap = sub ? SignModel.SubGap : 0f, wide = sub ? Mathf.Max(m.Meters, SubW) : m.Meters, tall = m.Meters * m.Tall + gap + subH;
            float k = Mathf.Min((r.width - Ux.Step24 * 2f) / wide, (name.y - r.y - Ux.Step12 * 2f) / tall), y = Mathf.Round((r.y + name.y - tall * k) * 0.5f);
            Pictured(new Rect(r.x, y, r.width, m.Meters * m.Tall * k), m, m.Meters * k * Mathf.Max(1f, m.Tall));
            if (!sub) return;
            int px = Mathf.RoundToInt(SubW * k * Draw.S), kind = s.Sub * 2 + (kor ? 1 : 0);
            if (subShot == null || subWide != px || subFar != s.Distance || subKind != kind)
            {
                if (subShot != null) UnityEngine.Object.Destroy(subShot);
                subShot = SignModel.Clear(Faces.SubIcon(kor, s.Sub == 2, s.DistanceText), kor, px);
                subWide = px;
                subFar = s.Distance;
                subKind = kind;
            }
            Draw.Image(new Rect(Mathf.Round(r.center.x - SubW * k * 0.5f), Mathf.Round(y + (m.Meters * m.Tall + gap) * k), SubW * k, subH * k), subShot, 1f, ScaleMode.StretchToFill);
        }

        /// <summary>표지 도안을 창 가운데에 펼침.</summary>
        static void NoticeMarks(Rect view)
        {
            var s = Current;
            const float Cell = 76f;
            float w = view.width - Pad * 2f;
            int cols = Mathf.Max(1, Mathf.FloorToInt((w + Ux.Step4) / (Cell + Ux.Step4)));
            bool jp = !Faces.Korean(s.Kind);
            var now = NoticeArt.Find(s.Text[0]);
            float each = Mathf.Floor((w - Ux.Step4 * (cols - 1)) / cols), size = Cell - Ux.Step16;
            int n = 0;
            foreach (var m in NoticeArt.All)
            {
                if (m.Japan != jp || m.Group != noticeGroup) continue;
                var r = new Rect(Pad + n % cols * (each + Ux.Step4), Pad + n / cols * (Cell + Ux.Step4), each, Cell);
                n++;
                bool on = m == now;
                var mark = m;
                if (!Tile.In(r, on, true, m.Name, () => Pictured(r, mark, size)) || on) continue;
                s.Text[0] = m.Code;
                listFrom = null;
                World.Free(s);
            }
            if (Draw.Repaint) markH = Mathf.Ceil(n / (float)cols) * (Cell + Ux.Step4) + Pad * 2f;
        }

        static void Pictured(Rect r, Mark m, float size)
        {
            if (!Draw.Repaint) return;
            var t = Icon(m, size);
            if (t == null) return;
            float k = Mathf.Min(1f, 1f / m.Tall), wide = size * k, tall = wide * m.Tall;
            Draw.Image(new Rect(Mathf.Round(r.center.x - wide * 0.5f), Mathf.Round(r.center.y - tall * 0.5f), wide, tall), t, 1f, ScaleMode.StretchToFill);
        }

        // ---------------- 도로명 안내판

        /// <summary>새로 놓을 때 모양 고르기. 바꾸면 true.</summary>
        static bool StreetShape(float w)
        {
            if (pane != Pane.Street || japan) return false;
            Segmented.In(Capped("모양", w), StreetShapes, streetShape, out int k, true);
            if (k < 0 || k == streetShape) return false;
            streetShape = k;
            Show(pane);
            return true;
        }
    }
}
