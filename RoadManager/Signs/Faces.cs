using System;
using System.Collections.Generic;

namespace RoadManager.Signs
{
    /// <summary>안내판 종류. 세이브에 번호로 남으므로 차례를 바꾸지 않음.</summary>
    internal enum Kind { KrGuide, JpGuide, KrGantry, JpGantry }

    internal enum Field { Text, Roman, Route, Number, Side }

    /// <summary>입력칸 하나.</summary>
    internal struct FieldDef
    {
        public string Group, Name, Default;
        public Field Type;
        public FieldDef(string group, string name, Field type, string value) { Group = group; Name = name; Type = type; Default = value; }
    }

    /// <summary>판 한 장: 판 단위 크기와 그리는 법.</summary>
    internal sealed class Plate
    {
        public float W, H;
        public uint Ground;
        /// <summary>표준 폭(m).</summary>
        public float Meters;
        public Action<Painter> Draw;

        public float Tall(float width) => width * H / W;
    }

    /// <summary>
    /// 표지판 앞면 도안. 수치는 시안(_design/Road-Sign/canvas/lib.pl)과 같고, 그 기준은 사용자가 준 규격표와 실물 사진.
    /// 한국 고속도로 방패는 위키미디어 커먼즈 'Korean Highway.svg'(공공저작물).
    /// </summary>
    internal static class Faces
    {
        const uint W = Painter.White, KrGreen = 0x00784B, KrBlue = 0x0A45CF, JpGreen = 0x00793F, JpBlue = 0x0A47A3, Ink = 0x111315;

        static FieldDef T(string g, string n, string v) => new(g, n, Field.Text, v);
        static FieldDef R(string g, string v) => new(g, "로마자", Field.Roman, v);
        static FieldDef No(string g, string v) => new(g, "번호", Field.Number, v);
        static FieldDef K(string g, string v) => new(g, "노선", Field.Route, v);

        static readonly FieldDef[] krGuide =
        {
            T("왼쪽", "지명", "강변"), R("왼쪽", "Gangbyeon"), K("왼쪽", ""), No("왼쪽", ""),
            T("직진", "지명", "중앙역"), R("직진", "Jungang Stn."), K("직진", "n"), No("직진", "7"),
            T("직진 둘째", "지명", ""), R("직진 둘째", ""),
            T("오른쪽", "지명", "북항"), R("오른쪽", "Bukhang"), K("오른쪽", "e"), No("오른쪽", "15"),
        };

        static readonly FieldDef[] jpGuide =
        {
            T("직진", "지명", "中央"), R("직진", "Chuo"), K("직진", "p"), No("직진", "25"), T("고속도로", "이름", "環状道"), R("고속도로", "KANJO EXP"),
            T("왼쪽", "지명", "南台"), R("왼쪽", "Minamidai"), T("왼쪽 둘째", "지명", "緑台公園"), R("왼쪽 둘째", "Midoridai Park"), K("왼쪽", "n"), No("왼쪽", "3"),
            T("오른쪽", "지명", "川辺"), R("오른쪽", "Kawabe"), T("오른쪽 둘째", "지명", "大橋北"), R("오른쪽 둘째", "Ohashikita"), K("오른쪽", "n"), No("오른쪽", "3"),
        };

        static readonly FieldDef[] krGantry =
        {
            new("곧은 쪽", "방향", Field.Side, "동E"), K("곧은 쪽", "e"), No("곧은 쪽", "60"), T("곧은 쪽", "지명", "북항"), R("곧은 쪽", "Bukhang"),
            No("나들목", "7"), T("나들목", "이름", "새솔"),
            K("나가는 쪽", "n"), No("나가는 쪽", "5"), T("나가는 쪽", "지명", "새솔"), R("나가는 쪽", "Saesol"),
        };

        static readonly FieldDef[] jpGantry =
        {
            No("갈라지는 쪽", "E4"), T("갈라지는 쪽", "도로 이름", "北部道"), R("갈라지는 쪽", "HOKUBU EXP"),
            T("갈라지는 지명", "지명", "緑台"), R("갈라지는 지명", "Midoridai"), T("갈라지는 지명 둘째", "지명", "大橋"), R("갈라지는 지명 둘째", "Ohashi"),
            No("곧은 쪽", "C4"), T("곧은 쪽", "도로 이름", "環状道"), R("곧은 쪽", "KANJO EXP"), T("곧은 지명", "지명", "北港"), R("곧은 지명", "Kitako"),
            No("나들목", "70"), T("나들목", "이름", "北中央JCT."), R("나들목", "Kita-Chuo"),
        };

        public static FieldDef[] Defs(Kind k) => k switch { Kind.KrGuide => krGuide, Kind.JpGuide => jpGuide, Kind.KrGantry => krGantry, _ => jpGantry };

        public static bool Korean(Kind k) => k is Kind.KrGuide or Kind.KrGantry;

        public static bool Gantry(Kind k) => k is Kind.KrGantry or Kind.JpGantry;

        // ---------------- 부품

        static Plate Board(float w, float h, uint ground, float meters, float radius, Action<Painter> draw) => new()
        {
            W = w, H = h, Ground = ground, Meters = meters,
            Draw = p =>
            {
                p.Frame(5.25f, 5.25f, w - 10.5f, h - 10.5f, 2.5f, W, radius - 3f);
                draw(p);
                p.Key = -1;
            },
        };

        static void Txt(Painter p, string[] f, int i, float x, float y, float size, int align, float max, bool thin = false, uint color = W)
        {
            p.Key = i;
            p.Text(x, y, size, f[i], color, align, max, thin);
            p.Key = -1;
        }

        /// <summary>한국 노선 표시: e = 고속도로 방패, n = 국도 타원.</summary>
        static void KrRoute(Painter p, string[] f, int type, int no, float x, float y, float h)
        {
            if (f[type].Length == 0 || f[no].Length == 0) return;
            p.Key = no;
            if (f[type] == "e")
            {
                float s = h / 190f;
                p.Push(x - h * 0.5f, y - h * 0.5f, s);
                p.Path("M170.9,83.2c0-8.9,2.5-17.5,7.2-25c2-3.1,4.3-6,7-8.6l3.9-3.8L145.8,1l-3.9,4.3c-6,6.5-13.8,10.1-21.8,10.1c-10.1,0-17.6-5.8-21.2-9.3L95,2.3L91.2,6c-3.5,3.5-11,9.3-21.2,9.3c-8.1,0-15.8-3.6-21.8-10.1l-4-4.3L1,45.8l3.9,3.8c2.6,2.6,5,5.5,7,8.6c4.7,7.5,7.2,16.2,7.2,25c0,10.9-2,16.9-8.2,24.9c-4.7,6-9.7,18.3-9.7,27.5c0,22.8,19.5,38.8,47.5,38.8H78c3.5,0,6.7,1.6,8.9,4.3L95,189l8.2-10.3c2.2-2.7,5.4-4.3,8.9-4.3h29.4c27.9,0,47.5-16,47.5-38.8c0-9.3-5.1-21.5-9.7-27.5C172.9,100.2,170.9,94.1,170.9,83.2z", W);
                p.Path("M30.1,83.2c0,13.2-2.9,21.8-10.5,31.6c-3.5,4.5-7.4,14.4-7.4,20.8c0,16.7,14.7,27.8,36.5,27.8H78c6.6,0,12.8,2.9,17,7.9c4.2-5,10.4-7.9,17-7.9h29.4c21.8,0,36.5-11.2,36.5-27.8c0-6.5-3.9-16.3-7.4-20.8c-7.7-9.9-10.5-18.4-10.5-31.6c0-8,1.6-15.8,4.8-23H25.4C28.4,67.5,30.1,75.3,30.1,83.2z", 0x144E8C);
                p.Path("M173.7,45.7l-28-29c-7.4,6.2-16.4,9.6-25.7,9.6c-8.8,0-17.6-3.2-25-9.1c-7.4,5.9-16.2,9.1-25,9.1c-9.3,0-18.3-3.4-25.7-9.6l-28,29c1.2,1.5,2.4,3,3.5,4.5h150.5C171.3,48.7,172.5,47.2,173.7,45.7z", 0xED1C24);
                p.Pop();
                p.Text(x, y + h * 0.29f, h * 0.5f, f[no], W, 0, h * 0.74f);
                p.Mark(x - h * 0.5f, y - h * 0.5f, x + h * 0.5f, y + h * 0.5f);
            }
            else
            {
                p.Ellipse(x, y, h * 0.75f, h * 0.5f, W);
                p.Ellipse(x, y, h * 0.69f, h * 0.44f, 0x1549CF);
                p.Text(x, y + h * 0.23f, h * 0.64f, f[no], W, 0, h * 1.05f);
                p.Mark(x - h * 0.75f, y - h * 0.5f, x + h * 0.75f, y + h * 0.5f);
            }
            p.Key = -1;
        }

        static float KrMark(string[] f, int type, float h) => f[type] == "e" ? h : h * 0.72f;

        /// <summary>갈림길 화살촉: 끝점 · 방향 · 길 굵기.</summary>
        static void Head(Painter p, float x, float y, float deg, float w)
        {
            float h = w * 1.22f, b = w * 1.95f, n = w * 1.5f;
            string F(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            p.Push(x, y, 1f, deg);
            p.Path($"M0 0L{F(h * .92f)} {F(b * .84f)}Q{F(h * 1.1f)} {F(b * 1.06f)} {F(h * .8f)} {F(b)}L{F(w / 2)} {F(n)}V{F(n + 1.5f)}H{F(-w / 2)}V{F(n)}L{F(-h * .8f)} {F(b)}Q{F(-h * 1.1f)} {F(b * 1.06f)} {F(-h * .92f)} {F(b * .84f)}Z", W);
            p.Pop();
        }

        const string ExitArrow = "M-4.5 -96.5Q0 -101 4.5 -96.5L57 -46.5Q62.5 -40.5 57.5 -35.8Q53 -32.6 47.5 -35L15.6 -46L23.4 0H-23.4L-15.6 -46L-47.5 -35Q-53 -32.6 -57.5 -35.8Q-62.5 -40.5 -57 -46.5Z";
        const string LaneArrow = "M0 -100L65.5 -38.5Q70 -33.5 66 -30.8Q63.5 -29.4 60 -30.8L16.3 -46.5V0H-16.3V-46.5L-60 -30.8Q-63.5 -29.4 -66 -30.8Q-70 -33.5 -65.5 -38.5Z";

        static void Arrow(Painter p, string path, float x, float y, float len, float deg)
        {
            p.Push(x, y, len / 100f, deg);
            p.Path(path, W);
            p.Pop();
        }

        // ---------------- 한국 410 방향 예고

        /// <summary>blue = 시내 파랑(아니면 교외 녹색), dist = 교차로까지(비면 안 적음).</summary>
        public static Plate KrGuide(string[] f, bool blue, string dist) => Board(400f, 200f, blue ? KrBlue : KrGreen, 3.9f, 8f, p =>
        {
            bool l = f[0].Length > 0, r = f[10].Length > 0, two = f[4].Length > 0 && f[8].Length > 0, up = f[4].Length > 0 || f[8].Length > 0;
            float c = l ? 200f : 120f, t = two ? 84f : 62f;
            p.Way($"M{c} 172V{(up ? t + 14f : 142f)}", 10f, W);
            if (up) Head(p, c, t, 0f, 10f);
            if (l) { p.Way($"M{c} 142H{c - 67f}", 10f, W); Head(p, c - 82f, 142f, -90f, 10f); }
            if (r) { p.Way($"M{c} 142H{c + 67f}", 10f, W); Head(p, c + 82f, 142f, 90f, 10f); }
            float y = two ? 38f : 46f;
            for (int i = 4; i <= 8; i += 4)
            {
                if (f[i].Length == 0) continue;
                float w = Math.Min(180f, p.Width(f[i], 30f)), e = Math.Min(170f, p.Width(f[i + 1], 22f, true));
                float x = l ? 200f - (w + (e > 0f ? 8f + e : 0f)) * 0.5f : 22f;
                Txt(p, f, i, x, y, 30f, -1, 180f);
                Txt(p, f, i + 1, x + w + 8f, y, 22f, -1, 170f, true);
                y += 35f;
            }
            if (up) KrRoute(p, f, 6, 7, c, t + 42f, f[6] == "e" ? 32f : 23f);
            if (l)
            {
                KrRoute(p, f, 2, 3, c - 40f, 142f, f[2] == "e" ? 30f : 23f);
                Txt(p, f, 0, 62f, 136f, 28f, 0, 104f);
                Txt(p, f, 1, 62f, 160f, 20f, 0, 104f, true);
            }
            if (r)
            {
                KrRoute(p, f, 12, 13, c + 40f, 142f, f[12] == "e" ? 30f : 23f);
                float x = l ? 338f : 212f, m = l ? 104f : 174f;
                int al = l ? 0 : -1;
                Txt(p, f, 10, x, 136f, 28f, al, m);
                Txt(p, f, 11, x, 160f, 20f, al, m, true);
            }
            p.Text(c, 192f, 20f, dist, W, 0, 90f, true);
        });

        // ---------------- 일본 국도 방향 안내판

        static void JpRoute(Painter p, string[] f, int type, int no, float x, float y)
        {
            if (f[type].Length == 0 || f[no].Length == 0) return;
            p.Key = no;
            p.Push(x, y);
            string path = f[type] == "n" ? "M-19 -18Q0 -23 19 -18Q29 -14 25 -4Q17 11 7 20Q0 25 -7 20Q-17 11 -25 -4Q-29 -14 -19 -18Z" : "M-13 -23H13L25 0L13 23H-13L-25 0Z";
            p.Path(path, JpBlue);
            p.Way(path, 3f, W);
            if (f[type] == "n") p.Text(0f, 4f, 18f, f[no], W, 0, 34f);
            else p.Text(0f, 8f, 22f, f[no], W, 0, 36f);
            p.Mark(-28f, -24f, 28f, 24f);
            p.Pop();
            p.Key = -1;
        }

        /// <summary>IC 로 끝나는 지명은 녹색 상자(고속도로로 가는 곳).</summary>
        static void JpName(Painter p, string[] f, int i, float x, float y)
        {
            if (f[i].EndsWith("IC", StringComparison.OrdinalIgnoreCase))
            {
                p.Rect(x - 83f, y - 35f, 166f, 60f, W);
                p.Rect(x - 81f, y - 33f, 162f, 56f, JpGreen);
                Txt(p, f, i, x, y - 6f, 29f, 0, 150f);
                Txt(p, f, i + 1, x, y + 16f, 18f, 0, 150f, true);
                return;
            }
            Txt(p, f, i, x, y, 35f, 0, 176f);
            Txt(p, f, i + 1, x, y + 23f, 21f, 0, 176f, true);
        }

        public static Plate JpGuide(string[] f)
        {
            int nl = (f[6].Length > 0 ? 1 : 0) + (f[8].Length > 0 ? 1 : 0), nr = (f[12].Length > 0 ? 1 : 0) + (f[14].Length > 0 ? 1 : 0), n = Math.Max(1, Math.Max(nl, nr));
            const float w = 452f, c = w * 0.5f;
            float h = 134f + 66f * n + 78f, ay = h - 44f;
            return new Plate
            {
                W = w, H = h, Ground = JpBlue, Meters = 3.4f,
                Draw = p =>
                {
                    p.Way($"M{c} {h - 14f}V126", 13f, W);
                    p.Path($"M{c} 98L{c + 16f} 138H{c - 16f}Z", W);
                    foreach (int s in new[] { -1, 1 })
                    {
                        if ((s < 0 ? nl : nr) == 0) continue;
                        p.Way($"M{c} {ay}H{c + 118f * s}", 13f, W);
                        p.Path($"M{c + 146f * s} {ay}L{c + 106f * s} {ay - 15f}V{ay + 15f}Z", W);
                    }
                    bool ex = f[4].Length > 0;
                    if (f[0].Length > 0) JpName(p, f, 0, ex ? 124f : c, 50f);
                    if (ex)
                    {
                        p.Rect(248.75f, 12.75f, 188.5f, 72.5f, W);
                        p.Rect(251.25f, 15.25f, 183.5f, 67.5f, JpGreen);
                        Txt(p, f, 4, 343f, 49f, 35f, 0, 170f);
                        Txt(p, f, 5, 343f, 75f, 22f, 0, 170f, true);
                    }
                    for (int s = 0; s < 2; s++)
                    {
                        float y = ay - 10f - 66f * (s == 0 ? nl : nr);
                        for (int i = 6 + s * 6; i <= 8 + s * 6; i += 2)
                        {
                            if (f[i].Length == 0) continue;
                            JpName(p, f, i, s == 0 ? 102f : 350f, y);
                            y += 66f;
                        }
                    }
                    JpRoute(p, f, 2, 3, c, ay - (n > 1 ? 120f : 70f));
                    if (nl > 0) JpRoute(p, f, 10, 11, c - 62f, ay);
                    if (nr > 0) JpRoute(p, f, 16, 17, c + 62f, ay);
                    p.Key = -1;
                },
            };
        }

        // ---------------- 한국 고속도로

        /// <summary>425 차로 지정: 차로 수만큼 아래 화살표.</summary>
        public static Plate KrLane(string[] f, int lanes)
        {
            float w = lanes == 1 ? 250f : lanes == 2 ? 360f : lanes * 200f;
            return Board(w, 204f, KrGreen, 99f, 8f, p =>
            {
                float x = w * 0.5f, big = lanes < 3 ? 66f : 72f, mx = x - (lanes < 3 ? 44f : 96f), my = lanes < 3 ? 82f : 86f, h = KrMark(f, 1, big);
                KrRoute(p, f, 1, 2, mx, my, h);
                if (f[0].Length > 0)
                {
                    p.Key = 0;
                    p.Text(mx - 7f, my - big * 0.6f, big * 0.34f, f[0].Substring(0, 1));
                    p.Text(mx + big * 0.24f, my - big * 0.6f, big * 0.27f, f[0].Substring(1), W, 0, 0f, true);
                    p.Key = -1;
                }
                if (lanes < 3)
                {
                    Txt(p, f, 3, x, 78f, 44f, -1, 112f);
                    Txt(p, f, 4, x, 120f, 34f, -1, 112f, true);
                }
                else
                {
                    float t = Math.Min(p.Width(f[3], 48f), w * 0.5f - 10f);
                    Txt(p, f, 3, x - 46f, 100f, 48f, -1, w * 0.5f - 10f);
                    Txt(p, f, 4, x - 38f + t, 100f, 34.5f, -1, w * 0.5f + 20f - t, true);
                }
                for (int i = 0; i < lanes; i++) Arrow(p, LaneArrow, w * (0.5f + (i - (lanes - 1) * 0.5f) / (lanes * 0.96f)), 140f, 46f, 180f);
            });
        }

        /// <summary>422 출구점.</summary>
        public static Plate KrExit(string[] f) => Board(300f, 186f, KrGreen, 4.6f, 8f, p =>
        {
            KrRoute(p, f, 7, 8, 56f, 96f, KrMark(f, 7, 66f));
            Txt(p, f, 9, 102f, 88f, 46f, -1, 108f);
            Txt(p, f, 10, 102f, 134f, 36f, -1, 112f, true);
            Arrow(p, ExitArrow, 234f, 112f, 66f, 45f);
        });

        /// <summary>출구 판 위에 얹는 나들목 이름판.</summary>
        public static Plate KrTag(string[] f)
        {
            float bw = f[5].Length > 2 ? 66f : f[5].Length > 1 ? 58f : 48f, x = f[5].Length > 0 ? 11f + bw : 8f, tw = 0f;
            foreach (char ch in f[6]) tw += ch > 0x2E80 ? 29.5f : 20f;
            tw = Math.Min(170f, tw);
            float w = x + tw + 80f;
            return Board(w, 64f, KrGreen, w / 300f * 4.6f, 8f, p =>
            {
                if (f[5].Length > 0)
                {
                    p.Rect(8f, 8f, bw, 48f, Ink);
                    Txt(p, f, 5, 8f + bw * 0.5f, 45f, 36f, 0, bw - 10f, true);
                }
                Txt(p, f, 6, x + 10f, 43f, 32f, -1, tw);
                p.Push(w - 62f, 0f);
                p.Path("M0 50L7 14H17L15 50Z", W);
                p.Path("M22 50L20 14H30L32 28L38 22L34 16L51 13L49 30L44 27L34 38L37 50Z", W);
                p.Pop();
            });
        }

        // ---------------- 일본 고속도로

        /// <summary>노선 표시: 흰 바탕에 녹색 번호칸과 도로 이름.</summary>
        static void JpMark(Painter p, string[] f, int no, float x, float y, float w)
        {
            if (f[no].Length == 0 && f[no + 1].Length == 0) return;
            float h = w * 0.31f, bw = h * 0.92f, tx = h * 0.1f + bw * 0.9f, mid = tx + (w - tx) * 0.5f, m = w - bw - h * 0.25f;
            p.Push(x, y);
            p.Rect(0f, 0f, w, h, W);
            p.Rect(h * 0.1f, h * 0.17f, bw * 0.9f, h * 0.66f, JpGreen, 3f);
            Txt(p, f, no, h * 0.1f + bw * 0.45f, h * 0.67f, h * 0.48f, 0, bw * 0.76f);
            Txt(p, f, no + 1, mid, h * 0.55f, h * 0.5f, 0, m, false, JpGreen);
            Txt(p, f, no + 2, mid, h * 0.9f, h * 0.28f, 0, m, false, JpGreen);
            p.Pop();
        }

        static void Straight(Painter p, float x, float y, float len, float deg)
        {
            const float t = 13f, h = t * 2.4f, hw = t * 1.6f;
            p.Push(x, y, 1f, deg);
            p.Path($"M{-t / 2} 0V{h - len}H{-hw}L0 {-len}L{hw} {h - len}H{t / 2}V0Z", W);
            p.Pop();
        }

        /// <summary>갈라지는 쪽(right = 오른쪽으로 갈라짐).</summary>
        public static Plate JpGore(string[] f, bool right) => Board(300f, 196f, JpGreen, 4.7f, 14f, p =>
        {
            float cx = right ? 119f : 181f;
            Straight(p, right ? 216f : 84f, 168f, 108f, right ? 30f : -30f);
            JpMark(p, f, 0, cx - 70f, 14f, 140f);
            Names(p, f, 3, cx, 208f);
        });

        public static Plate JpThrough(string[] f) => Board(250f, 196f, JpGreen, 3.9f, 14f, p =>
        {
            Straight(p, 216f, 178f, 132f, 0f);
            JpMark(p, f, 7, 24f, 14f, 140f);
            Txt(p, f, 10, 94f, 120f, 31f, 0, 158f);
            Txt(p, f, 11, 94f, 142f, 18f, 0, 158f);
        });

        static void Names(Painter p, string[] f, int i, float cx, float max)
        {
            if (f[i].Length > 0 && f[i + 2].Length > 0)
            {
                Txt(p, f, i, cx - 48f, 118f, 28f, 0, 88f);
                Txt(p, f, i + 1, cx - 48f, 139f, 17f, 0, 90f);
                Txt(p, f, i + 2, cx + 52f, 118f, 28f, 0, 88f);
                Txt(p, f, i + 3, cx + 52f, 139f, 17f, 0, 90f);
                return;
            }
            int k = f[i].Length > 0 ? i : i + 2;
            Txt(p, f, k, cx, 120f, 31f, 0, max);
            Txt(p, f, k + 1, cx, 142f, 18f, 0, max);
        }

        /// <summary>나들목 · 분기점 이름.</summary>
        public static Plate JpTag(string[] f) => Board(246f, 50f, JpGreen, 3.2f, 6f, p =>
        {
            p.Rect(3f, 3f, 56f, 44f, W, 5f);
            Txt(p, f, 12, 31f, 36f, 30f, 0, 46f, false, JpGreen);
            Txt(p, f, 13, 70f, 27f, 22f, -1, 164f);
            Txt(p, f, 14, 70f, 42f, 12f, -1, 164f);
        });
    }
}
