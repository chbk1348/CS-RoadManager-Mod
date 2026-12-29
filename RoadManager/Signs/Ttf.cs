using System;
using System.Collections.Generic;
using System.IO;

namespace RoadManager.Signs
{
    internal struct Pt
    {
        public float X, Y;
        public Pt(float x, float y) { X = x; Y = y; }
    }

    /// <summary>
    /// 글꼴 파일(TrueType 윤곽)에서 글자 모양과 폭을 읽음. 게임 엔진은 파일 글꼴을 못 불러와 직접 읽음. 길이 단위 = 글자 크기 1.
    /// 두 나라 글꼴이 12MB 라 통째로 올리면 큰 도시에서 메모리 청소가 돌아 1초 넘게 멈춤. 쓰는 쪽(16KB)만 그때그때 읽음.
    /// </summary>
    internal sealed class Ttf
    {
        const int Bits = 14;
        readonly string file;
        readonly byte[][] pages;
        readonly int loca, glyf, hmtx, metrics, cmap, cmapFormat, glyphs;
        readonly bool longLoca;
        readonly float unit;

        public Ttf(string path)
        {
            file = path;
            pages = new byte[(int)(new FileInfo(path).Length >> Bits) + 1][];
            int head = 0, hhea = 0, maxp = 0, map = 0;
            for (int i = 0, n = U16(4); i < n; i++)
            {
                int r = 12 + i * 16, at = I32(r + 8);
                switch (U32(r))
                {
                    case 0x68656164: head = at; break;
                    case 0x68686561: hhea = at; break;
                    case 0x6D617870: maxp = at; break;
                    case 0x636D6170: map = at; break;
                    case 0x6C6F6361: loca = at; break;
                    case 0x676C7966: glyf = at; break;
                    case 0x686D7478: hmtx = at; break;
                }
            }
            if (head == 0 || hhea == 0 || maxp == 0 || map == 0 || loca == 0 || glyf == 0 || hmtx == 0) throw new FormatException("글꼴에 필요한 표가 없음");
            unit = 1f / U16(head + 18);
            longLoca = U16(head + 50) != 0;
            metrics = U16(hhea + 34);
            glyphs = U16(maxp + 4);
            for (int i = 0, n = U16(map + 2); i < n; i++)
            {
                int at = map + I32(map + 4 + i * 8 + 4), f = U16(at);
                if (f != 12 && f != 4 || f < cmapFormat) continue;
                cmap = at;
                cmapFormat = f;
            }
            if (cmap == 0) throw new FormatException("글자 번호 표가 없음");
        }

        /// <summary>파일의 i 번째 바이트.</summary>
        byte B(int i) => (pages[i >> Bits] ?? Page(i >> Bits))[i & (1 << Bits) - 1];

        byte[] Page(int n)
        {
            var p = new byte[1 << Bits];
            using (var s = File.OpenRead(file))
            {
                s.Position = (long)n << Bits;
                for (int at = 0, got; at < p.Length && (got = s.Read(p, at, p.Length - at)) > 0;) at += got;
            }
            return pages[n] = p;
        }

        int U16(int i) => B(i) << 8 | B(i + 1);
        int I16(int i) => (short)U16(i);
        uint U32(int i) => (uint)(U16(i) << 16 | U16(i + 2));
        int I32(int i) => (int)U32(i);

        /// <summary>글자의 모양 번호(없으면 0).</summary>
        public int Glyph(int c)
        {
            if (cmapFormat == 12)
            {
                int lo = 0, hi = I32(cmap + 12) - 1;
                while (lo <= hi)
                {
                    int m = (lo + hi) / 2, r = cmap + 16 + m * 12;
                    if (c < I32(r)) hi = m - 1;
                    else if (c > I32(r + 4)) lo = m + 1;
                    else return I32(r + 8) + c - I32(r);
                }
                return 0;
            }
            if (c > 0xFFFF) return 0;
            int x2 = U16(cmap + 6), ends = cmap + 14;
            for (int i = 0; i < x2; i += 2)
            {
                if (c > U16(ends + i)) continue;
                int start = U16(ends + x2 + 2 + i);
                if (c < start) return 0;
                int delta = U16(ends + x2 * 2 + 2 + i), ra = ends + x2 * 3 + 2 + i, off = U16(ra);
                if (off == 0) return c + delta & 0xFFFF;
                int g = U16(ra + off + (c - start) * 2);
                return g == 0 ? 0 : g + delta & 0xFFFF;
            }
            return 0;
        }

        public float Advance(int g) => U16(hmtx + Math.Min(g, metrics - 1) * 4) * unit;

        /// <summary>글자 윤곽을 꺾은선으로(y 는 아래가 +).</summary>
        public void Outline(int g, List<List<Pt>> into) => Add(g, into, unit, 0f, 0f, unit, 0f, 0f, 0);

        void Add(int g, List<List<Pt>> into, float a, float b, float c, float e, float dx, float dy, int depth)
        {
            if (g < 0 || g >= glyphs || depth > 4) return;
            int at = longLoca ? I32(loca + g * 4) : U16(loca + g * 2) * 2, end = longLoca ? I32(loca + g * 4 + 4) : U16(loca + g * 2 + 2) * 2;
            if (at == end) return;
            int p = glyf + at, n = I16(p);
            p += 10;
            if (n < 0)
            {
                int flag;
                do
                {
                    flag = U16(p);
                    int sub = U16(p + 2);
                    p += 4;
                    float ox = 0f, oy = 0f, sx = 1f, xy = 0f, yx = 0f, sy = 1f;
                    if ((flag & 1) != 0) { ox = I16(p); oy = I16(p + 2); p += 4; }
                    else { ox = (sbyte)B(p); oy = (sbyte)B(p + 1); p += 2; }
                    if ((flag & 2) == 0) ox = oy = 0f; // 점 맞추기는 이 글꼴들이 쓰지 않음
                    if ((flag & 8) != 0) { sx = sy = I16(p) / 16384f; p += 2; }
                    else if ((flag & 0x40) != 0) { sx = I16(p) / 16384f; sy = I16(p + 2) / 16384f; p += 4; }
                    else if ((flag & 0x80) != 0) { sx = I16(p) / 16384f; xy = I16(p + 2) / 16384f; yx = I16(p + 4) / 16384f; sy = I16(p + 6) / 16384f; p += 8; }
                    Add(sub, into, a * sx + c * xy, b * sx + e * xy, a * yx + c * sy, b * yx + e * sy, a * ox + c * oy + dx, b * ox + e * oy + dy, depth + 1);
                }
                while ((flag & 0x20) != 0);
                return;
            }
            int ends = p, count = U16(p + (n - 1) * 2) + 1;
            p += n * 2;
            p += 2 + U16(p);
            var on = new byte[count];
            for (int i = 0; i < count;)
            {
                byte f = B(p++);
                int rep = (f & 8) != 0 ? B(p++) : 0;
                for (; rep >= 0; rep--) on[i++] = f;
            }
            var xs = new int[count];
            var ys = new int[count];
            for (int pass = 0; pass < 2; pass++)
            {
                int v = 0, shortBit = pass == 0 ? 2 : 4, same = pass == 0 ? 16 : 32;
                for (int i = 0; i < count; i++)
                {
                    if ((on[i] & shortBit) != 0) { int s = B(p++); v += (on[i] & same) != 0 ? s : -s; }
                    else if ((on[i] & same) == 0) { v += I16(p); p += 2; }
                    if (pass == 0) xs[i] = v;
                    else ys[i] = v;
                }
            }
            Pt At(int i) => new(a * xs[i] + c * ys[i] + dx, -(b * xs[i] + e * ys[i] + dy));
            for (int k = 0, first = 0; k < n; k++)
            {
                int last = U16(ends + k * 2), m = last - first + 1;
                if (m >= 2)
                {
                    var line = new List<Pt>(m * 3);
                    int s = 0;
                    while (s < m && (on[first + s] & 1) == 0) s++;
                    Pt from;
                    if (s < m) from = At(first + s);
                    else { s = 0; from = Mid(At(first), At(last)); s = -1; }
                    line.Add(from);
                    var cur = from;
                    Pt? ctrl = null;
                    for (int j = 1; j <= m; j++)
                    {
                        int i = first + (s + j + m) % m;
                        var q = At(i);
                        if ((on[i] & 1) != 0)
                        {
                            if (ctrl != null) Curve(line, cur, ctrl.Value, q);
                            else line.Add(q);
                            cur = q;
                            ctrl = null;
                            continue;
                        }
                        if (ctrl != null)
                        {
                            var mid = Mid(ctrl.Value, q);
                            Curve(line, cur, ctrl.Value, mid);
                            cur = mid;
                        }
                        ctrl = q;
                    }
                    if (ctrl != null) Curve(line, cur, ctrl.Value, from);
                    into.Add(line);
                }
                first = last + 1;
            }
        }

        static Pt Mid(Pt a, Pt b) => new((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);

        internal static void Curve(List<Pt> into, Pt a, Pt c, Pt b)
        {
            const int n = 5;
            for (int i = 1; i <= n; i++)
            {
                float t = i / (float)n, u = 1f - t;
                into.Add(new Pt(u * u * a.X + 2f * u * t * c.X + t * t * b.X, u * u * a.Y + 2f * u * t * c.Y + t * t * b.Y));
            }
        }
    }
}
