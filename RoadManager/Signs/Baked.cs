using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace RoadManager.Signs
{
    /// <summary>
    /// 게임에 바로 올릴 수 있게 줄이고 압축까지 마친 그림(DXT1, 반씩 줄인 그림 포함, 아래 줄부터). 게임 기능을 쓰지 않아 뒤에서 도는 스레드에서도 만듦.
    /// 칠하기 · 줄이기 · 압축을 화면 스레드에서 하면 판 하나에 50~90ms 멈춤.
    /// </summary>
    internal sealed class Baked
    {
        public readonly int W, H;
        public readonly byte[] Data;
        public Dictionary<int, float[]> Spots;

        /// <param name="px">0xRRGGBB, 위 줄부터. 줄이는 동안 덮어씀. 폭과 높이는 2의 거듭제곱.</param>
        public Baked(uint[] px, int w, int h)
        {
            W = w;
            H = h;
            int need = Size(w, h);
            var old = Interlocked.Exchange(ref spare, null);
            Data = old != null && old.Length == need ? old : new byte[need];
            var block = new uint[16];
            for (int at = 0; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
            {
                for (int y = 0; y < h; y += 4)
                    for (int x = 0; x < w; x += 4, at += 8)
                    {
                        for (int i = 0; i < 16; i++) block[i] = px[(h - 1 - Math.Min(y + i / 4, h - 1)) * w + Math.Min(x + i % 4, w - 1)];
                        Pack(block, Data, at);
                    }
                if (w == 1 && h == 1) return;
                Halve(px, w, h);
            }
        }

        static byte[] spare;

        /// <summary>그림을 만들고 배열은 다음 판이 다시 쓰게 내놓음. 메인 스레드.</summary>
        public Texture2D Texture(string name)
        {
            var t = new Texture2D(W, H, TextureFormat.DXT1, true) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 6 };
            t.LoadRawTextureData(Data);
            t.Apply(false, true);
            spare = Data;
            return t;
        }

        public static void Forget() => spare = null;

        internal static int Size(int w, int h)
        {
            int n = 0;
            while (true)
            {
                n += (w + 3) / 4 * ((h + 3) / 4) * 8;
                if (w == 1 && h == 1) return n;
                w = Math.Max(1, w / 2);
                h = Math.Max(1, h / 2);
            }
        }

        /// <summary>가로세로 반으로(네 점의 평균). 같은 배열에 앞에서부터 덮어씀.</summary>
        internal static void Halve(uint[] px, int w, int h)
        {
            int right = w > 1 ? 1 : 0, down = h > 1 ? w : 0, to = 0;
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                {
                    int i = y * w + x;
                    uint a = px[i], b = px[i + right], c = px[i + down], d = px[i + down + right];
                    px[to++] = ((a & 0xFF00FF) + (b & 0xFF00FF) + (c & 0xFF00FF) + (d & 0xFF00FF) + 0x020002 >> 2 & 0xFF00FF)
                        | ((a & 0xFF00) + (b & 0xFF00) + (c & 0xFF00) + (d & 0xFF00) + 0x0200 >> 2 & 0xFF00);
                }
        }

        /// <summary>4 × 4 점을 8바이트로: 두 끝 색과, 점마다 그 사이 네 단계 중 하나.</summary>
        internal static void Pack(uint[] v, byte[] to, int at)
        {
            uint first = v[0];
            bool flat = true;
            for (int i = 1; i < 16 && flat; i++) flat = v[i] == first;
            int c0, c1 = 0;
            uint bits = 0;
            if (flat) c0 = Short((int)(first >> 16 & 255), (int)(first >> 8 & 255), (int)(first & 255));
            else
            {
                int r0 = 255, g0 = 255, b0 = 255, r1 = 0, g1 = 0, b1 = 0;
                foreach (uint p in v)
                {
                    int r = (int)(p >> 16 & 255), g = (int)(p >> 8 & 255), b = (int)(p & 255);
                    if (r < r0) r0 = r;
                    if (r > r1) r1 = r;
                    if (g < g0) g0 = g;
                    if (g > g1) g1 = g;
                    if (b < b0) b0 = b;
                    if (b > b1) b1 = b;
                }
                // 가장 크게 변하는 색과 거꾸로 움직이는 색은 두 끝을 뒤바꿈(파랑 ↔ 노랑 경계)
                int wr = r1 - r0, wg = g1 - g0, wb = b1 - b0, lead = wg >= wr && wg >= wb ? 8 : wr >= wb ? 16 : 0, mid = lead == 8 ? g0 + g1 : lead == 16 ? r0 + r1 : b0 + b1;
                int cr = 0, cg = 0, cb = 0;
                foreach (uint p in v)
                {
                    int k = (int)(p >> lead & 255) * 2 - mid;
                    cr += k * ((int)(p >> 16 & 255) * 2 - r0 - r1);
                    cg += k * ((int)(p >> 8 & 255) * 2 - g0 - g1);
                    cb += k * ((int)(p & 255) * 2 - b0 - b1);
                }
                if (cr < 0) { int t = r0; r0 = r1; r1 = t; }
                if (cg < 0) { int t = g0; g0 = g1; g1 = t; }
                if (cb < 0) { int t = b0; b0 = b1; b1 = t; }
                c0 = Short(r1, g1, b1);
                c1 = Short(r0, g0, b0);
                // 앞 색이 커야 네 단계로 풀림
                if (c0 < c1) { int t = c0; c0 = c1; c1 = t; }
                if (c0 != c1)
                {
                    int er = Wide(c1 >> 11, 5), eg = Wide(c1 >> 5 & 63, 6), eb = Wide(c1 & 31, 5), dr = Wide(c0 >> 11, 5) - er, dg = Wide(c0 >> 5 & 63, 6) - eg, db = Wide(c0 & 31, 5) - eb;
                    int all = dr * dr + dg * dg + db * db;
                    for (int i = 0; i < 16; i++)
                    {
                        uint p = v[i];
                        int dot = ((int)(p >> 16 & 255) - er) * dr + ((int)(p >> 8 & 255) - eg) * dg + ((int)(p & 255) - eb) * db;
                        // 뒤 색에서 앞 색까지 몇 걸음인지 → 번호(뒤 1 · 3 · 2 · 앞 0)
                        uint n = dot * 6 <= all ? 1u : dot * 6 < all * 3 ? 3u : dot * 6 < all * 5 ? 2u : 0u;
                        bits |= n << i * 2;
                    }
                }
            }
            to[at] = (byte)c0;
            to[at + 1] = (byte)(c0 >> 8);
            to[at + 2] = (byte)c1;
            to[at + 3] = (byte)(c1 >> 8);
            for (int i = 0; i < 4; i++) to[at + 4 + i] = (byte)(bits >> i * 8);
        }

        static int Short(int r, int g, int b) => (r * 31 + 127) / 255 << 11 | (g * 63 + 127) / 255 << 5 | (b * 31 + 127) / 255;

        static int Wide(int v, int bits) => bits == 5 ? v << 3 | v >> 2 : v << 2 | v >> 4;
    }

    /// <summary>그림을 뒤에서 도는 스레드에서 하나씩 만듦. Take 는 메인 스레드에서만 부름.</summary>
    internal static class Oven
    {
        sealed class Work
        {
            public object Key;
            public Func<Baked> Make;
            public Baked Made;
            public Exception Error;
            public int Asked;
            public volatile bool Done;

            public void Run(object _)
            {
                try { Made = Make(); }
                catch (Exception e) { Error = e; }
                Done = true;
            }
        }

        static Work now;

        /// <summary>다 됐으면 그림, 아니면 null(다음 프레임에 다시 물음). 찾는 이가 없어진 그림은 다른 것을 만들 때 버림.</summary>
        public static Baked Take(object key, int frame, Func<Baked> make)
        {
            var w = now;
            if (w != null && w.Key.Equals(key))
            {
                w.Asked = frame;
                if (!w.Done) return null;
                now = null;
                if (w.Error != null) throw new InvalidOperationException("그림을 만들지 못함", w.Error);
                return w.Made;
            }
            if (w != null && (!w.Done || frame - w.Asked <= 1)) return null;
            w = new Work { Key = key, Make = make, Asked = frame };
            ThreadPool.QueueUserWorkItem(w.Run);
            now = w;
            return null;
        }

        public static void Clear() => now = null;
    }
}
