using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace RoadManager.Signs
{
    /// <summary>
    /// 표지판 그림을 칠함: 도형 · 길 · 글자를 가장자리를 부드럽게 해 점 배열에 그림. 게임 기능을 쓰지 않아 게임 밖에서도 같은 그림이 나옴(시안과 대조).
    /// 좌표는 시안(_design/Road-Sign/canvas/lib.pl)과 같은 판 단위, y 는 아래가 +.
    /// </summary>
    internal sealed class Painter
    {
        public const uint White = 0xFFFFFF;

        public readonly int W, H;
        /// <summary>0xRRGGBB, 위 줄부터 W × H 점(배열은 더 길 수 있음).</summary>
        public readonly uint[] Pixels;
        /// <summary>칸 번호 → 그 칸의 글이 놓인 자리(판 단위 x0 · y0 · x1 · y1). 고치는 곳을 짚어 줄 때 씀.</summary>
        public readonly Dictionary<int, float[]> Spots = new();
        /// <summary>칸 번호 → 글자마다의 왼쪽 끝과 마지막 글자의 오른쪽 끝(판 단위 x). 판에 바로 적을 때 커서 자리.</summary>
        public readonly Dictionary<int, float[]> Stops = new();
        /// <summary>지금 그리는 글이 온 칸(없으면 −1).</summary>
        public int Key = -1;
        /// <summary>옅게 칠할 칸(비트): 빈 칸의 자리 글.</summary>
        public int Faint;

        readonly Ttf[] wide, narrow;
        readonly float px, py;
        float a = 1f, b, c, d = 1f, e, f;
        readonly Stack<float[]> saved = new();
        readonly float[] cover;

        /// <param name="wide">지명 글꼴 차례(앞에 없는 글자는 다음 글꼴에서).</param>
        /// <param name="narrow">로마자 · 숫자 글꼴 차례.</param>
        /// <param name="tall">그림 높이(0 = 판 비율대로). 비율과 다르면 위아래로 늘여 칠함.</param>
        public Painter(float w, float h, int width, Ttf[] wide, Ttf[] narrow, uint ground, int tall = 0)
        {
            W = width;
            H = tall > 0 ? tall : Math.Max(1, (int)Math.Round(width * h / w));
            px = width / w;
            py = tall > 0 ? tall / h : px;
            // 뒤에서 도는 스레드와 메인 스레드가 같은 배열을 집지 않게
            var old = Interlocked.Exchange(ref spare, null);
            Pixels = old != null && old.Length >= W * H ? old : new uint[W * H];
            for (int i = 0; i < W * H; i++) Pixels[i] = ground;
            cover = new float[W + 2];
            this.wide = wide;
            this.narrow = narrow;
        }

        static uint[] spare;

        /// <summary>그림을 다 옮긴 뒤 점 배열을 내놓아 다음 판이 다시 쓰게 함(판마다 1~4MB 라 새로 잡으면 메모리 청소가 잦아짐). 내놓은 뒤에는 Pixels 를 읽지 말 것.</summary>
        public void Done()
        {
            var old = spare;
            if (old == null || old.Length < Pixels.Length) spare = Pixels;
        }

        public static void Forget() => spare = null;

        // ---------------- 자리 옮기기

        public void Push(float x, float y, float scale = 1f, float degrees = 0f, float scaleX = 1f)
        {
            saved.Push(new[] { a, b, c, d, e, f });
            float r = degrees * (float)Math.PI / 180f, co = (float)Math.Cos(r) * scale, si = (float)Math.Sin(r) * scale;
            e += a * x + c * y;
            f += b * x + d * y;
            float na = a * co + c * si, nb = b * co + d * si, nc = c * co - a * si, nd = d * co - b * si;
            a = na * scaleX;
            b = nb * scaleX;
            c = nc;
            d = nd;
        }

        public void Pop()
        {
            var m = saved.Pop();
            a = m[0]; b = m[1]; c = m[2]; d = m[3]; e = m[4]; f = m[5];
        }

        // ---------------- 도형

        public void Rect(float x, float y, float w, float h, uint color, float radius = 0f) => Fill(new List<List<Pt>> { Round(x, y, w, h, radius) }, color);

        /// <summary>테두리(선 가운데가 이 네모).</summary>
        public void Frame(float x, float y, float w, float h, float line, uint color, float radius = 0f)
        {
            float o = line * 0.5f;
            var inner = Round(x + o, y + o, w - line, h - line, Math.Max(0f, radius - o));
            inner.Reverse();
            Fill(new List<List<Pt>> { Round(x - o, y - o, w + line, h + line, radius > 0f ? radius + o : 0f), inner }, color);
        }

        static List<Pt> Round(float x, float y, float w, float h, float r)
        {
            r = Math.Min(r, Math.Min(w, h) * 0.5f);
            if (r <= 0f) return new List<Pt> { new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h) };
            var p = new List<Pt>(28);
            for (int q = 0; q < 4; q++)
            {
                float cx = q is 0 or 3 ? x + r : x + w - r, cy = q < 2 ? y + r : y + h - r;
                for (int i = 0; i <= 6; i++)
                {
                    double t = Math.PI * (1.0 + q * 0.5 + i / 12.0);
                    p.Add(new Pt(cx + r * (float)Math.Cos(t), cy + r * (float)Math.Sin(t)));
                }
            }
            return p;
        }

        public void Ellipse(float cx, float cy, float rx, float ry, uint color)
        {
            var p = new List<Pt>(48);
            for (int i = 0; i < 48; i++) p.Add(new Pt(cx + rx * (float)Math.Cos(i * Math.PI / 24), cy + ry * (float)Math.Sin(i * Math.PI / 24)));
            Fill(new List<List<Pt>> { p }, color);
        }

        /// <summary>볼록한 윤곽(0~1) 바깥을 칠함.</summary>
        public void Cut(Pt[] rim, float w, float h, uint color)
        {
            var hole = new List<Pt>(rim.Length);
            foreach (var q in rim) hole.Add(new Pt(q.X * w, q.Y * h));
            Fill(new List<List<Pt>> { new() { new(0f, 0f), new(w, 0f), new(w, h), new(0f, h) }, hole }, color);
        }

        public void Path(string path, uint color) => Fill(Parse(path, out _), color);

        /// <summary>굵기가 있는 길(끝은 잘린 모양, 꺾이는 곳은 둥글게).</summary>
        public void Way(string path, float width, uint color)
        {
            var parts = new List<List<Pt>>();
            float o = width * 0.5f;
            foreach (var line in Parse(path, out bool closed))
            {
                if (closed) line.Add(line[0]);
                for (int i = 1; i < line.Count; i++)
                {
                    Pt p = line[i - 1], q = line[i];
                    float dx = q.X - p.X, dy = q.Y - p.Y, l = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (l < 1e-4f) continue;
                    dx *= o / l;
                    dy *= o / l;
                    parts.Add(new List<Pt> { new(p.X + dy, p.Y - dx), new(q.X + dy, q.Y - dx), new(q.X - dy, q.Y + dx), new(p.X - dy, p.Y + dx) });
                    if (i + 1 < line.Count || closed) parts.Add(Round(q.X - o, q.Y - o, width, width, o));
                }
            }
            Fill(parts, color);
        }

        /// <summary>SVG 경로(M L H V Q C Z, 소문자는 상대 자리)를 꺾은선으로.</summary>
        static List<List<Pt>> Parse(string s, out bool closed)
        {
            var all = new List<List<Pt>>();
            List<Pt> cur = null;
            var at = new Pt();
            var from = at;
            closed = false;
            int i = 0;
            char op = 'M';
            float Num()
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == ',' || s[i] == '\n')) i++;
                int st = i;
                if (i < s.Length && s[i] == '-') i++;
                bool dot = false;
                while (i < s.Length && (s[i] >= '0' && s[i] <= '9' || s[i] == '.' && !dot)) dot |= s[i++] == '.';
                return float.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
            }
            while (true)
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == ',' || s[i] == '\n')) i++;
                if (i >= s.Length) return all;
                if (char.IsLetter(s[i])) op = s[i++];
                bool rel = char.IsLower(op);
                Pt Next()
                {
                    float x = Num(), y = Num();
                    return rel ? new Pt(at.X + x, at.Y + y) : new Pt(x, y);
                }
                switch (char.ToUpperInvariant(op))
                {
                    case 'M':
                        at = from = Next();
                        all.Add(cur = new List<Pt> { at });
                        op = rel ? 'l' : 'L';
                        break;
                    case 'L': cur.Add(at = Next()); break;
                    case 'H': { float x = Num(); cur.Add(at = new Pt(rel ? at.X + x : x, at.Y)); break; }
                    case 'V': { float y = Num(); cur.Add(at = new Pt(at.X, rel ? at.Y + y : y)); break; }
                    case 'Q': { Pt q = Next(), t = Next(); Ttf.Curve(cur, at, q, t); at = t; break; }
                    case 'C':
                    {
                        Pt p = Next(), q = Next(), t = Next();
                        for (int k = 1; k <= 8; k++)
                        {
                            float w = k / 8f, u = 1f - w, u3 = u * u * u, m1 = 3f * u * u * w, m2 = 3f * u * w * w, w3 = w * w * w;
                            cur.Add(new Pt(u3 * at.X + m1 * p.X + m2 * q.X + w3 * t.X, u3 * at.Y + m1 * p.Y + m2 * q.Y + w3 * t.Y));
                        }
                        at = t;
                        break;
                    }
                    case 'Z': at = from; closed = true; break;
                    default: throw new FormatException("경로 글자 " + op);
                }
            }
        }

        // ---------------- 글

        /// <summary>글 폭(판 단위).</summary>
        public float Width(string t, float size, bool thin = false)
        {
            float w = 0f;
            for (int i = 0; i < t.Length; i++) w += Pick(Code(t, ref i), thin, out int g).Advance(g);
            return w * size;
        }

        static int Code(string t, ref int i) => char.IsHighSurrogate(t[i]) && i + 1 < t.Length && char.IsLowSurrogate(t[i + 1]) ? char.ConvertToUtf32(t[i], t[++i]) : t[i];

        Ttf Pick(int code, bool thin, out int glyph)
        {
            var from = thin ? narrow : wide;
            foreach (var t in from)
                if ((glyph = t.Glyph(code)) != 0) return t;
            glyph = 0;
            return from[0];
        }

        /// <summary>글 한 줄. align −1 = x 에서 시작, 0 = 가운데, 1 = x 에서 끝. max 를 넘으면 글자 폭을 줄여 맞춤. 돌려주는 값 = 그린 폭.</summary>
        public float Text(float x, float y, float size, string t, uint color = White, int align = 0, float max = 0f, bool thin = false)
        {
            if (string.IsNullOrEmpty(t)) return 0f;
            float w = Width(t, size, thin), k = max > 0f && w > max ? max / w : 1f;
            w *= k;
            float left = align < 0 ? x : align == 0 ? x - w * 0.5f : x - w;
            var shapes = new List<List<Pt>>();
            float pen = 0f;
            var stops = Key >= 0 && !Stops.ContainsKey(Key) ? Stops[Key] = new float[t.Length + 1] : null;
            for (int i = 0; i < t.Length; i++)
            {
                int from = i;
                var font = Pick(Code(t, ref i), thin, out int g);
                int n = shapes.Count;
                font.Outline(g, shapes);
                for (; n < shapes.Count; n++)
                {
                    var s = shapes[n];
                    for (int j = 0; j < s.Count; j++) s[j] = new Pt(s[j].X + pen, s[j].Y);
                }
                if (stops != null)
                    for (int j = from; j <= i; j++) stops[j] = pen;
                pen += font.Advance(g);
            }
            if (stops != null)
            {
                stops[t.Length] = pen;
                for (int i = 0; i < stops.Length; i++) stops[i] = a * (left + stops[i] * size * k) + c * y + e;
            }
            Push(left, y, size, 0f, k);
            Fill(shapes, color);
            Pop();
            Mark(left, y - size * 0.86f, left + w, y + size * 0.1f);
            return w;
        }

        /// <summary>지금 칸이 차지하는 자리에 이 네모를 더함.</summary>
        public void Mark(float x0, float y0, float x1, float y1)
        {
            if (Key < 0) return;
            float ax = a * x0 + c * y0 + e, ay = b * x0 + d * y0 + f, bx = a * x1 + c * y1 + e, by = b * x1 + d * y1 + f;
            if (Spots.TryGetValue(Key, out var r))
            {
                if (bx < r[0] || ax > r[2]) return; // 같은 칸을 떨어진 두 곳에 그리면(일본 예고의 양쪽 노선) 먼저 그린 곳만

                r[0] = Math.Min(r[0], ax); r[1] = Math.Min(r[1], ay); r[2] = Math.Max(r[2], bx); r[3] = Math.Max(r[3], by);
            }
            else Spots[Key] = new[] { ax, ay, bx, by };
        }

        // ---------------- 칠하기

        struct Edge { public float X, Y0, Y1, Slope; public int Dir; }

        readonly List<Edge> edges = new();
        readonly List<KeyValuePair<float, int>> cross = new();

        /// <summary>도형 묶음을 채움(겹친 곳도 한 번만). 점 한 줄을 네 겹으로 나눠 가장자리를 부드럽게 함.</summary>
        void Fill(List<List<Pt>> shapes, uint color)
        {
            edges.Clear();
            float top = float.MaxValue, bottom = float.MinValue;
            foreach (var s in shapes)
                for (int i = 0, n = s.Count; i < n; i++)
                {
                    Pt p = s[i], q = s[i + 1 == n ? 0 : i + 1];
                    float x0 = (a * p.X + c * p.Y + e) * px, y0 = (b * p.X + d * p.Y + f) * py, x1 = (a * q.X + c * q.Y + e) * px, y1 = (b * q.X + d * q.Y + f) * py;
                    if (y0 == y1) continue;
                    int dir = y0 < y1 ? 1 : -1;
                    if (dir < 0) { float t = x0; x0 = x1; x1 = t; t = y0; y0 = y1; y1 = t; }
                    float slope = (x1 - x0) / (y1 - y0);
                    edges.Add(new Edge { X = x0 - y0 * slope, Y0 = y0, Y1 = y1, Slope = slope, Dir = dir });
                    top = Math.Min(top, y0);
                    bottom = Math.Max(bottom, y1);
                }
            if (edges.Count == 0) return;
            const int Sub = 4;
            float thick = Key >= 0 && (Faint >> Key & 1) != 0 ? 0.45f : 1f;
            for (int y = Math.Max(0, (int)Math.Floor(top)), end = Math.Min(H - 1, (int)Math.Floor(bottom)); y <= end; y++)
            {
                int lo = W, hi = -1;
                for (int k = 0; k < Sub; k++)
                {
                    float at = y + (k + 0.5f) / Sub;
                    cross.Clear();
                    foreach (var g in edges)
                        if (at >= g.Y0 && at < g.Y1) cross.Add(new KeyValuePair<float, int>(g.X + g.Slope * at, g.Dir));
                    if (cross.Count < 2) continue;
                    cross.Sort((p, q) => p.Key.CompareTo(q.Key));
                    int wind = 0;
                    float start = 0f;
                    foreach (var h in cross)
                    {
                        int was = wind;
                        wind += h.Value;
                        if (was == 0) start = h.Key;
                        else if (wind == 0) Span(start, h.Key, 1f / Sub, ref lo, ref hi);
                    }
                }
                for (int x = lo; x <= hi; x++)
                {
                    float v = cover[x];
                    cover[x] = 0f;
                    if (v <= 0f) continue;
                    ref uint t = ref Pixels[y * W + x];
                    t = v * thick >= 0.999f ? color : Mix(t, color, Math.Min(v, 1f) * thick);
                }
            }
        }

        void Span(float x0, float x1, float v, ref int lo, ref int hi)
        {
            x0 = Math.Max(0f, x0);
            x1 = Math.Min(W, x1);
            if (x1 <= x0) return;
            int i0 = (int)x0, i1 = Math.Min(W - 1, (int)x1);
            lo = Math.Min(lo, i0);
            hi = Math.Max(hi, i1);
            if (i0 == i1) { cover[i0] += (x1 - x0) * v; return; }
            cover[i0] += (i0 + 1 - x0) * v;
            for (int i = i0 + 1; i < i1; i++) cover[i] += v;
            cover[i1] += (x1 - i1) * v;
        }

        static uint Mix(uint u, uint o, float t)
        {
            uint r = 0;
            for (int s = 0; s < 24; s += 8)
            {
                float p = u >> s & 255, q = o >> s & 255;
                r |= (uint)(p + (q - p) * t + 0.5f) << s;
            }
            return r;
        }
    }
}
