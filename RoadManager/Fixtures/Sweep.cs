using System.Collections.Generic;
using UnityEngine;

namespace RoadManager.Fixtures
{
    /// <summary>
    /// 시설물 모양 만들기: 단면을 길을 따라 뽑고, 기둥 · 판을 세움.
    /// 치수 — 일본 가드레일: 보 350mm · 기둥 지름 114.3mm · 4m(센다이 · 가와사키시 표준도 Gr-B-4E). 한국 분리대: 81cm + 방현망 59.6cm, 방지판이 없으면 127cm 형(한국 논문).
    /// 분리대 옆면: 아래 55° 로 18cm, 위 84°(미야기현 자료). 방음판: 500 × 3960 × 95mm(JFE 건재 카탈로그).
    /// shortcut: 한국 가드레일 기둥 · 분리대 윗폭 · 일본 분리대 높이 · 눈부심 방지판 간격은 어림, 표준도를 구하면 맞출 것.
    /// </summary>
    internal sealed class Sweep
    {
        /// <summary>그림의 세로 칸(재질).</summary>
        enum Skin { Zinc, White, Concrete, Green, Panel, Steel, Amber }

        public readonly List<Vector3> V = new(), N = new();
        public readonly List<Vector2> U = new();
        public readonly List<int> T = new();

        /// <summary>한 점에서의 자리와 가는 쪽 · 길 바깥쪽.</summary>
        struct Place { public Vector3 At, Go, Out; }

        Place[] at;

        /// <summary>판 앞면이 n 을 보게 넣음. shade = 위아래 음영(0 어두움 ~ 1 밝음).</summary>
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Skin skin, float ab = 1f, float cd = 1f)
        {
            int k = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            float u = ((int)skin + 0.5f) / 8f;
            U.Add(new Vector2(u, ab)); U.Add(new Vector2(u, ab)); U.Add(new Vector2(u, cd)); U.Add(new Vector2(u, cd));
            for (int i = 0; i < 4; i++) N.Add(n);
            bool turn = Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f;
            T.Add(k); T.Add(k + (turn ? 2 : 1)); T.Add(k + (turn ? 1 : 2));
            T.Add(k); T.Add(k + (turn ? 3 : 2)); T.Add(k + (turn ? 2 : 3));
        }

        static Vector3 Up(Place p, Vector2 q) => p.At + p.Out * q.x + Vector3.up * q.y;

        /// <summary>단면(x = 길 바깥, y = 위)을 두 자리 사이에 뽑음. face = 단면에서 바깥을 보는 쪽(+1 이면 지나는 순서의 왼쪽), both = 뒷면도.</summary>
        void Along(Place a, Place b, Vector2[] line, Skin skin, bool both, float ha = 1f, float hb = 1f)
        {
            float low = float.MaxValue, high = float.MinValue;
            foreach (var q in line) { low = Mathf.Min(low, q.y); high = Mathf.Max(high, q.y); }
            for (int i = 0; i + 1 < line.Length; i++)
            {
                Vector2 p = line[i], q = line[i + 1], e = (q - p).normalized;
                var n = a.Out * -e.y + Vector3.up * e.x;
                float sp = Shade(p.y, low, high), sq = Shade(q.y, low, high);
                Vector2 pa = new(p.x, p.y * ha), qa = new(q.x, q.y * ha), pb = new(p.x, p.y * hb), qb = new(q.x, q.y * hb);
                Quad(Up(a, pa), Up(b, pb), Up(b, qb), Up(a, qa), n, skin, sp, sq);
                if (both) Quad(Up(a, pa), Up(b, pb), Up(b, qb), Up(a, qa), -n, skin, sp * 0.8f, sq * 0.8f);
            }
        }

        static float Shade(float y, float low, float high) => 0.45f + 0.5f * (high > low ? (y - low) / (high - low) : 1f);

        /// <summary>세운 네모 기둥. x · y = 바깥쪽 · 위 범위, half = 가는 쪽 반 폭.</summary>
        void Box(Place p, float x0, float x1, float y0, float y1, float half, Skin skin, float move = 0f, bool top = true)
        {
            var m = p.At + p.Go * move;
            Vector3 P(float x, float y, float z) => m + p.Out * x + Vector3.up * y + p.Go * z;
            Quad(P(x0, y0, -half), P(x0, y0, half), P(x0, y1, half), P(x0, y1, -half), -p.Out, skin, 0.5f, 0.95f);
            Quad(P(x1, y0, -half), P(x1, y0, half), P(x1, y1, half), P(x1, y1, -half), p.Out, skin, 0.5f, 0.95f);
            Quad(P(x0, y0, -half), P(x1, y0, -half), P(x1, y1, -half), P(x0, y1, -half), -p.Go, skin, 0.45f, 0.85f);
            Quad(P(x0, y0, half), P(x1, y0, half), P(x1, y1, half), P(x0, y1, half), p.Go, skin, 0.45f, 0.85f);
            if (top) Quad(P(x0, y1, -half), P(x1, y1, -half), P(x1, y1, half), P(x0, y1, half), Vector3.up, skin, 0.95f, 0.95f);
        }

        /// <summary>둥근 기둥(여섯 모).</summary>
        void Pipe(Place p, float x, float y0, float y1, float r, Skin skin)
        {
            const int K = 6;
            var c = p.At + p.Out * x;
            for (int i = 0; i < K; i++)
            {
                float a = i * Mathf.PI * 2f / K, b = (i + 1) * Mathf.PI * 2f / K;
                Vector3 u = p.Out * Mathf.Cos(a) + p.Go * Mathf.Sin(a), w = p.Out * Mathf.Cos(b) + p.Go * Mathf.Sin(b);
                Quad(c + u * r + Vector3.up * y0, c + w * r + Vector3.up * y0, c + w * r + Vector3.up * y1, c + u * r + Vector3.up * y1, (u + w).normalized, skin, 0.4f, 0.9f);
                int k = V.Count;
                V.Add(c + Vector3.up * y1); V.Add(c + u * r + Vector3.up * y1); V.Add(c + w * r + Vector3.up * y1);
                for (int j = 0; j < 3; j++) { N.Add(Vector3.up); U.Add(new Vector2(((int)skin + 0.5f) / 8f, 0.9f)); }
                bool turn = Vector3.Cross(u, w).y < 0f;
                T.Add(k); T.Add(k + (turn ? 2 : 1)); T.Add(k + (turn ? 1 : 2));
            }
        }

        // ---------------- 종류마다

        /// <summary>한 덩어리(점 from ~ to)를 만듦. 좌표는 첫 점 기준. glass = 투명판(있으면 따로 그림).</summary>
        public static Sweep Build(Fixture f, Vector3[] run, int from, int to, bool rough, out Sweep glass)
        {
            var s = new Sweep { at = Places(run, from, to, f.Right) };
            glass = null;
            bool head = from == 0, tail = to == run.Length - 1;
            if (f.Kind == FixKind.Rail) s.Rail(f.Japan, rough, head, tail);
            else if (f.Kind == FixKind.Median) s.Median(f.Japan, f.Glare, rough, head, tail);
            else
            {
                if (!f.Metal) glass = new Sweep { at = s.at };
                s.Wall(f.Height, rough, from, to, run.Length - 1, glass);
            }
            return s;
        }

        static Place[] Places(Vector3[] run, int from, int to, bool right)
        {
            var all = new Place[to - from + 1];
            for (int i = from; i <= to; i++)
            {
                var go = run[Mathf.Min(i + 1, run.Length - 1)] - run[Mathf.Max(i - 1, 0)];
                go.y = 0f;
                go.Normalize();
                var r = new Vector3(go.z, 0f, -go.x);
                all[i - from] = new Place { At = run[i] - run[from], Go = go, Out = right ? r : -r };
            }
            return all;
        }

        /// <summary>W형 보: 위에서 아래로. 길 쪽(−x)으로 두 번 볼록.</summary>
        static readonly Vector2[] wave = { new(-0.015f, 0.775f), new(-0.030f, 0.760f), new(-0.083f, 0.725f), new(-0.083f, 0.660f), new(0f, 0.622f), new(0f, 0.578f), new(-0.083f, 0.540f), new(-0.083f, 0.475f), new(-0.030f, 0.440f), new(-0.015f, 0.425f) };
        static readonly Vector2[] flat = { new(-0.060f, 0.775f), new(-0.060f, 0.425f) };

        void Rail(bool japan, bool rough, bool head, bool tail)
        {
            var skin = japan ? Skin.White : Skin.Zinc;
            // 기둥 반지름 · 보와 기둥 사이(받침)
            float r = japan ? 0.0572f : 0.0699f;
            const float Off = 0.07f;
            var line = rough ? flat : wave;
            for (int i = 0; i + 1 < at.Length; i++) Along(at[i], at[i + 1], line, skin, true);
            for (int i = 0; i < at.Length; i++)
            {
                // 덩어리가 이어지는 점의 기둥은 앞 덩어리 것
                if (i == 0 && !head) continue;
                if (rough) { Box(at[i], Off, Off + r * 2f, -0.3f, 0.7f, r, skin, 0f, false); continue; }
                Pipe(at[i], Off + r, -0.5f, 0.74f, r, skin);
                Box(at[i], 0f, Off + 0.02f, 0.55f, 0.65f, 0.05f, skin);
                if (i % 5 == 0) Box(at[i], -0.02f, 0.02f, 0.785f, 0.87f, 0.045f, Skin.Amber); // 시선 유도 반사체
            }
            if (rough) return;
            if (head) End(at[0], -1f, skin);
            if (tail) End(at[at.Length - 1], 1f, skin);
        }

        /// <summary>끝막이: 보가 기둥을 지나 길 바깥으로 둥글게 말림.</summary>
        void End(Place p, float way, Skin skin)
        {
            const int K = 5;
            const float Past = 0.35f, R = 0.14f;
            var from = p;
            var to = p;
            to.At += p.Go * (way * Past);
            Along(from, to, wave, skin, true);
            for (int i = 0; i < K; i++)
            {
                Place Curl(float t)
                {
                    float a = t * Mathf.PI, s = Mathf.Sin(a), c = Mathf.Cos(a);
                    // 말리는 중심은 보에서 바깥으로 R
                    return new Place { At = to.At + p.Out * R + p.Go * (way * s * R) - p.Out * (c * R), Go = p.Go, Out = p.Out * c - p.Go * (way * s) };
                }
                Along(Curl(i / (float)K), Curl((i + 1f) / K), wave, skin, true);
            }
        }

        void Median(bool japan, bool glare, bool rough, bool head, bool tail)
        {
            float h = japan ? 0.90f : glare ? 0.81f : 1.27f, plate = japan ? 0.60f : 0.596f;
            const float Top = 0.075f, Toe = 0.075f, Rise = 0.18f;
            // 옆면: 곧은 발 → 55° → 84° → 윗면
            float a = Top + (h - Toe - Rise) * 0.105f, foot = a + Rise * 0.7f;
            var line = rough ? new Vector2[] { new(-foot, -0.3f), new(-Top, h), new(Top, h), new(foot, -0.3f) }
                : new Vector2[] { new(-foot, -0.3f), new(-foot, Toe), new(-a, Toe + Rise), new(-Top, h), new(Top, h), new(a, Toe + Rise), new(foot, Toe), new(foot, -0.3f) };
            int last = at.Length - 1;
            for (int i = 0; i < last; i++)
            {
                float ha = head && i == 0 ? 0.35f : 1f, hb = tail && i + 1 == last ? 0.35f : 1f;
                Along(at[i], at[i + 1], line, Skin.Concrete, false, ha, hb);
                if (!glare || ha < 1f || hb < 1f) continue;
                // 비스듬한 판을 4m 에 넷(멀면 둘)
                int n = rough ? 2 : 4;
                float len = Vector3.Distance(at[i].At, at[i + 1].At);
                for (int k = 0; k < n; k++)
                {
                    var p = at[i];
                    p.At = Vector3.Lerp(at[i].At, at[i + 1].At, (k + 0.5f) / n);
                    Slat(p, h, h + plate, 0.11f);
                    if (!rough) Box(p, -0.02f, 0.02f, h, h + 0.08f, 0.02f, Skin.Steel, 0f, false);
                }
                if (!rough) Along(at[i], at[i + 1], new Vector2[] { new(-0.03f, h + 0.012f), new(0.03f, h + 0.012f) }, Skin.Steel, false);
            }
            if (head) Cap(at[0], line, 0.35f, -1f);
            if (tail) Cap(at[last], line, 0.35f, 1f);
        }

        void Slat(Place p, float y0, float y1, float half)
        {
            Vector3 d = (p.Out + p.Go * 0.6f).normalized * half, n = Vector3.Cross(Vector3.up, d).normalized, up = Vector3.up;
            foreach (float k in new[] { 1f, -1f }) Quad(p.At - d + up * y0, p.At + d + up * y0, p.At + d + up * y1, p.At - d + up * y1, n * k, Skin.Green, 0.55f, 0.95f);
        }

        void Cap(Place p, Vector2[] line, float scale, float way)
        {
            for (int i = 0; i < line.Length / 2; i++)
            {
                int j = line.Length - 1 - i;
                if (i + 1 >= j) break;
                Vector2 S(Vector2 q) => new(q.x, q.y * scale);
                Quad(Up(p, S(line[i])), Up(p, S(line[j])), Up(p, S(line[j - 1])), Up(p, S(line[i + 1])), p.Go * way, Skin.Concrete, 0.6f, 0.85f);
            }
        }

        /// <summary>벽 끝에서 i 번째 칸의 높이: 반 → 3/4 → 다 (0.5m 판 단위).</summary>
        internal static float Step(float height, int i, int spans)
        {
            int k = Mathf.Min(i, spans - 1 - i);
            return k >= 2 ? height : Mathf.Ceil(height * (k == 0 ? 0.5f : 0.75f) * 2f - 0.01f) * 0.5f;
        }

        void Wall(float height, bool rough, int from, int to, int spans, Sweep glass)
        {
            const float Row = 0.5f, Thick = 0.0475f, Post = 0.0625f, Metal = 1f;
            for (int i = 0; i + 1 < at.Length; i++)
            {
                float h = Step(height, from + i, spans), solid = glass != null ? Mathf.Min(Metal, h) : h;
                Place a = at[i], b = at[i + 1];
                // 판마다 위가 밝고 아래가 어두워 이음이 보임. 멀면 한 장으로
                for (float y = 0f; y < solid - 0.01f; y += rough ? solid : Row)
                {
                    float y0 = y == 0f ? -0.4f : y, y1 = rough ? solid : y + Row;
                    Along(a, b, new Vector2[] { new(-Thick, y0), new(-Thick, y1) }, Skin.Panel, false);
                    Along(a, b, new Vector2[] { new(Thick, y1), new(Thick, y0) }, Skin.Panel, false);
                }
                Along(a, b, new Vector2[] { new(-Thick, h), new(Thick, h) }, Skin.Steel, false);
                if (glass == null || h <= solid) continue;
                Along(a, b, new Vector2[] { new(-Thick, solid), new(Thick, solid) }, Skin.Steel, false);
                glass.Along(a, b, new Vector2[] { new(0f, solid), new(0f, h) }, Skin.Zinc, false); // 투명 재질은 한 장으로 양쪽에서 보임
                if (rough) continue;
                // 투명판 틀: 1m 마다 가로 살
                for (float y = solid + 1f; y <= h + 0.01f; y += 1f)
                    foreach (float x in new[] { -1f, 1f })
                        Along(a, b, x < 0f ? new Vector2[] { new(-0.03f, y - 0.05f), new(-0.03f, y) } : new Vector2[] { new(0.03f, y), new(0.03f, y - 0.05f) }, Skin.Steel, false);
            }
            for (int i = 0; i < at.Length; i++)
            {
                if (i == 0 && from != 0) continue;
                int k = from + i;
                float h = Mathf.Max(k > 0 ? Step(height, k - 1, spans) : 0f, k < spans ? Step(height, k, spans) : 0f) + 0.04f;
                if (rough) { Box(at[i], -Post - 0.02f, Post + 0.02f, -0.4f, h, Post, Skin.Steel, 0f, false); continue; }
                // H 형강: 앞뒤 날개와 가운데 판
                foreach (float x in new[] { -1f, 1f }) Box(at[i], x < 0f ? -Post - 0.02f : Post + 0.01f, x < 0f ? -Post - 0.01f : Post + 0.02f, -0.4f, h, Post, Skin.Steel);
                Box(at[i], -Post - 0.01f, Post + 0.01f, -0.4f, h, 0.005f, Skin.Steel);
            }
        }

        // ---------------- 그림

        /// <summary>재질 여덟 칸 × 위로 갈수록 밝은 그림(가로 8 · 세로 32, 칸마다 네 점씩).</summary>
        internal static uint[] Atlas(out int w, out int h)
        {
            var skins = new uint[] { 0xB4BBBF, 0xF1F3F2, 0xBDBFBA, 0x4A8A70, 0xA9B4BA, 0x7C868D, 0xF0A83A, 0x808080 };
            w = 64;
            h = 32;
            var all = new uint[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    uint c = skins[x / 8], v = 0;
                    // 얼룩은 늘 같은 자리에
                    float k = 0.42f + 0.58f * y / (h - 1f) + ((x * 7919 + y * 104729) % 13 - 6) * 0.004f;
                    for (int i = 0; i < 24; i += 8) v |= (uint)Mathf.Clamp((c >> i & 255) * k, 0f, 255f) << i;
                    all[y * w + x] = v;
                }
            return all;
        }
    }
}
