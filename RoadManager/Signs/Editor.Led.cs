using CSModernUX;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>전광판 화면(같은 캔버스의 '일본 고속도로 전광판' · '한국 전광판'): 번갈아 보일 화면 미리보기와 보여 줄 것 고르기.</summary>
    internal static partial class Editor
    {
        const string IcLed = "M3 4h18v10H3zM6 8h12M6 11h7M12 14v7M8 21h8";

        static readonly string[] TopicNames = { "재난 통제", "앞쪽 정체", "날씨", "직접 적은 문구" }, TopicWhen = { "대피 중일 때만", "앞길 5km 안의 첫 정체", "비 · 안개 · 눈일 때만", "두 줄까지" };

        /// <summary>대어 보는 전광판(기둥 · 문형마다 한국 · 일본).</summary>
        static readonly Sign[] leds = new Sign[4];
        static float ledAt;

        static Sign LedDraft => leds[(pane == Pane.FastLed ? 2 : 0) + (japan ? 1 : 0)] ??= Sign.New(Faces.Led(!japan, pane == Pane.FastLed));

        static void LedBody(Sign s, float w)
        {
            // 대어 보는 동안에는 옮길 때마다 앞길이 달라짐
            if (Draw.Repaint && Time.realtimeSinceStartup > ledAt)
            {
                ledAt = Time.realtimeSinceStartup + 0.5f;
                Leds.Look(s);
            }
            Title(w, "번갈아 보이는 화면");
            var now = Leds.Turn(s);
            LedPicture(new Rect(Pad, fy, w, 0f), s, now, out float tall);
            fy += tall + Ux.Step4;
            if (Draw.Repaint) Draw.Text(new Rect(Pad, fy, w, Ux.LineCaption), now != null ? TopicNames[(int)now.Topic] + " · 지금" : "보일 것이 없어 꺼져 있어요", Ux.FontCaption, Look.PastelInk, true);
            fy += Ux.LineCaption + Gap;
            float third = Mathf.Floor((w - Gap * 2f) / 3f), row = 0f;
            int n = 0;
            foreach (var p in s.Pages)
            {
                if (p == now) continue;
                var r = new Rect(Pad + (third + Gap) * n++, fy, third, 0f);
                LedPicture(r, s, p, out row);
                if (Draw.Repaint) Draw.TextFit(new Rect(r.x, fy + row + Ux.Step4, third, Ux.LineCaption), TopicNames[(int)p.Topic], Ux.FontCaption, Pal.InkSub);
            }
            if (n > 0) fy += row + Ux.Step4 + Ux.LineCaption + Gap;
            Line(w);
            Title(w, "보여 줄 것");
            for (int i = 0; i < TopicNames.Length; i++)
            {
                var r = new Rect(Pad, fy, w, Ux.LineBody + Ux.LineCaption);
                fy += r.height + Ux.Step12;
                bool on = (s.Show >> i & 1) != 0;
                if (Draw.Repaint)
                {
                    Draw.Num(new Rect(r.x, r.y, Ux.Step12, r.height), (i + 1).ToString(), Ux.FontBody, Pal.InkSub, TextAnchor.MiddleLeft);
                    Draw.Text(new Rect(r.x + Ux.Step24, r.y, w, Ux.LineBody), TopicNames[i], Ux.FontBody, Pal.InkTxt);
                    Draw.Text(new Rect(r.x + Ux.Step24, r.y + Ux.LineBody, w, Ux.LineCaption), TopicWhen[i], Ux.FontCaption, Pal.InkSub);
                }
                if (!Switch.In(Switch.At(r), on)) continue;
                s.Show ^= (byte)(1 << i);
                Leds.Look(s);
            }
            float half = (w - Gap) * 0.5f;
            for (int i = 0; i < 2; i++)
            {
                string was = s.Text[i], text = Textfield.In(new Rect(Pad + (half + Gap) * i, fy, half, FieldH), was, Faces.Korean(s.Kind) ? 14 : Faces.Gantry(s.Kind) ? 14 : 7, i == 0 ? "첫 줄" : "둘째 줄", name: "rmLed" + i, font: Ux.FontBody);
                if (text == was) continue;
                s.Text[i] = Clean(text);
                Leds.Look(s);
            }
            fy += FieldH + Gap;
            Line(w);
            Stepper.In(Labelled("화면 바뀌는 시간", w), s.Period + "초", () => s.Period--, () => s.Period++, canMinus: s.Period > 2, canPlus: s.Period < 15);
        }

        /// <summary>화면 그림을 폭에 맞춰. tall = 차지한 높이.</summary>
        static void LedPicture(Rect r, Sign s, Page page, out float tall)
        {
            const float Rim = Ux.Step4;
            var face = Leds.Face(s.Kind, null);
            tall = Mathf.Round((r.width - Rim * 2f) * face.H / face.W) + Rim * 2f;
            if (!Draw.Repaint) return;
            var box = new Rect(r.x, r.y, r.width, tall);
            Draw.Round(box, Pal.MapTagInk, Rim);
            var t = Leds.Picture(s.Kind, page);
            if (t != null) Draw.Image(new Rect(box.x + Rim, box.y + Rim, box.width - Rim * 2f, tall - Rim * 2f), t, 1f, ScaleMode.StretchToFill);
        }

        /// <summary>대어 보는 전광판 위에 정체까지 거리.</summary>
        static void LedLabel()
        {
            var s = tool.Draft;
            if (!Draw.Repaint || s == null || !tool.Placed || !Faces.Led(s.Kind) || s.Now.Length <= 0f) return;
            MapLabel.Put(Camera.main, s.Spot + Vector3.up * 11f, "전광판", "정체까지 " + Far(s.Now.Far));
        }
    }
}
