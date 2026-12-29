using System.Collections.Generic;
using CSModernUX;
using RoadManager.Roads;
using RoadManager.Traffic;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>교통 상황판(같은 캔버스의 '교통 상황판'): 도시 평균 속도와 흐름, 막히는 길, 노선별 소통. 지도에는 소통 상태를 색으로 칠함.</summary>
    internal static partial class Editor
    {
        const string IcFlow = "M4 4v16h16M7 15l4-5 3 3 5-7";

        static readonly string[] FlowNames = { "", "원활", "서행", "정체" }, FlowHeads = { "길", "상태", "길이", "속도" };
        static readonly bool[] flowRight = { false, false, true, true };
        static readonly float[] flowCols = { 0f, 64f, 64f, 72f };
        static readonly Rect[] flowCells = new Rect[4];
        static readonly List<Vector2> trend = new();
        static readonly string[] trendTicks = new string[4];
        static readonly List<int> seen = new();
        static string flowPick;

        internal static bool OnFlow => Open && pane == Pane.Flow;

        /// <summary>셋을 색약으로도 가릴 수 있게 고른 색(적록 색약 ΔE 8.5). 노랑은 흰 바탕에서 옅어 늘 글자를 같이 씀.</summary>
        static Color FlowInk(Flow f) => f == Flow.Jam ? Pal.SemBad : f == Flow.Slow ? Pal.MapBrake100 : Pal.MapPinOkDot;

        static string Far(float m) => m < 1000f ? SignTool.Round(m) + "m" : Km(m);

        // ---------------- 지도

        internal static void FlowOverlay(RenderManager.CameraInfo cam)
        {
            const int Most = 900, Cased = 250;
            var all = Flows.Paints;
            seen.Clear();
            for (int i = 0; i < all.Count; i++)
                if (cam.Intersect(all[i].Box)) seen.Add(i);
            float w = MapStroke.Width(2f, 16f);
            if (seen.Count <= Cased)
                foreach (int i in seen) MapStroke.Curve(cam, all[i].Curve, MapStroke.Halo(Pal.MapArea), MapStroke.HaloWidth(w));
            // 아주 멀리서 다 칠하면 느려지므로 원활은 빼고 막힌 길만
            for (var f = seen.Count <= Most ? Flow.Good : Flow.Slow; f <= Flow.Jam; f++)
                foreach (int i in seen)
                    if (all[i].Flow == f) MapStroke.Curve(cam, all[i].Curve, FlowInk(f), w);
        }

        static void FlowLabels()
        {
            var cam = Camera.main;
            if (!Draw.Repaint || cam == null) return;
            foreach (var q in Flows.Queues)
                if (q.Flow == Flow.Jam || q.Name == flowPick) MapLabel.Put(cam, q.At, FlowNames[(int)q.Flow] + " " + Far(q.Length), Mathf.RoundToInt(q.Speed) + "km/h", q.Flow == Flow.Jam ? MapLabel.State.Bad : MapLabel.State.Plain);
            // 색 풀이
            const float H = Ux.Step32 + Ux.Step4, W = 208f;
            var r = new Rect(Draw.Width - W - Pad, Draw.Height - H - Pad, W, H);
            Draw.Box(r, Pal.GroundCard, Pal.Hairline, Ux.RadiusCtrl);
            float x = r.x + Pad;
            for (var f = Flow.Good; f <= Flow.Jam; f++, x += Ux.Step64) State(new Rect(x, r.y, Ux.Step64, H), f);
        }

        static void State(Rect r, Flow f)
        {
            StatusDot.Paint(new Vector2(r.x + Ux.Step4, r.center.y), FlowInk(f));
            Draw.Text(new Rect(r.x + Ux.Step16, r.y, r.width - Ux.Step16, r.height), FlowNames[(int)f], Ux.FontBody, Pal.InkTxt);
        }

        // ---------------- 판

        static void FlowBody(float w)
        {
            if (!Speeds.Ready || !Flows.Ready)
            {
                Note(w, "달리는 차를 재는 중이에요. 게임이 멈춰 있으면 재지 않아요.");
                return;
            }
            float half = (w - Ux.Step16) * 0.5f;
            Big(new Rect(Pad, fy, half, 0f), "평균 속도", Mathf.RoundToInt(Speeds.CitySpeed).ToString(), "km/h", Versus());
            Big(new Rect(Pad + half + Ux.Step16, fy, half, 0f), "정체 구간", (Flows.JamLength / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), "km", $"전체 도로의 {Percent(Flows.JamShare)}");
            fy += Ux.LineCaption * 2f + Ux.LineNumber + Gap;
            Title(w, "평균 속도 흐름");
            Trend(w);
            Title(w, "막히는 길");
            Queued(w);
            fy += Gap;
            Title(w, "노선별 소통");
            if (Flows.ByLine.Length == 0) Small(w, "노선을 그으면 노선마다 소통 상태가 보여요.");
            foreach (var f in Flows.ByLine) Bar(w, f);
        }

        static string Percent(float v) => v > 0f && v < 0.01f ? "1% 미만" : Mathf.RoundToInt(v * 100f) + "%";

        static void Big(Rect r, string label, string value, string unit, string sub)
        {
            if (!Draw.Repaint) return;
            Draw.Text(new Rect(r.x, r.y, r.width, Ux.LineCaption), label, Ux.FontCaption, Pal.InkSub);
            var n = new Rect(r.x, r.y + Ux.LineCaption, r.width, Ux.LineNumber);
            Draw.Num(n, value, Ux.FontNumber, Pal.InkTxt, TextAnchor.MiddleLeft);
            float at = Mathf.Ceil(Draw.NumWidth(value, Ux.FontNumber)) + Ux.Step4;
            Draw.Text(new Rect(n.x + at, n.y + Ux.Step4, n.width - at, n.height - Ux.Step4), unit, Ux.FontBody, Pal.InkTxt);
            Draw.Text(new Rect(r.x, n.yMax, r.width, Ux.LineCaption), sub, Ux.FontCaption, Pal.InkSub);
        }

        /// <summary>5분 전(그만큼 못 쟀으면 처음)과 견줌.</summary>
        static string Versus()
        {
            var h = Speeds.History;
            int back = Mathf.Min(h.Count, Mathf.RoundToInt(300f / Speeds.Every));
            if (back < 4) return "잰 지 얼마 안 됐어요";
            int d = Mathf.RoundToInt(Speeds.CitySpeed - h[h.Count - back]);
            string when = Ago(back) + "보다 ";
            return d == 0 ? Ago(back) + "과 비슷해요" : when + Mathf.Abs(d) + (d > 0 ? " 빨라요" : " 느려요");
        }

        static string Ago(int points)
        {
            float s = points * Speeds.Every;
            return s < 60f ? Mathf.RoundToInt(s) + "초 전" : Mathf.RoundToInt(s / 60f) + "분 전";
        }

        static void Trend(float w)
        {
            var h = Speeds.History;
            if (h.Count < 2)
            {
                Small(w, "흐름을 모으는 중이에요. 잠시 뒤에 보여요.");
                return;
            }
            var plot = new Rect(Pad + Ux.Step32, fy + Ux.Step16, w - Ux.Step32 - Ux.Step16, 90f);
            fy += Ux.Step16 + plot.height + Ux.ChartAxisH + Gap;
            if (!Draw.Repaint) return;
            float max = 0f;
            foreach (float v in h) max = Mathf.Max(max, v);
            // 눈금 네 줄이 떨어지는 숫자가 되게 30 단위
            float top = Mathf.Max(30f, Mathf.Ceil(max / 30f) * 30f);
            for (int i = 0; i < 4; i++) trendTicks[i] = Mathf.RoundToInt(top * (3 - i) / 3f).ToString();
            Chart.Grid(plot, trendTicks, false);
            // 처음에는 5분 폭, 쌓이면 30분까지 넓어짐
            int span = Mathf.Max(20, h.Count - 1), first = span - (h.Count - 1);
            trend.Clear();
            for (int i = 0; i < h.Count; i++) trend.Add(new Vector2(Chart.X(plot, first + i, 0f, span), Chart.Y(plot, h[i], top, 0f)));
            Chart.Line(plot, trend, Pal.MapArea);
            Chart.XLabel(plot, plot.x + Ux.Step16, Ago(span));
            Chart.XLabel(plot, plot.center.x, Ago(span / 2));
            Chart.XLabel(plot, plot.xMax - Ux.Step8, "지금", true);
            // 마우스를 대면 그때 값, 아니면 지금 값
            int pick = h.Count - 1;
            var wide = new Rect(plot.x, plot.y - Ux.Step8, plot.width + Ux.Step8, plot.height + Ux.Step16);
            if (Draw.Hover(wide))
            {
                pick = Mathf.Clamp(Mathf.RoundToInt((Draw.Mouse.x - plot.x) / plot.width * span) - first, 0, h.Count - 1);
                if (pick < h.Count - 1) Chart.Cursor(plot, trend[pick].x);
            }
            var p = trend[pick];
            Chart.End(p, Pal.MapArea);
            string text = pick == h.Count - 1 ? Mathf.RoundToInt(h[pick]).ToString() : Ago(h.Count - 1 - pick) + " " + Mathf.RoundToInt(h[pick]) + "km/h";
            float tw = Mathf.Ceil(Draw.TextWidth(text, Ux.FontCaption, true)) + 2f;
            Draw.Text(new Rect(Mathf.Clamp(p.x - tw * 0.5f, plot.x, plot.xMax + Ux.Step16 - tw), p.y - Ux.Step24, tw, Ux.LineCaption), text, Ux.FontCaption, Pal.InkTxt, true, TextAnchor.MiddleCenter);
        }

        static void Queued(float w)
        {
            if (Flows.Queues.Length == 0)
            {
                Small(w, "지금 막히는 길이 없어요.");
                return;
            }
            Table.Cols(new Rect(Pad, fy, w, Ux.LineCaption), flowCols, flowCells);
            Table.Head(flowCells, FlowHeads, flowRight);
            fy += Ux.LineCaption + Ux.Step4;
            foreach (var q in Flows.Queues)
            {
                var r = new Rect(Pad, fy, w, Ux.Step40);
                fy += r.height;
                if (Draw.Repaint) Draw.Fill(new Rect(r.x, r.y, r.width, Ux.HairW), Pal.Hairline);
                bool on = q.Name == flowPick;
                if (Table.Row(r, on, true))
                {
                    flowPick = q.Name;
                    var cam = ToolsModifierControl.cameraController;
                    if (cam != null)
                    {
                        cam.ClearTarget();
                        cam.m_targetPosition = q.At;
                        cam.m_targetSize = Mathf.Clamp(q.Length, 300f, 2000f);
                    }
                }
                if (!Draw.Repaint) continue;
                Table.Cols(r, flowCols, flowCells);
                Draw.TextFit(flowCells[0], q.Name, Ux.FontBody, Pal.InkTxt, on);
                State(flowCells[1], q.Flow);
                Draw.Num(flowCells[2], Far(q.Length), Ux.FontBody, Pal.InkTxt);
                Draw.Num(flowCells[3], Mathf.RoundToInt(q.Speed) + "km/h", Ux.FontBody, Pal.InkTxt);
            }
        }

        /// <summary>노선 하나: 원활 · 서행 · 정체 길이의 비율(차가 적은 구간은 원활로 침).</summary>
        static void Bar(float w, LineFlow f)
        {
            const float NameW = 120f, TextW = 88f, H = Ux.Step12, Gap2 = 2f;
            var r = new Rect(Pad, fy, w, 28f);
            fy += r.height;
            if (!Draw.Repaint) return;
            Draw.TextFit(new Rect(r.x, r.y, NameW - Gap, r.height), f.Line.Label, Ux.FontBody, Pal.InkTxt);
            Draw.Num(new Rect(r.xMax - TextW, r.y, TextW, r.height), "정체 " + Percent(f.Jam / f.Total), Ux.FontBody, Pal.InkSub);
            float x = r.x + NameW, room = w - NameW - TextW - Gap;
            for (var k = Flow.Good; k <= Flow.Jam; k++)
            {
                float len = k == Flow.Jam ? f.Jam : k == Flow.Slow ? f.Slow : f.Total - f.Jam - f.Slow, wide = room * len / f.Total;
                if (len <= 0f) continue;
                Draw.Round(new Rect(x, r.center.y - H * 0.5f, Mathf.Max(2f, wide - Gap2), H), FlowInk(k), 3f);
                x += wide;
            }
        }
    }
}
