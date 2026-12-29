using System;
using System.Collections.Generic;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>
    /// 노선 번호 아무거나 고르기. 나라와 종류마다 실제로 쓰는 범위에서(위키백과의 고속도로 · 국도 · 지방도 · 一般国道 · 都道府県道 · 高速道路ナンバリング 문서):
    /// 한국은 남북 홀수 · 동서 짝수이고 고속도로 두 자리(순환 X00), 국도 1~99, 지방도 301~1199(도마다 백의 자리), 일본은 고속도로 E1~E98(순환 C), 국도 1~507(결번 뺌), 현도 1~399.
    /// </summary>
    internal static class Dice
    {
        internal static string Roll(Line l, Line[] all, System.Random r)
        {
            var used = new HashSet<string>();
            int area = 0; // 지방도의 도: 이 도시에서 먼저 쓴 백의 자리를 따름
            foreach (var o in all)
            {
                if (o.Id == l.Id && l.Id != 0 || o.Japan != l.Japan || o.Kind != l.Kind) continue;
                used.Add(o.No.Trim());
                if (area == 0 && int.TryParse(o.No, out int n) && n > 300 && n < 1200) area = n / 100;
            }
            bool ring = l.Kind == LineKind.Highway && Ring(l.Points);
            int odd = l.Japan || ring || l.Points.Length < 2 ? -1 : Upright(l.Points) ? 1 : 0;
            var free = new List<string>();
            var any = new List<string>();
            void Add(int from, int to, int step, string head)
            {
                for (int n = from; n <= to; n += step)
                {
                    if (odd >= 0 && n % 2 != odd) continue;
                    string no = head + n;
                    if (no == l.No.Trim()) continue; // 다시 누르면 꼭 다른 번호
                    any.Add(no);
                    if (!used.Contains(no)) free.Add(no);
                }
            }
            if (l.Kind == LineKind.Highway)
            {
                if (l.Japan) Add(1, ring ? 9 : 98, 1, ring ? "C" : "E");
                else if (ring) Add(100, 900, 100, "");
                else Add(10, 99, 1, "");
            }
            else if (l.Kind == LineKind.National)
            {
                if (!l.Japan) Add(1, 99, 1, "");
                else
                {
                    Add(1, 58, 1, "");
                    Add(101, 108, 1, "");
                    Add(112, 213, 1, "");
                    Add(217, 507, 1, "");
                }
            }
            else if (l.Japan) Add(1, 399, 1, "");
            else
                for (int x = area > 0 ? area : 3; x <= (area > 0 ? area : 11); x++) Add(x * 100 + 1, x * 100 + 99, 1, "");
            var from2 = free.Count > 0 ? free : any;
            return from2[r.Next(from2.Count)];
        }

        /// <summary>처음과 끝이 한 바퀴 돌아 만남.</summary>
        static bool Ring(Vector3[] p)
        {
            if (p.Length < 3) return false;
            float round = 0f;
            for (int i = 1; i < p.Length; i++) round += (p[i] - p[i - 1]).magnitude;
            return (p[p.Length - 1] - p[0]).magnitude < round * 0.15f;
        }

        static bool Upright(Vector3[] p)
        {
            var d = p[p.Length - 1] - p[0];
            return Mathf.Abs(d.z) >= Mathf.Abs(d.x);
        }

        internal static string SelfCheck()
        {
            var r = new System.Random(7);
            var up = new[] { Vector3.zero, new Vector3(100f, 0f, 900f) };
            var side = new[] { Vector3.zero, new Vector3(900f, 0f, 100f) };
            var ring = new[] { Vector3.zero, new Vector3(900f, 0f, 0f), new Vector3(900f, 0f, 900f), new Vector3(20f, 0f, 20f) };
            for (int i = 0; i < 300; i++)
            {
                string Of(bool jp, LineKind k, Vector3[] p, params Line[] all) => Roll(new Line { Japan = jp, Kind = k, Points = p }, all, r);
                int N(string s) => int.TryParse(s, out int n) ? n : -1;
                int a = N(Of(false, LineKind.Highway, up)), b = N(Of(false, LineKind.National, side)), c = N(Of(false, LineKind.Local, up, new Line { Kind = LineKind.Local, No = "615" })), d = N(Of(true, LineKind.National, side)), e = N(Of(true, LineKind.Local, up)), f = N(Of(false, LineKind.Highway, ring));
                if (a < 10 || a > 99 || a % 2 != 1) return "한국 고속도로 번호 " + a;
                if (b < 1 || b > 99 || b % 2 != 0) return "한국 국도 번호 " + b;
                if (c < 601 || c > 699 || c % 2 != 1 || c == 615) return "한국 지방도 번호 " + c;
                if (d < 1 || d > 507 || d is > 58 and < 101 or > 108 and < 112 or > 213 and < 217) return "일본 국도 번호 " + d;
                if (e < 1 || e > 399) return "일본 현도 번호 " + e;
                if (f < 100 || f % 100 != 0) return "순환 고속도로 번호 " + f;
                string g = Of(true, LineKind.Highway, side), h = Of(true, LineKind.Highway, ring);
                if (g[0] != 'E' || N(g.Substring(1)) is < 1 or > 98 || h[0] != 'C') return "일본 고속도로 번호 " + g + " " + h;
            }
            // 다 쓴 뒤에도 멈추지 않고, 다시 누르면 다른 번호
            var full = new List<Line>();
            for (int i = 1; i <= 9; i++) full.Add(new Line { Id = i, Japan = true, Kind = LineKind.Highway, No = "C" + i });
            var one = new Line { Japan = true, Kind = LineKind.Highway, Points = ring, No = "C5" };
            if (Roll(one, full.ToArray(), r) == "C5") return "다시 고르기";
            full.RemoveAt(2);
            return Roll(one, full.ToArray(), r) == "C3" ? null : "안 쓴 번호 고르기";
        }
    }
}
