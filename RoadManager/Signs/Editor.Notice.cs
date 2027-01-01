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
        static readonly string[] NoticeGroups = { "주의", "지시" }, StreetShapes = { "만나는 길", "방향 안내" };
        static readonly Sign[] notices = new Sign[2], streets = new Sign[3];
        static int noticeGroup, streetShape;
        /// <summary>묶음을 맞춰 본 표지: 다른 것을 고르면 그 표지가 든 묶음을 먼저 보임.</summary>
        static Sign noticeOf;

        static Sign NoticeDraft => notices[japan ? 1 : 0] ??= Sign.New(japan ? Kind.JpNotice : Kind.KrNotice);

        static Sign StreetDraft
        {
            get
            {
                int at = japan ? 1 : streetShape * 2;
                return streets[at] ??= Sign.New(Kind.KrStreet + at);
            }
        }

        static void DropNotices()
        {
            for (int i = 0; i < notices.Length; i++) Drop(ref notices[i]);
            for (int i = 0; i < streets.Length; i++) Drop(ref streets[i]);
            noticeOf = null;
            foreach (var t in icons.Values)
                if (t != null) UnityEngine.Object.Destroy(t);
            icons.Clear();
        }

        // ---------------- 주의 · 지시 표지

        static readonly Dictionary<string, Texture2D> icons = new();
        static int iconAt;

        /// <summary>목록의 도안 그림. 한 프레임에 하나씩만 그려 목록을 열 때 멈칫하지 않게.</summary>
        static Texture2D Icon(Mark m, float size)
        {
            int px = Mathf.RoundToInt(size * Draw.S);
            string key = m.Code + "\n" + px;
            if (icons.TryGetValue(key, out var t) || iconAt == Time.frameCount) return t;
            iconAt = Time.frameCount;
            return icons[key] = SignModel.Clear(Faces.Icon(m), !m.Japan, px);
        }

        static void NoticeBody(Sign s, float w)
        {
            const int Cols = 6;
            bool jp = !Faces.Korean(s.Kind);
            var now = NoticeArt.Find(s.Text[0]);
            if (noticeOf != s)
            {
                noticeOf = s;
                noticeGroup = now.Group;
            }
            Measured(w, "고른 표지", now.Name);
            Segmented.In(new Rect(Pad, fy, w, FieldH), NoticeGroups, noticeGroup, out int g, true);
            if (g >= 0) noticeGroup = g;
            fy += FieldH + Ux.Step12;
            float each = Mathf.Floor((w - Ux.Step4 * (Cols - 1)) / Cols), size = each - Ux.Step16;
            int n = 0;
            foreach (var m in NoticeArt.All)
            {
                if (m.Japan != jp || m.Group != noticeGroup) continue;
                var r = new Rect(Pad + n % Cols * (each + Ux.Step4), fy + n / Cols * (each + Ux.Step4), each, each);
                n++;
                bool on = m == now;
                var mark = m;
                if (!Tile.In(r, on, true, m.Name, () => Pictured(r, mark, size)) || on) continue;
                s.Text[0] = m.Code;
                listFrom = null;
                Changed();
            }
            fy += Mathf.Ceil(n / (float)Cols) * (each + Ux.Step4) + Gap;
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
            Segmented.In(Labelled("모양", w), StreetShapes, streetShape, out int k, true);
            if (k < 0 || k == streetShape) return false;
            streetShape = k;
            Show(pane);
            return true;
        }
    }
}
