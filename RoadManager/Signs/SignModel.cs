using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CSModernUX;
using UnityEngine;

namespace RoadManager.Signs
{
    /// <summary>
    /// 안내판 하나의 모양: 블렌더에서 뽑은 부품(Models/sign.bin, _design/Road-Sign/model/export.py)을 길 폭에 맞춰 늘려 잇고, 판 앞면은 글을 그린 그림을 붙임.
    /// 모양 좌표: 원점 = 기둥 발(문형은 길 가운데), 앞(−Z) = 다가오는 차, 오른쪽(+X) = 차가 가는 쪽의 오른쪽. 메인 스레드 전용.
    /// </summary>
    internal sealed partial class SignModel
    {
        struct Part { public Vector3[] V, N; public Vector2[] U; public int[] T; }

        internal struct Panel { public Plate Plate; public float Width, X, Y, Z; public Texture2D Face; public Material Look; public Mesh Mesh; public Dictionary<int, float[]> Spots; }

        public Mesh Near, Far;
        public Panel[] Panels;
        /// <summary>모양을 정한 값(길 폭 · 차로). 자리만 바뀌면 다시 만들지 않음.</summary>
        float[] shape;

        static Dictionary<string, Part> parts;
        static Material frame;
        static Texture2D skin, flatXys, flatAci, litAci;
        /// <summary>한국 · 일본 · 로마자 글꼴. 뒤에서 도는 스레드도 읽으므로 셋을 한 번에 갈아 끼움.</summary>
        static Ttf[] fonts;
        static string fontDir;

        // ---------------- 자료

        static string Folder(string sub) => Path.Combine(CSModernModBase.Folder() ?? throw new IOException("모드 폴더를 찾지 못함"), sub);

        internal static string ModelFile(string name) => Path.Combine(Folder("Models"), name);

        internal static bool Load()
        {
            if (frame != null) return true;
            Material look = null;
            for (uint i = 0, n = (uint)PrefabCollection<PropInfo>.LoadedCount(); i < n && look == null; i++)
            {
                var p = PrefabCollection<PropInfo>.GetLoaded(i);
                if (p?.m_material != null && p.m_material.shader.name == "Custom/Props/Prop/Default") look = p.m_material;
            }
            if (look == null) throw new InvalidOperationException("빌려 쓸 게임 소품 재질이 없음");
            parts = Read(File.ReadAllBytes(Path.Combine(Folder("Models"), "sign.bin")));
            skin = new Texture2D(2, 2, TextureFormat.RGB24, true) { name = "안내판 금속" };
            if (!skin.LoadImage(File.ReadAllBytes(Path.Combine(Folder("Models"), "sign.png")))) throw new IOException("sign.png");
            // 평평한 면 · 반사 거의 없음 / 불투명 · 색 바꿈 없음 · 스스로 빛나지 않음(대중교통 신호기와 같은 값)
            flatXys = Flat(0.5f, 0.5f, 0.95f);
            flatAci = Flat(0f, 1f, 0f);
            litAci = Flat(0f, 1f, 1f);
            frame = Look(look, skin);
            return true;
        }

        static Texture2D Flat(float r, float g, float b)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGB24, false, true) { name = "안내판 바탕" };
            Color c = default;
            c.r = r;
            c.g = g;
            c.b = b;
            c.a = 1f;
            var all = new Color[16];
            for (int i = 0; i < 16; i++) all[i] = c;
            t.SetPixels(all);
            t.Apply(false, true);
            return t;
        }

        static Material Look(Material source, Texture tex)
        {
            var m = new Material(source) { name = "안내판", mainTexture = tex, color = Color.white };
            m.SetTexture("_XYSMap", flatXys);
            m.SetTexture("_ACIMap", flatAci);
            return m;
        }

        /// <summary>같은 재질에 다른 그림(시설물).</summary>
        internal static Material Skin(Texture tex)
        {
            Load();
            return Look(frame, tex);
        }

        internal static Dictionary<string, int> PartSizes(byte[] data)
        {
            var d = new Dictionary<string, int>();
            foreach (var p in Read(data)) d[p.Key] = p.Value.T.Length / 3;
            return d;
        }

        static Dictionary<string, Part> Read(byte[] data)
        {
            var d = new Dictionary<string, Part>();
            var r = new BinaryReader(new MemoryStream(data));
            for (int i = 0, n = r.ReadInt32(); i < n; i++)
            {
                string name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
                int nv = r.ReadInt32(), nt = r.ReadInt32();
                var p = new Part { V = new Vector3[nv], N = new Vector3[nv], U = new Vector2[nv], T = new int[nt] };
                for (int k = 0; k < nv; k++)
                {
                    p.V[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    p.N[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    p.U[k] = new Vector2(r.ReadSingle(), r.ReadSingle());
                }
                for (int k = 0; k < nt; k++) p.T[k] = r.ReadInt32();
                d[name] = p;
            }
            if (r.BaseStream.Position != data.Length) throw new IOException("안내판 부품 길이가 안 맞음");
            return d;
        }

        static Ttf[] Fonts()
        {
            var f = fonts;
            if (f != null) return f;
            string dir = fontDir ??= Folder("Fonts");
            return fonts = new[] { new Ttf(Path.Combine(dir, "NotoSansKR.ttf")), new Ttf(Path.Combine(dir, "NotoSansJP.ttf")), new Ttf(Path.Combine(dir, "BarlowSemiCondensed.ttf")) };
        }

        /// <summary>판을 그릴 때만 쓰는 글꼴 · 점 배열 · 모양 목록을 버림.</summary>
        public static void DropFonts()
        {
            fonts = null;
            scratch = null;
            Painter.Forget();
            Baked.Forget();
        }

        public static void Release()
        {
            Oven.Clear();
            DropFonts();
            parts = null;
            foreach (var o in new UnityEngine.Object[] { frame, skin, flatXys, flatAci, litAci })
                if (o != null) UnityEngine.Object.Destroy(o);
            frame = null;
            skin = flatXys = flatAci = litAci = null;
        }

        // ---------------- 앞면

        public static Painter Paint(Plate p, bool korean, int width, int tall = 0, int faint = 0)
        {
            var all = Fonts();
            Ttf kr = all[0], jp = all[1], latin = all[2];
            var a = new Painter(p.W, p.H, width, korean ? new[] { kr, jp } : new[] { jp, kr }, korean ? new[] { latin, kr, jp } : new[] { latin, jp, kr }, p.Ground, tall) { Faint = faint };
            p.Draw(a);
            return a;
        }

        /// <summary>길 위에 세울 판의 앞면. 높이도 2의 거듭제곱으로 늘여 칠함.</summary>
        internal static Baked Bake(Plate p, bool korean, int width)
        {
            var a = Paint(p, korean, width, Pot((int)Math.Round(width * p.H / p.W)));
            var b = new Baked(a.Pixels, a.W, a.H) { Spots = a.Spots };
            a.Done();
            return b;
        }

        /// <summary>뒤에서 도는 스레드에 맡김(다 될 때까지 null). 모드 폴더는 여기서 미리 찾아 둠.</summary>
        internal static Baked Later(object key, Func<Baked> make)
        {
            fontDir ??= Folder("Fonts");
            return Oven.Take(key, Time.frameCount, make);
        }

        /// <summary>미리보기 그림(보일 크기 그대로).</summary>
        public static Texture2D Picture(Painter a)
        {
            var t = new Texture2D(a.W, a.H, TextureFormat.RGB24, false) { name = "안내판 앞면", wrapMode = TextureWrapMode.Clamp, anisoLevel = 6 };
            Bands(t, a.Pixels);
            a.Done();
            t.Apply(false, false);
            return t;
        }

        /// <summary>바탕이 비치는 그림(보일 크기 그대로라 줄인 그림을 안 만듦): 검정 바탕과 흰 바탕에 그려 견줘 비치는 정도를 얻음.</summary>
        public static Texture2D Clear(Plate p, bool korean, int width)
        {
            p.Ground = 0;
            var a = Paint(p, korean, width);
            p.Ground = Painter.White;
            var b = Paint(p, korean, width);
            var c = new Color32[a.W * a.H];
            for (int i = 0; i < c.Length; i++) c[(a.H - 1 - i / a.W) * a.W + i % a.W] = Seen(a.Pixels[i], b.Pixels[i]);
            a.Done();
            b.Done();
            var t = new Texture2D(a.W, a.H, TextureFormat.ARGB32, false) { name = "노선 표시", wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(c);
            t.Apply(false, true);
            return t;
        }

        /// <summary>검정 바탕 위 색(on0)과 흰 바탕 위 색(on1)에서 본래 색과 비침.</summary>
        internal static Color32 Seen(uint on0, uint on1)
        {
            int alpha = 255 - Mathf.Clamp((int)(on1 >> 8 & 255) - (int)(on0 >> 8 & 255), 0, 255);
            var c = new Color32 { a = (byte)alpha };
            if (alpha == 0) return c;
            c.r = (byte)Mathf.Min(255, (int)(on0 >> 16 & 255) * 255 / alpha);
            c.g = (byte)Mathf.Min(255, (int)(on0 >> 8 & 255) * 255 / alpha);
            c.b = (byte)Mathf.Min(255, (int)(on0 & 255) * 255 / alpha);
            return c;
        }

        /// <summary>가까운 2의 거듭제곱(줄여도 0.83배까지). 압축한 그림은 반씩 줄인 그림들도 4점 단위라야 올라가서, 다른 크기면 멀리서 쓰는 그림이 빠지고 오류가 쌓임.</summary>
        internal static int Pot(int n)
        {
            int up = Up(n);
            return n <= up * 0.6f ? up / 2 : up;
        }

        /// <summary>n 이상인 2의 거듭제곱(4부터).</summary>
        internal static int Up(int n)
        {
            int up = 4;
            while (up < n) up *= 2;
            return up;
        }

        /// <summary>점 배열(위 줄부터)을 그림(아래 줄부터)에 열여섯 줄씩 옮김. 한꺼번에 옮기면 점마다 4바이트짜리 큰 배열이 한 벌 더 듦.</summary>
        static void Bands(Texture2D t, uint[] px)
        {
            int wide = t.width, tall = t.height;
            Color32[] c = null;
            for (int from = 0; from < tall; from += 16)
            {
                int n = Mathf.Min(16, tall - from);
                if (c == null || c.Length != wide * n) c = new Color32[wide * n];
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0, to = y * wide, top = (tall - 1 - from - y) * wide; x < wide; x++)
                    {
                        uint v = px[top + x];
                        c[to + x].r = (byte)(v >> 16);
                        c[to + x].g = (byte)(v >> 8);
                        c[to + x].b = (byte)v;
                        c[to + x].a = 255;
                    }
                }
                t.SetPixels32(0, from, wide, n, c);
            }
        }

        /// <summary>점 배열을 다른 크기로 늘리거나 줄임(위 줄부터).</summary>
        internal static uint[] Stretch(uint[] px, int w, int h, int wide, int tall)
        {
            var c = new uint[wide * tall];
            var left = new int[wide];
            var mix = new int[wide];
            for (int x = 0; x < wide; x++) left[x] = Between(x, wide, w, out mix[x]);
            for (int y = 0, to = 0; y < tall; y++)
            {
                int top = Between(y, tall, h, out int down) * w, next = down == 0 ? top : top + w;
                for (int x = 0; x < wide; x++)
                {
                    int a = left[x], k = mix[x];
                    uint v = px[top + a];
                    if (k > 0) v = Blend(v, px[top + a + 1], k);
                    if (down > 0) v = Blend(v, k > 0 ? Blend(px[next + a], px[next + a + 1], k) : px[next + a], down);
                    c[to++] = v;
                }
            }
            return c;
        }

        /// <summary>to 점으로 늘리거나 줄인 그림의 i 번째 점이 원래 count 점의 어디인지: 앞 점 번호와 다음 점을 섞는 몫(0~255).</summary>
        internal static int Between(int i, int to, int count, out int next)
        {
            float at = Mathf.Clamp((i + 0.5f) * count / to - 0.5f, 0f, count - 1f);
            int a = (int)at;
            next = a >= count - 1 ? 0 : (int)((at - a) * 256f);
            return a;
        }

        /// <summary>두 색(0xRRGGBB)을 섞음. k = b 의 몫(0~256).</summary>
        internal static uint Blend(uint a, uint b, int k)
        {
            uint n = (uint)k, m = 256 - n;
            return ((a & 0xFF00FF) * m + (b & 0xFF00FF) * n >> 8 & 0xFF00FF) | ((a & 0x00FF00) * m + (b & 0x00FF00) * n >> 8 & 0x00FF00);
        }

        // ---------------- 판 놓기

        /// <summary>표지와 보조판 사이(m).</summary>
        internal const float SubGap = 0.02f;

        /// <summary>안내판에 달 판들과 자리. 판 폭은 표준 폭과 차로 묶음 폭의 92% 가운데 작은 쪽.</summary>
        internal static Panel[] Arrange(Sign s)
        {
            const float Low = 5.2f;
            if (Faces.Post(s.Kind)) return new[] { new Panel { Plate = Faces.Post(s.Text[0], Faces.Korean(s.Kind)), Width = 0.6f, Y = 1.1f, Z = -0.065f } };
            if (s.Kind == Kind.KrOut)
            {
                var p = Faces.KrOut(Reading.Shown(s), s.ExitLeft);
                return new[] { new Panel { Plate = p, Width = p.Meters, Y = 1.5f + Lift(s), Z = -0.1f } };
            }
            if (Faces.Small(s.Kind))
            {
                // 판 아래까지 1.8m, 일본 도로명은 사람 머리 위로
                var p = Faces.Notice(s.Kind) ? Faces.Notice(s.Text[0]) : Faces.JpStreet(Reading.Shown(s));
                var main = new Panel { Plate = p, Width = p.Meters, Y = (Faces.Notice(s.Kind) ? 1.8f : 2.5f) + Lift(s), Z = -0.065f };
                // 길이 끊겨 거리를 모르면 적을 것이 없어 안 닮
                if (s.Sub == 0 || s.Distance <= 0) return new[] { main };
                // 보조판이 아래 높이를 지키고 표지가 그만큼 올라감
                var b = Faces.Sub(Faces.Korean(s.Kind), s.Sub == 2, s.DistanceText);
                var under = new Panel { Plate = b, Width = b.Meters, Y = main.Y, Z = main.Z };
                main.Y += b.Tall(b.Meters) + SubGap;
                return new[] { main, under };
            }
            if (Faces.Led(s.Kind)) return Screen(s);
            if (!Faces.Gantry(s.Kind)) return Mast(s, s.Room);
            var f = Reading.Shown(s);
            var list = new List<Panel>();
            float w = s.LaneR - s.LaneL, lane = w / Mathf.Max(1, s.Lanes);
            Panel Hang(Plate p, float from, float to, float max = float.MaxValue)
            {
                float room = (to - from) * 0.92f, wide = Mathf.Min(p.Meters, Mathf.Min(room, max));
                return new Panel { Plate = p, Width = wide, X = (from + to) * 0.5f, Y = Low, Z = -0.33f };
            }
            bool kor = s.Kind == Kind.KrGantry;
            // 한국은 지명 없이 노선 번호만 적어도 보임
            bool exit = kor ? f[9].Length > 0 || f[7].Length > 0 && f[8].Length > 0 : f[3].Length > 0 || f[5].Length > 0 || f[1].Length > 0;
            bool through = kor ? f[3].Length > 0 || f[1].Length > 0 && f[2].Length > 0 : f[8].Length > 0 || f[10].Length > 0;
            // 갈라지는 쪽 = 바깥 차로 하나(차가 가는 쪽에서 기둥이 서는 쪽). 일본은 판이 넓어 묶음을 반으로
            int outer = !exit ? 0 : !through ? s.Lanes : kor ? 1 : Mathf.Max(1, s.Lanes / 2);
            float laneL = s.LaneL, laneR = s.LaneR;
            if (exit && through && s.Lanes == 1)
            {
                // 한 차로 연결로: 두 판을 갓길까지 써서 나란히
                laneL = s.PostL + 0.3f;
                laneR = s.PostR - 0.3f;
                lane = (laneR - laneL) * 0.5f;
                outer = 1;
            }
            bool left = s.ExitLeft;
            float cut = left ? laneL + outer * lane : laneR - outer * lane;
            if (outer > 0 || exit && !through)
            {
                float from = left ? laneL : cut, to = left ? cut : laneR;
                if (kor && to - from < 4.6f) { if (left) from = Mathf.Max(from - 1f, s.PostL + 0.3f); else to = Mathf.Min(to + 1f, s.PostR - 0.3f); } // 갓길 위까지, 기둥 안에서
                var p = Hang(kor ? Faces.KrExit(f, 7, false, s.Shown, left, 11) : Faces.JpGore(f, !left), from, to);
                list.Add(p);
                if (kor && (f[5].Length > 0 || f[6].Length > 0))
                {
                    var t = Faces.KrTag(f, 5);
                    float tw = p.Width * t.W / 300f;
                    list.Add(new Panel { Plate = t, Width = tw, X = p.X + (p.Width - tw) * (left ? -0.5f : 0.5f), Y = p.Y + p.Plate.Tall(p.Width) + 0.07f, Z = p.Z });
                }
            }
            if (through || !exit)
            {
                float from = left ? cut : laneL, to = left ? laneR : cut;
                int n = Mathf.Clamp(s.Lanes - outer, 1, 6);
                list.Add(Hang(kor ? Faces.KrLane(f, n) : Faces.JpThrough(f), from, to, kor ? n * 3.6f : float.MaxValue));
            }
            if (!kor && (f[12].Length > 0 || f[13].Length > 0))
            {
                // 두 판 사이가 비면 그 사이, 좁으면 판 위
                var t = Faces.JpTag(f, s.Shown);
                float tall = 0f, mid = 0f, gap = 0f;
                foreach (var p in list) { tall = Mathf.Max(tall, p.Plate.Tall(p.Width)); mid += p.X / list.Count; }
                if (list.Count == 2)
                {
                    Panel a = list[0].X < list[1].X ? list[0] : list[1], b = list[0].X < list[1].X ? list[1] : list[0];
                    float l = a.X + a.Width * 0.5f, r = b.X - b.Width * 0.5f;
                    gap = r - l;
                    mid = (l + r) * 0.5f;
                }
                list.Add(new Panel { Plate = t, Width = t.Meters, X = mid, Y = gap > t.Meters + 0.5f ? Low + tall * 0.75f - 0.33f : Low + tall + 0.10f, Z = -0.33f });
            }
            return list.ToArray();
        }

        /// <summary>전광판: 깊은 상자(첫 판)와 그 앞의 화면. 좁은 길에서는 통째로 줄임.</summary>
        static Panel[] Screen(Sign s)
        {
            const float Rim = 0.12f, Box = 0.35f;
            bool kor = Faces.Korean(s.Kind), gantry = Faces.Gantry(s.Kind);
            var face = Leds.Face(s.Kind, null);
            float w = face.Meters + Rim * 2f, h = face.Tall(face.Meters) + Rim * 2f, k = Mathf.Min(1f, (gantry ? (s.LaneR - s.LaneL) * 0.92f : s.Room) / w);
            // 밑면 높이: 한국 고속도로 6m(지침), 나머지는 다른 안내판과 같게
            float x = gantry ? (s.LaneL + s.LaneR) * 0.5f : (s.Left ? 1f : -1f) * (w * k * 0.5f + SignTool.PanelGap), y = gantry ? kor ? 6f : 5.2f : 5.2f + Lift(s), z = (gantry ? -0.33f : -0.30f) - Box;
            var box = new Plate { W = w * 100f, H = h * 100f, Ground = kor ? 0x2B2F33u : 0x5B433Du, Meters = w, Deep = Box, Draw = _ => { } };
            return new[]
            {
                new Panel { Plate = box, Width = w * k, X = x, Y = y, Z = z },
                new Panel { Plate = face, Width = face.Meters * k, X = x, Y = y + Rim * k, Z = z - 0.012f },
            };
        }

        /// <summary>길이 발치보다 높은 만큼(m). 판 높이는 길에서 재야 차가 지나감.</summary>
        static float Lift(Sign s) => Mathf.Max(0f, s.FootL);

        /// <summary>기둥 하나의 양쪽: 나가는 쪽 판, 그 위 바깥쪽 끝에 이름판, 반대쪽에 곧은 쪽 판. 길이 발치보다 높으면 그만큼 올림.</summary>
        static Panel[] Twin(Sign s)
        {
            const float Gap = 1.1f; // 사진에서 판 폭의 0.3배
            var f = Reading.Shown(s);
            bool kor = Faces.Korean(s.Kind);
            float side = s.Left ? -1f : 1f, low = 5f + Lift(s);
            var off = kor ? Faces.KrOff(f, !s.Left) : Faces.JpGore(f, !s.Left);
            float scale = (kor ? off.Meters : 4f) / off.W, wide = off.W * scale;
            var list = new List<Panel> { new() { Plate = off, Width = wide, X = side * (Gap + wide * 0.5f), Y = low, Z = -0.30f } };
            if (kor ? f[5].Length > 0 || f[6].Length > 0 : f[12].Length > 0 || f[13].Length > 0)
            {
                var tag = kor ? Faces.KrTag(f, 5) : Faces.JpTag(f, "");
                float w = Mathf.Min(wide, tag.W * scale);
                list.Add(new Panel { Plate = tag, Width = w, X = side * (Gap + wide - w * 0.5f), Y = low + off.Tall(wide) + 5f * scale, Z = -0.30f });
            }
            if (kor ? f[3].Length > 0 : f[8].Length > 0 || f[10].Length > 0)
            {
                var on = kor ? Faces.KrAlong(f) : Faces.JpThrough(f);
                float w = on.W * scale;
                list.Add(new Panel { Plate = on, Width = w, X = -side * (Gap + w * 0.5f), Y = low, Z = -0.30f });
            }
            return list.ToArray();
        }

        /// <summary>기둥에서 차로 위로 나온 판(첫 판이 가장 큼). 이름판은 그 위 바깥쪽 끝에, 거리표는 줄마다 한 장씩 쌓음. room = 판 폭 상한.</summary>
        internal static Panel[] Mast(Sign s, float room)
        {
            if (Faces.Twin(s.Kind)) return Twin(s);
            if (Faces.Small(s.Kind)) return Arrange(s);
            var f = Reading.Shown(s);
            var list = new List<Panel>();
            float y = 5f + Lift(s), scale = 0f;
            void Put(Plate p)
            {
                if (scale == 0f) scale = Mathf.Min(p.Meters, room) / p.W;
                float w = p.W * scale;
                if (list.Count > 0) w = Mathf.Min(w, list[0].Width); // 거리까지 적은 일본 이름판이 아래 판보다 길어지지 않게
                float x = w * 0.5f + SignTool.PanelGap;
                list.Add(new Panel { Plate = p, Width = w, X = s.Left ? x : -x, Y = y, Z = -0.30f });
                y += p.Tall(w) + 5f * scale;
            }
            switch (s.Kind)
            {
                case Kind.KrGuide: Put(Faces.KrGuide(f, s.Blue, s.Shown)); break;
                case Kind.JpGuide: Put(Faces.JpGuide(f)); break;
                case Kind.JpAhead: Put(Faces.JpAhead(f, s.Shown)); break;
                case Kind.KrEntry: Put(Faces.KrEntry(f)); break;
                case Kind.JpEnter: Put(Faces.JpEnter(f)); break;
                case Kind.KrOut: Put(Faces.KrOut(f, s.ExitLeft)); break;
                case Kind.KrExitPole:
                    Put(Faces.KrExit(f, 7, false, s.Shown, s.ExitLeft, 11));
                    if (f[5].Length > 0 || f[6].Length > 0) Put(Faces.KrTag(f, 5));
                    break;
                case Kind.JpExitPole:
                    Put(Faces.JpGore(f, !s.ExitLeft));
                    if (f[12].Length > 0 || f[13].Length > 0) Put(Faces.JpTag(f, s.Shown));
                    break;
                case Kind.KrFork:
                    Put(Faces.KrFork(f, s.Shown));
                    if (f[10].Length > 0 || f[11].Length > 0) Put(Faces.KrTag(f, 10));
                    break;
                case Kind.KrRest: Put(Faces.KrRest(f, s.Shown, s.ExitLeft)); break;
                case Kind.JpRest:
                    Put(Faces.JpRestName(f, s.Shown));
                    Put(Faces.JpRest(f));
                    break;
                case Kind.KrToll: Put(Faces.KrToll(f, s.Shown)); break;
                case Kind.JpToll: Put(Faces.JpToll(f, s.Shown)); break;
                case Kind.KrStreet: Put(Faces.KrStreet(f)); break;
                case Kind.KrRoads: Put(Faces.KrRoads(f)); break;
                case Kind.KrMiles: Put(Faces.KrMiles(f, s.To)); break;
                case Kind.KrAhead:
                    Put(Faces.KrExit(f, 0, true, s.Shown, s.ExitLeft));
                    if (f[6].Length > 0 || f[7].Length > 0) Put(Faces.KrTag(f, 6));
                    break;
                default:
                    for (int i = s.To.Length - 1; i >= 0; i--)
                        if (f[i * 6 + 3].Length > 0 || i == 0 && list.Count == 0) list.Add(new Panel { Plate = Faces.JpMile(f, i, s.To[i].Distance), Z = -0.30f });
                    // 노선 이름이 있는 줄만 넓고, 기둥에서 먼 쪽 끝을 맞춤
                    float most = 0f;
                    foreach (var p in list) most = Mathf.Max(most, p.Plate.Meters);
                    scale = Mathf.Min(most, room) / most;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var p = list[i];
                        p.Width = p.Plate.Meters * scale;
                        p.X = (most * scale - p.Width * 0.5f + SignTool.PanelGap) * (s.Left ? 1f : -1f);
                        p.Y = y;
                        y += p.Plate.Tall(p.Width) + 0.05f * scale;
                        list[i] = p;
                    }
                    break;
            }
            if (s.Etc && Faces.Etc(s.Kind))
            {
                // 사진처럼 큰 판의 윗변에 맞춰 기둥 옆에
                var p = Faces.JpEtc();
                float w = p.Meters, x = w * 0.5f + 0.2f;
                list.Add(new Panel { Plate = p, Width = w, X = s.Left ? -x : x, Y = list[0].Y + list[0].Plate.Tall(list[0].Width) - p.Tall(w), Z = -0.30f });
            }
            return list.ToArray();
        }

        // ---------------- 뼈대

        sealed class Shape
        {
            public readonly List<Vector3> V = new(), N = new();
            public readonly List<Vector2> U = new();
            public readonly List<int> T = new();
            public bool Rough;

            public void Clear()
            {
                V.Clear();
                N.Clear();
                U.Clear();
                T.Clear();
            }

            /// <summary>부품을 배율 → 회전 → 자리 차례로 놓음. stretch = 팔(x 1 뒤)만, rise = 기둥(높이 1 부근)만 늘림.</summary>
            public void Add(string name, Vector3 at, Quaternion turn, Vector3 scale, float stretch = 0f, float rise = 0f)
            {
                var p = parts[Rough ? name + "_far" : name];
                int b = V.Count;
                bool flip = scale.x * scale.y * scale.z < 0f;
                var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
                for (int i = 0; i < p.V.Length; i++)
                {
                    var v = p.V[i];
                    if (v.x > 1f) v.x += stretch;
                    if (rise != 0f && v.y > 0.99f) v.y += rise;
                    V.Add(at + turn * Vector3.Scale(v, scale));
                    N.Add((turn * Vector3.Scale(p.N[i], inv)).normalized);
                    U.Add(p.U[i]);
                }
                for (int i = 0; i < p.T.Length; i += 3)
                {
                    T.Add(b + p.T[i]);
                    T.Add(b + p.T[flip ? i + 2 : i + 1]);
                    T.Add(b + p.T[flip ? i + 1 : i + 2]);
                }
            }

            /// <summary>길이 1 짜리 막대를 두 점 사이에. a · b = 그 밖의 두 축 배율.</summary>
            public void Bar(string name, Vector3 from, Vector3 to, float a, float b = 0f)
            {
                var d = to - from;
                float len = d.magnitude;
                if (len < 1e-3f) return;
                d /= len;
                // 오른쪽(+X) → d 로 돌리는 회전. 게임 함수를 안 써 게임 밖 검사에서도 같음
                var q = d.x < -0.9999f ? new Quaternion(0f, 0f, 1f, 0f) : new Quaternion(0f, -d.z, d.y, 1f + d.x);
                float k = 1f / Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
                Add(name, from, new Quaternion(q.x * k, q.y * k, q.z * k, q.w * k), new Vector3(len, a, b > 0f ? b : a));
            }

            /// <summary>옆에서 본 볼록한 모양(xy)을 앞뒤로 뽑은 콘크리트 덩이.</summary>
            public void Prism(Vector2[] side, float z0, float z1)
            {
                float area = 0f;
                int c = side.Length;
                for (int i = 0; i < c; i++) area += side[i].x * side[(i + 1) % c].y - side[(i + 1) % c].x * side[i].y;
                if (area < 0f) System.Array.Reverse(side);
                void Face(Vector3 normal, params Vector3[] q)
                {
                    int b = V.Count;
                    foreach (var p in q)
                    {
                        V.Add(p);
                        N.Add(normal);
                        U.Add(new Vector2(3.5f / 8f, 0.6f)); // 넷째 칸 = 콘크리트
                    }
                    for (int i = 1; i + 1 < q.Length; i++) { T.Add(b); T.Add(b + i); T.Add(b + i + 1); }
                }
                var front = new Vector3[c];
                var back = new Vector3[c];
                for (int i = 0; i < c; i++)
                {
                    Vector2 a = side[i], b = side[(i + 1) % c], d = (b - a).normalized;
                    front[c - 1 - i] = new Vector3(a.x, a.y, z0);
                    back[i] = new Vector3(a.x, a.y, z1);
                    Face(new Vector3(d.y, -d.x, 0f), new Vector3(a.x, a.y, z0), new Vector3(b.x, b.y, z0), new Vector3(b.x, b.y, z1), new Vector3(a.x, a.y, z1));
                }
                Face(Vector3.back, front);
                Face(Vector3.forward, back);
            }

            public Mesh Mesh()
            {
                var m = new Mesh { name = "안내판" };
                m.SetVertices(V);
                m.SetNormals(N);
                m.SetUVs(0, U);
                m.SetTriangles(T, 0);
                m.RecalculateTangents();
                m.RecalculateBounds();
                m.UploadMeshData(true); // 그리기만 하므로 메모리 쪽 사본은 버림
                return m;
            }
        }

        static readonly Quaternion Still = Quaternion.identity;

        static Vector3 P(float x, float y, float z = 0f) => new(x, y, z);

        static void Over(Shape s, Sign sign, Panel[] all)
        {
            const float Arm = 0.085f, Axis = -0.02f;
            // 양쪽에 다는 기둥은 굵고(사진에서 판 폭의 0.12배) 팔이 판 뒤에서 끝남
            bool twin = Faces.Twin(sign.Kind);
            float thick = twin ? 1.4f : 1f, end = twin ? -0.15f : 0.28f;
            var p = all[0];
            float tall = p.Plate.Tall(p.Width), under = p.Y + 0.06f;
            // 폭이 같은 판(거리표)은 한 덩어리로 받침
            foreach (var q in all)
                if (q.Width == p.Width) tall = q.Y + q.Plate.Tall(q.Width) - p.Y;
            float top = p.Y + tall + 0.30f;
            var girth = P(thick, 1f, thick);
            Shelf(s, sign, 0.6f, 0.6f);
            s.Add("foot", Vector3.zero, Still, girth);
            s.Add("pole", Vector3.zero, Still, girth, 0f, top - 1f);
            if (!s.Rough) s.Add("door", Vector3.zero, Still, girth);
            foreach (float k in new[] { 0.22f, 0.78f })
            {
                float y = p.Y + tall * k;
                // 한쪽 팔은 판 바깥 끝을 조금 지나서 끝남
                foreach (var q in all)
                {
                    if (Mathf.Abs(q.Y - p.Y) > 0.01f) continue;
                    s.Add("arm", P(0f, y, Axis), Still, P(Mathf.Sign(q.X) * thick, 1f, 1f), (Mathf.Abs(q.X) + q.Width * 0.5f + end) / thick - 2f);
                    foreach (float x in Columns(q)) Hang(s, P(q.X + x, y, Axis), Arm, -0.221f);
                }
            }
            // 위에 얹은 판의 형강은 아래 판 뒤로 이어짐
            foreach (var q in all)
            {
                if (q.Plate.Glow) continue;
                if (!twin && q.X * p.X < 0f)
                {
                    // 기둥 반대쪽에 덧단 판: 짧은 팔 하나
                    float y = q.Y + q.Plate.Tall(q.Width) * 0.5f;
                    s.Add("arm", P(0f, y, Axis), Still, P(Mathf.Sign(q.X), 1f, 1f), Mathf.Abs(q.X) + q.Width * 0.5f - 0.1f - 2f);
                    foreach (float x in Columns(q)) Hang(s, P(q.X + x, y, Axis), Arm, -0.221f);
                    Back(s, q, q.Y + 0.06f, q.Y + q.Plate.Tall(q.Width) - 0.06f, -0.247f);
                    continue;
                }
                if (Mathf.Abs(q.Y - p.Y) < 0.01f) under = q.Y + 0.06f;
                Back(s, q, under, q.Y + q.Plate.Tall(q.Width) - 0.06f, -0.247f);
                under = q.Y + q.Plate.Tall(q.Width) - 0.3f;
            }
        }

        /// <summary>고가 옆면에 붙인 콘크리트 받침(윗면 = 길 높이). 한쪽이면 바깥으로 갈수록 얇고, 두 길 사이면 양쪽에 걸침. out · deep = 기둥 바깥 · 앞뒤 여유.</summary>
        static void Shelf(Shape s, Sign sign, float outer, float deep)
        {
            float l = sign.Reach(false), r = sign.Reach(true);
            if (l > 0f && r > 0f) s.Prism(new[] { new Vector2(-l - Into, -0.7f), new Vector2(r + Into, -0.7f), new Vector2(r + Into, 0f), new Vector2(-l - Into, 0f) }, -deep, deep);
            else if (r > 0f) Shelf(s, 0f, 0f, r, outer, -deep, deep);
            else if (l > 0f) Shelf(s, 0f, 0f, -l, outer, -deep, deep);
        }

        /// <summary>다리 옆면에 박히는 길이(m).</summary>
        const float Into = 0.12f;

        /// <summary>한쪽 받침: x = 기둥 자리, reach = 다리 옆면까지(부호 = 다리 쪽).</summary>
        static void Shelf(Shape s, float x, float y, float reach, float outer, float z0, float z1)
        {
            float d = Mathf.Sign(reach), a = x + reach + d * Into, b = x - d * outer;
            s.Prism(new[] { new Vector2(a, y), new Vector2(b, y), new Vector2(b, y - 0.45f), new Vector2(a, y - 0.95f) }, z0, z1);
        }

        /// <summary>관(가운데 at · 반지름 r)에서 판 뒤 형강 뒷면(z = to)까지: 고리 + 토막 + 볼트판.</summary>
        static void Hang(Shape s, Vector3 at, float r, float to)
        {
            s.Add("joint", at, Still, P(0.07f, r + 0.009f, r + 0.009f));
            float from = at.z - r * 0.7f;
            s.Add("block", P(at.x, at.y, from), Still, P(1f, 1f, from - to));
            s.Add("clip", P(at.x, at.y, to - 0.004f), Still, Vector3.one);
        }

        /// <summary>판 뒤 세로 형강의 자리(판 가운데 기준).</summary>
        static float[] Columns(Panel p)
        {
            int n = p.Width > 9f ? 5 : p.Width > 3f ? 3 : 2;
            var x = new float[n];
            for (int i = 0; i < n; i++) x[i] = p.Width * (-0.34f + 0.68f * i / (n - 1));
            return x;
        }

        /// <summary>판 뒤 세로 형강 · 가로 형강 · 테두리 볼트.</summary>
        static void Back(Shape s, Panel p, float from, float to, float z)
        {
            float tall = p.Plate.Tall(p.Width), half = p.Width * 0.5f;
            foreach (float x in Columns(p)) s.Add("channel", P(p.X + x, from, z), Still, P(1f, to - from, 1f));
            int n = tall > 1f ? Mathf.Clamp(Mathf.RoundToInt(tall / 0.45f) + 1, 3, 7) : 2;
            for (int i = 0; i < n; i++) s.Add("rail", P(p.X, p.Y + 0.07f + (tall - 0.14f) * i / (n - 1), p.Z + p.Plate.Deep + 0.049f), Still, P(p.Width - 0.10f, 1f, 1f));
            if (s.Rough) return;
            for (int i = 0, m = Mathf.Max(2, Mathf.RoundToInt(tall / 0.4f)); i < m; i++)
                foreach (float d in new[] { -1f, 1f })
                    s.Add("bolt", P(p.X + d * half, p.Y + tall * (i + 0.5f) / m, p.Z + 0.015f), Still, P(d, 1f, 1f));
        }

        /// <summary>
        /// 문형: 앞뒤 두 겹의 상자형 보(위아래 관 넷 · 세로대 · 빗대 · 마디 이음판)와 양쪽 두 기둥씩, 보 안의 점검 통로 · 난간 · 사다리.
        /// </summary>
        static void Gantry(Shape s, Sign sign, Panel[] panels)
        {
            const float Deep = 0.95f;
            float tall = 1.6f, low = panels.Length > 0 ? panels[0].Y : 5.2f, len = sign.PostR - sign.PostL;
            foreach (var p in panels)
                if ((p.Plate.H / p.Plate.W > 0.4f || p.Plate.Deep > 0f) && p.Y <= low + 0.01f) tall = Mathf.Max(tall, p.Plate.Tall(p.Width));
            float mid = low + tall * 0.5f, half = Mathf.Max(0.5f, tall * 0.27f), ya = mid - half, yb = mid + half;
            float r = 0.105f + 0.0026f * len, rb = 0.048f + 0.0019f * len, rw = 0.024f + 0.0006f * len; // 길수록 굵게
            float[] deep = { 0f, Deep };
            bool full = !s.Rough;
            for (int k = 0; k < 2; k++)
            {
                float x = k == 0 ? sign.PostL : sign.PostR, foot = k == 0 ? sign.FootL : sign.FootR, w = r / 0.15f;
                float shelf = sign.Reach(k == 1);
                if (shelf > 0f) Shelf(s, x, foot, k == 0 ? shelf : -shelf, 0.65f, -0.65f, Deep + 0.65f);
                foreach (float z in deep)
                {
                    s.Add("foot", P(x, foot, z), Still, P(Mathf.Min(1.09f, w), 1f, Mathf.Min(1.09f, w)));
                    s.Add("pole", P(x, foot, z), Still, P(w, 1f, w), 0f, yb + 0.30f - foot - 1f);
                    foreach (float y in new[] { ya, yb }) s.Bar("joint", P(x, y, z), P(x, y + 0.30f, z), r + 0.006f);
                    // 기둥과 보를 잇는 빗버팀
                    float inward = k == 0 ? 1f : -1f;
                    s.Bar("rod", P(x, ya - 0.75f, z), P(x + inward * 0.75f, ya, z), rw * 1.3f);
                }
                // 두 기둥 사이: 가로대와 엇갈린 빗대
                float bottom = foot + 0.7f;
                int steps = Mathf.Max(2, Mathf.RoundToInt((yb - bottom) / 1.25f));
                for (int i = 0; i <= steps; i++)
                {
                    float y = Mathf.Lerp(bottom, yb, i / (float)steps), next = Mathf.Lerp(bottom, yb, (i + 1f) / steps);
                    s.Bar("rod", P(x, y), P(x, y, Deep), rw * 1.35f);
                    if (i == steps) break;
                    s.Bar("rod", P(x, y, i % 2 == 0 ? 0f : Deep), P(x, next, i % 2 == 0 ? Deep : 0f), rw);
                }
                if (k == 0 && full) s.Add("door", P(x, foot), Still, P(1f, 1f, w));
            }
            // 보 넷 · 이음판
            foreach (float y in new[] { ya, yb })
                foreach (float z in deep)
                {
                    s.Bar("bar", P(sign.PostL, y, z), P(sign.PostR, y, z), rb);
                    for (int i = 1, n = Mathf.Max(2, Mathf.RoundToInt(len / 7f)); i < n; i++) s.Add("flange", P(Mathf.Lerp(sign.PostL, sign.PostR, (i + 0.13f) / n), y, z), Still, P(1f, rb / 0.10f, rb / 0.10f));
                }
            // 마디: 세로대 · 빗대 · 위아래 가로대 · 이음판
            float x0 = sign.PostL + r, x1 = sign.PostR - r;
            int bays = Mathf.Max(4, Mathf.RoundToInt((x1 - x0) / (half * 2f) / 2f) * 2);
            for (int i = 0; i <= bays; i++)
            {
                float x = Mathf.Lerp(x0, x1, i / (float)bays), next = Mathf.Lerp(x0, x1, (i + 1f) / bays);
                bool even = i % 2 == 0;
                foreach (float z in deep)
                {
                    if (i > 0 && i < bays) s.Bar("rod", P(x, ya, z), P(x, yb, z), rw * 0.85f);
                    if (i < bays) s.Bar("rod", P(x, even ? ya : yb, z), P(next, even ? yb : ya, z), rw);
                    if (!full || i == 0 || i == bays) continue;
                    s.Add("gusset", P(x, ya + rb * 0.8f, z), Still, Vector3.one);
                    s.Add("gusset", P(x, yb - rb * 0.8f, z), Still, P(1f, -1f, 1f));
                }
                s.Bar("rod", P(x, ya), P(x, ya, Deep), rw);
                s.Bar("rod", P(x, yb), P(x, yb, Deep), rw);
                if (i < bays) s.Bar("rod", P(x, yb, even ? 0f : Deep), P(next, yb, even ? Deep : 0f), rw * 0.85f);
            }
            // 점검 통로: 아래 보 위의 발판과 뒤쪽 난간
            float floor = ya + rb + 0.02f, near = rb + 0.10f, far = Deep - rb - 0.05f;
            foreach (float z in new[] { near, far }) s.Add("deck", P(x0, floor, z), Still, P(x1 - x0, 0.06f, 0.02f));
            if (full)
                for (int i = 0, n = Mathf.Min(260, Mathf.CeilToInt((x1 - x0) / 0.09f)); i <= n; i++) s.Add("slat", P(Mathf.Lerp(x0 + 0.02f, x1 - 0.02f, i / (float)n), floor, (near + far) * 0.5f), Still, P(1f, 1f, far - near));
            else s.Add("deck", P(x0, floor, (near + far) * 0.5f), Still, P(x1 - x0, 0.02f, far - near));
            foreach (float y in new[] { 0.42f, 0.78f, 1.10f }) s.Bar("rod", P(x0, floor + y, Deep + rb + 0.02f), P(x1, floor + y, Deep + rb + 0.02f), 0.019f);
            for (int i = 0, n = Mathf.CeilToInt((x1 - x0) / 1.6f); i <= n; i++)
            {
                float x = Mathf.Lerp(x0 + 0.03f, x1 - 0.03f, i / (float)n);
                s.Bar("rod", P(x, ya, Deep + rb + 0.02f), P(x, floor + 1.12f, Deep + rb + 0.02f), 0.022f);
            }
            // 사다리: 오른쪽 기둥 바깥, 사람 키 위에서 시작
            if (full)
            {
                float x = sign.PostR + r + 0.16f, from = sign.FootR + 2.4f, c = Deep * 0.5f;
                foreach (float z in new[] { c - 0.21f, c + 0.21f }) s.Bar("rod", P(x, from, z), P(x, floor + 1.1f, z), 0.021f);
                for (float y = from + 0.15f; y < floor + 1.0f; y += 0.30f) s.Bar("rod", P(x, y, c - 0.21f), P(x, y, c + 0.21f), 0.012f);
                for (int i = 0; i < 3; i++)
                {
                    float y = Mathf.Lerp(from + 0.3f, ya - 0.2f, i * 0.5f);
                    s.Bar("rod", P(sign.PostR, y, 0f), P(x, y, c - 0.21f), 0.018f);
                    s.Bar("rod", P(sign.PostR, y, Deep), P(x, y, c + 0.21f), 0.018f);
                }
            }
            foreach (var p in panels)
            {
                if (p.Plate.Glow) continue;
                float h = p.Plate.Tall(p.Width);
                bool big = h > 1f;
                float from = Mathf.Min(p.Y + 0.05f, big ? ya - 0.12f : yb - 0.12f), to = Mathf.Max(p.Y + h - 0.05f, yb + 0.12f);
                Back(s, p, from, to, -0.277f);
                foreach (float x in Columns(p))
                    foreach (float y in big ? new[] { ya, yb } : new[] { yb })
                        Hang(s, P(p.X + x, y), rb, -0.251f);
            }
        }

        /// <summary>앞면(그림) 또는 접은 테와 뒷면. 모서리는 도안과 같은 둥글기.</summary>
        static void Sheet(Panel p, bool front, List<Vector3> v, List<Vector3> n, List<Vector2> u, List<int> t)
        {
            float w = p.Width, h = p.Plate.Tall(w), k = w / p.Plate.W, r = (p.Plate.Ground == 0x0A47A3 || p.Plate.Glow || p.Plate.Deep > 0f ? 4f : 9f) * k, depth = Mathf.Max(0.03f, p.Plate.Deep);
            var rim = new List<Vector2>();
            if (p.Plate.Rim != null)
                foreach (var q in p.Plate.Rim) rim.Add(new Vector2((q.X - 0.5f) * w, (1f - q.Y) * h));
            for (int q = 0; q < 4 && p.Plate.Rim == null; q++)
                for (int i = 0; i <= 3; i++)
                {
                    float a = Mathf.PI * (1f + q * 0.5f + i / 6f);
                    rim.Add(new Vector2((q is 0 or 3 ? r - w * 0.5f : w * 0.5f - r) + r * Mathf.Cos(a), (q < 2 ? r : h - r) + r * Mathf.Sin(a)));
                }
            int c = rim.Count;
            // 재질 그림: 가로 여덟 칸 = 재질(셋째 = 알루미늄), 세로 = 음영(위가 밝음)
            var alu = new Vector2(2.5f / 8f, 0.93f);
            void Fan(float z, Vector3 normal, bool turn)
            {
                int b = v.Count;
                foreach (var q in rim)
                {
                    v.Add(P(p.X + q.x, p.Y + q.y, z));
                    n.Add(normal);
                    u.Add(front ? new Vector2(q.x / w + 0.5f, q.y / h) : alu);
                }
                for (int i = 1; i + 1 < c; i++)
                {
                    t.Add(b);
                    t.Add(b + (turn ? i : i + 1));
                    t.Add(b + (turn ? i + 1 : i));
                }
            }
            if (front) { Fan(p.Z, Vector3.back, false); return; }
            Fan(p.Z + depth, Vector3.forward, true);
            for (int i = 0; i < c; i++)
            {
                Vector2 a = rim[i], b = rim[(i + 1) % c], d = (b - a).normalized;
                var side = new Vector3(d.y, -d.x, 0f);
                int at = v.Count;
                foreach (var q in new[] { P(p.X + a.x, p.Y + a.y, p.Z), P(p.X + b.x, p.Y + b.y, p.Z), P(p.X + b.x, p.Y + b.y, p.Z + depth), P(p.X + a.x, p.Y + a.y, p.Z + depth) })
                {
                    v.Add(q);
                    n.Add(side);
                    u.Add(alu);
                }
                t.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
            }
        }

        // ---------------- 만들고 그리기

        /// <summary>모양을 만들 때 다시 쓰는 목록(문형 하나가 꼭짓점 3만 개).</summary>
        static Shape scratch;

        static Shape Frame(Sign s, Panel[] panels, bool rough, Shape into = null)
        {
            var shape = into ?? new Shape();
            shape.Clear();
            shape.Rough = rough;
            if (Faces.Gantry(s.Kind)) Gantry(shape, s, panels);
            else if (Faces.Post(s.Kind)) shape.Bar("rod", P(0f, -0.3f), P(0f, panels[0].Y + 0.7f), 0.03f);
            else if (Faces.Small(s.Kind))
            {
                Shelf(shape, s, 0.4f, 0.3f);
                shape.Bar("rod", P(0f, -0.3f), P(0f, panels[0].Y + panels[0].Plate.Tall(panels[0].Width) - 0.06f), 0.03f);
            }
            else if (s.Kind == Kind.KrOut)
            {
                Shelf(shape, s, 1f, 0.4f);
                foreach (float x in new[] { -0.7f, 0.7f })
                {
                    float top = panels[0].Y + panels[0].Plate.Tall(panels[0].Width);
                    shape.Bar("rod", P(x, -0.3f), P(x, top), 0.055f);
                    foreach (float y in new[] { panels[0].Y + 0.2f, top - 0.2f }) shape.Bar("rod", P(-1.1f, y, -0.055f), P(1.1f, y, -0.055f), 0.02f);
                }
            }
            else Over(shape, s, panels);
            foreach (var p in panels)
                if (!p.Plate.Glow) Sheet(p, false, shape.V, shape.N, shape.U, shape.T);
            // 아주 넓은 길의 문형: 한 덩어리에 못 들어가면(65,000 꼭짓점) 간단한 모양으로
            return !rough && shape.V.Count > 65000 ? Frame(s, panels, true, shape) : shape;
        }

        static float[] Shaped(Sign s) => new[] { s.Left ? 1f : 0f, Miles(s), s.Room, s.PostL, s.PostR, s.FootL, s.FootR, s.LaneL, s.LaneR, s.Lanes, s.Distance, s.Blue ? 1f : 0f, (int)s.Kind, s.Reach(false), s.Reach(true), s.ExitLeft ? 1f : 0f, s.Etc ? 1f : 0f, (int)s.Off, s.Sub };

        /// <summary>목적지까지 잰 거리들을 한 값으로(하나라도 바뀌면 달라짐).</summary>
        static float Miles(Sign s)
        {
            int v = 0;
            foreach (var t in s.To) v = (v * 613 + t.Distance / 10) & 0xFFFFF;
            return v;
        }

        public bool Fits(Sign s)
        {
            return Same(0, s.Left ? 1f : 0f) && Same(1, Miles(s)) && Same(2, s.Room) && Same(3, s.PostL) && Same(4, s.PostR) && Same(5, s.FootL, 0.2f) && Same(6, s.FootR, 0.2f) && Same(7, s.LaneL) && Same(8, s.LaneR) && Same(9, s.Lanes) && Same(10, s.Distance) && Same(11, s.Blue ? 1f : 0f) && Same(12, (int)s.Kind) && Same(13, s.Reach(false), 0.05f) && Same(14, s.Reach(true), 0.05f) && Same(15, s.ExitLeft ? 1f : 0f) && Same(16, s.Etc ? 1f : 0f) && Same(17, (int)s.Off) && Same(18, s.Sub);
        }

        bool Same(int i, float v, float slack = 0.01f) => Mathf.Abs(shape[i] - v) <= slack;

        public static SignModel Build(Sign s)
        {
            Load();
            var m = new SignModel { Panels = Arrange(s), shape = Shaped(s) };
            m.Far = Frame(s, m.Panels, true, scratch ??= new Shape()).Mesh();
            return m;
        }

        int made;

        /// <summary>판의 앞면까지 다 만듦(그 전에는 그리지 않음).</summary>
        public bool Ready => made >= Panels.Length;

        /// <summary>판 하나의 앞면을 만듦. 칠하기는 뒤에서 도는 스레드에 맡기고 다 된 것만 붙이므로 다 될 때까지 프레임마다 부름. whole = 그 자리에서 다 만듦.</summary>
        public void Step(Sign s, bool whole)
        {
            ref var p = ref Panels[made];
            var plate = p.Plate;
            bool kor = Faces.Korean(s.Kind);
            // 1m 에 점 200개쯤(가까이서 읽히는 만큼)
            int w = plate.Glow || plate.Deep > 0f ? 64 : Mathf.Clamp(Pot(Mathf.RoundToInt(p.Width * 200f)), 256, 2048);
            var b = whole ? Bake(plate, kor, w) : Later(plate, () => Bake(plate, kor, w));
            if (b == null) return;
            var shape = new Shape();
            Sheet(p, true, shape.V, shape.N, shape.U, shape.T);
            p.Mesh = shape.Mesh();
            p.Spots = b.Spots;
            p.Face = b.Texture("안내판 앞면");
            p.Look = Look(frame, p.Face);
            if (plate.Glow) p.Look.SetTexture("_ACIMap", litAci);
            made++;
        }

        /// <summary>가까이 갔을 때 자세한 뼈대를 만듦.</summary>
        public void Detail(Sign s) => Near = Frame(s, Panels, false, scratch ??= new Shape()).Mesh();

        /// <summary>멀어지면 자세한 뼈대만 버림.</summary>
        public void Coarse()
        {
            UnityEngine.Object.Destroy(Near);
            Near = null;
        }

        public void Draw(Vector3 at, Quaternion turn, bool near, int layer, MaterialPropertyBlock block, MaterialPropertyBlock lit)
        {
            var m = Matrix4x4.TRS(at, turn, Vector3.one);
            Graphics.DrawMesh(near && Near != null ? Near : Far, m, frame, layer, null, 0, block);
            foreach (var p in Panels) Graphics.DrawMesh(p.Mesh, m, p.Look, layer, null, 0, p.Plate.Glow ? lit : block);
        }

        /// <summary>전광판 화면을 갈아 끼움(그림은 Leds 의 것이라 여기서 버리지 않음).</summary>
        public void Screen(Texture2D face)
        {
            foreach (var p in Panels)
                if (p.Plate.Glow && p.Look.mainTexture != face) p.Look.mainTexture = face;
        }

        public void Free()
        {
            if (Near != null) UnityEngine.Object.Destroy(Near);
            UnityEngine.Object.Destroy(Far);
            foreach (var p in Panels)
            {
                UnityEngine.Object.Destroy(p.Mesh);
                UnityEngine.Object.Destroy(p.Look);
                UnityEngine.Object.Destroy(p.Face);
            }
        }
    }
}
