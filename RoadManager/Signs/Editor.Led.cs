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

        static ref Sign LedDraft
        {
            get
            {
                int at = (pane == Pane.FastLed ? 2 : 0) + (japan ? 1 : 0);
                leds[at] ??= Sign.New(Faces.Led(!japan, pane == Pane.FastLed));
                return ref leds[at];
            }
        }

        /// <summary>지금 화면을 크게, 번갈아 나올 나머지를 그 옆에. 아래 줄에 직접 적는 문구.</summary>
        static void LedStage(Sign s, Rect at, Rect strip)
        {
            // 대어 보는 동안에는 옮길 때마다 앞길이 달라짐
            if (Draw.Repaint && Time.realtimeSinceStartup > ledAt)
            {
                ledAt = Time.realtimeSinceStartup + 0.5f;
                Leds.Look(s);
            }
            var now = Leds.Turn(s);
            var face = LedShape(s.Kind);
            const float Name = Ux.Step4 + Ux.LineCaption;
            int rest = 0;
            foreach (var p in s.Pages)
                if (p != now) rest++;
            // 나머지는 오른쪽에 세로로: 셋까지 쌓이게 높이를 나눔
            float shape = face.W / face.H, small = rest == 0 ? 0f : Mathf.Min((at.height / 3f - Name - Gap) * shape, at.width * 0.3f), side = rest == 0 ? 0f : small + Ux.Step24;
            float wide = Mathf.Min(at.width - side, (at.height - Name) * shape), x = at.x + Mathf.Round((at.width - side - wide) * 0.5f), tall = wide / shape + Name, y = at.y + Mathf.Round((at.height - tall) * 0.5f);
            LedPicture(new Rect(x, y, wide, 0f), s, now, out tall);
            if (Draw.Repaint) Draw.Text(new Rect(x, y + tall + Ux.Step4, wide, Ux.LineCaption), now != null ? TopicNames[(int)now.Topic] + " · 지금" : "보일 것이 없어 꺼져 있어요", Ux.FontCaption, Look.PastelInk, true);
            y = at.y;
            foreach (var p in s.Pages)
            {
                if (p == now) continue;
                LedPicture(new Rect(x + wide + Ux.Step24, y, small, 0f), s, p, out float row);
                if (Draw.Repaint) Draw.TextFit(new Rect(x + wide + Ux.Step24, y + row + Ux.Step4, small, Ux.LineCaption), TopicNames[(int)p.Topic], Ux.FontCaption, Pal.InkSub);
                y += row + Name + Gap;
            }
            float label = Label(TopicNames[3]), half = Mathf.Min(220f, (strip.width - label - Gap) * 0.5f);
            if (Draw.Repaint) Draw.Text(strip, TopicNames[3], Ux.FontBody, Pal.InkTxt, true);
            for (int i = 0; i < 2; i++)
            {
                string was = s.Text[i], text = Textfield.In(new Rect(strip.x + label + (half + Gap) * i, strip.y, half, strip.height), was, Leds.Limit(s.Kind, was), i == 0 ? "첫 줄" : "둘째 줄", name: "rmLed" + i, font: Ux.FontBody);
                if (text == was) continue;
                s.Text[i] = Clean(text);
                Leds.Look(s);
            }
        }

        static void LedTopics(Sign s, float w)
        {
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
            if (Leds.Cut(s)) Small(w, "문구가 길어 뒤가 안 보여요. 적은 글은 그대로 남아 있어요.");
        }

        const float Rim = Ux.Step4;

        static readonly Plate[] ledShapes = new Plate[(int)Faces.Last + 1];

        /// <summary>화면의 크기(그릴 때마다 새로 만들지 않게 종류마다 하나).</summary>
        static Plate LedShape(Kind k) => ledShapes[(int)k] ??= Leds.Face(k, null);

        static float LedTall(float wide, Kind k) => Mathf.Round((wide - Rim * 2f) * LedShape(k).H / LedShape(k).W) + Rim * 2f;

        /// <summary>화면 그림을 폭에 맞춰. tall = 차지한 높이.</summary>
        static void LedPicture(Rect r, Sign s, Page page, out float tall)
        {
            tall = LedTall(r.width, s.Kind);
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
