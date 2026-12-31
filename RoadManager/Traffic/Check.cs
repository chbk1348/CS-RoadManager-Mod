using System.Collections.Generic;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Traffic
{
    /// <summary>교통 자가 검사(문제 없으면 null). 게임 밖에서도 돌아감.</summary>
    internal static class Check
    {
        /// <summary>전광판: 차례 · 끄기 · 칸 넘침.</summary>
        static string Led()
        {
            var words = new[] { "a", "" };
            var all = new Leds.State { Evacuating = true, Weather = 1, Far = 3040f, Length = 2100f, Place = "北港IC", Road = "北部道" };
            string Order(int show, Leds.State s)
            {
                string t = "";
                foreach (var p in Leds.Pages(Kind.JpLedGantry, show, words, s)) t += (int)p.Topic;
                return t;
            }
            if (Order(15, all) != "0123" || Order(10, all) != "13" || Order(15, default) != "13" || Order(5, default) != "") return "전광판 차례 " + Order(15, all) + " " + Order(15, default);
            foreach (var kind in new[] { Kind.JpLedGantry, Kind.JpLedPost })
                foreach (float far in new[] { 0f, 950f, 4940f })
                    for (int sky = 1; sky <= 3; sky++)
                    {
                        all.Far = far;
                        all.Weather = sky;
                        all.Place = far > 1000f ? "とても長い名前の区域" : "北港IC";
                        foreach (var p in Leds.Pages(kind, 15, new[] { "", "" }, all))
                            foreach (var line in p.Lines)
                            {
                                float n = 0f;
                                foreach (var r in line) n += Leds.Cells(r.Text);
                                if (n > (kind == Kind.JpLedPost ? 7f : 14f)) return "전광판 칸 넘침 " + line[0].Text;
                            }
                    }
            return Leds.Pages(Kind.KrLedGantry, 2, words, all)[0].Lines.Length == 3 ? null : "한국 고속도로 세 줄";
        }

        internal static string Run()
        {
            string mix = Speeds.SelfCheck();
            if (mix != null) return mix;
            // 100m 두 차로: 신호 앞에 한 대만 서 있으면 모름, 줄지어 서면 정체, 빠르면 한 대만 지나가도 원활
            if (Flows.Judge(0.3f, 0.1f, 0.2f) != Flow.None || Flows.Judge(8f, 0.1f, 0.2f) != Flow.Jam || Flows.Judge(8f, 0.45f, 0.2f) != Flow.Slow || Flows.Judge(0.1f, 0.9f, 0.2f) != Flow.Good || Flows.Judge(0f, 1f, 0.2f) != Flow.None) return "소통 상태";
            // 아주 짧은 구간에 한 대 선 것은 촘촘해 보여도 정체가 아님
            if (Flows.Judge(1f, 0.1f, 0.01f) == Flow.Jam) return "짧은 구간";
            // 지도 색: 막힌 길 사이의 빈 구간은 이어 칠하고, 한쪽이라도 뚫렸거나 모르면 원활
            if (Layer.Between(Flow.Jam, Flow.Slow) != Flow.Slow || Layer.Between(Flow.Jam, Flow.Jam) != Flow.Jam || Layer.Between(Flow.Jam, Flow.None) != Flow.Good || Layer.Between(Flow.Good, Flow.Jam) != Flow.Good) return "빈 구간 색";
            // 북쪽 → 동쪽으로 꺾이는 자리: 두 길에서 같은 쪽(남동)이 나와야 띠가 이어짐
            var corner = Layer.Right(Vector3.forward, Vector3.right);
            if ((corner - new Vector3(1f, 0f, -1f).normalized).magnitude > 1e-4f || (corner - Layer.Right(Vector3.right, Vector3.forward)).magnitude > 1e-4f) return "띠 이음";
            var straight = new ColossalFramework.Math.Bezier3(Vector3.zero, new Vector3(32f, 0f, 0f), new Vector3(64f, 0f, 0f), new Vector3(96f, 0f, 0f));
            var bent = new ColossalFramework.Math.Bezier3(Vector3.zero, new Vector3(0f, 0f, 30f), new Vector3(20f, 0f, 50f), new Vector3(50f, 0f, 50f));
            if (Layer.Spans(straight) != 1 || Layer.Spans(bent) < 6) return "띠 토막 " + Layer.Spans(bent);
            if (Mathf.Abs(Layer.Step(2f) - 2f) > 1e-3f || Layer.Step(5f) != Layer.Step(5.1f) || Mathf.Abs(Layer.Step(16f) / 16f - 1f) > 0.12f) return "띠 굵기 " + Layer.Step(16f);
            // 2 → 4 → 6 은 이어지고 9 는 따로, 7 은 막힌 칸이 아님
            var g = Flows.Group(new List<int> { 6, 2, 9, 4 }, (i, near) =>
            {
                if (i == 2) near.Add(4);
                if (i == 4) { near.Add(6); near.Add(7); }
            });
            if (g.Count != 2 || g[0].Count != 3 || g[1].Count != 1 || g[1][0] != 9) return "막힌 구간 묶기 " + g.Count;
            string led = Led();
            if (led != null) return led;
            return Flows.Heading(new Vector3(100f, 50f, 20f), 110f) == " 동쪽" && Flows.Heading(new Vector3(0f, 0f, -90f), 110f) == " 남쪽" && Flows.Heading(new Vector3(10f, 0f, 5f), 400f) == "" ? null : "가는 쪽";
        }
    }
}
