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
            Small(w, "고른 표지: " + now.Name);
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
                Changed();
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
