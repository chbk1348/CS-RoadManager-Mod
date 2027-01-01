using System;
using System.IO;
using System.Text;
using CSModernUX;

namespace RoadManager.Signs
{
    /// <summary>주의 · 지시 표지 하나의 도안.</summary>
    internal sealed class Mark
    {
        /// <summary>k = 한국, j = 일본 + 규격 번호. 세이브에 남으므로 바꾸지 않음.</summary>
        public string Code, Name;
        public bool Japan;
        /// <summary>0 주의 · 1 지시.</summary>
        public int Group;
        /// <summary>판 폭(m) · 세로가 가로의 몇 배인지.</summary>
        public float Meters, Tall;
        /// <summary>테두리 색(판 바깥을 칠해 멀리서 쓰는 작은 그림에 다른 색이 안 섞이게).</summary>
        public uint Edge;
        /// <summary>판의 윤곽(0~1, y 는 아래가 +). 볼록하고, 왼쪽에서 아래로 도는 차례.</summary>
        public Pt[] Rim;
        internal int At, Size;
    }

    /// <summary>
    /// 표지 도안 모음(Models/marks.bin, _design/Road-Sign/marks/build.js 로 만듦). 목록만 들고 있고 그림은 그릴 때 그 자리만 읽음.
    /// 그림은 256 × 256 로 늘린 것을 색 번호와 길이로 줄여 적음.
    /// </summary>
    internal static class NoticeArt
    {
        internal const int Side = 256;
        const int Magic = 0x314B4D52; // "RMK1"

        static Mark[] all;
        /// <summary>도안 파일을 못 읽었을 때 대신 보일 회색 판(표지는 세이브에 그대로 남음).</summary>
        static readonly Mark unknown = new() { Code = "", Name = "도안을 못 읽은 표지", Meters = 0.6f, Tall = 1f, Edge = 0x8A9199, Rim = new Pt[] { new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f) } };
        /// <summary>자료 파일. 뒤에서 도는 스레드도 읽으므로 목록을 읽을 때 정해 둠.</summary>
        internal static string File;

        /// <summary>모든 도안(차례 = 목록에 보일 차례). 처음에는 메인 스레드에서 부름.</summary>
        internal static Mark[] All
        {
            get
            {
                if (all != null) return all;
                try
                {
                    File ??= SignModel.ModelFile("marks.bin");
                    using (var s = System.IO.File.OpenRead(File)) return all = Read(s);
                }
                catch (Exception e)
                {
                    CSModernLog.Exception(e, "표지 도안 읽기 · 주의 · 지시 표지는 회색 판으로 보임");
                    return all = new Mark[0];
                }
            }
        }

        /// <summary>이 도안. 모르는 번호면 그 나라의 첫 도안(번호는 세이브에 그대로 남음).</summary>
        internal static Mark Find(string code)
        {
            foreach (var m in All)
                if (m.Code == code) return m;
            return Array.Find(All, m => m.Japan == code.StartsWith("j", StringComparison.Ordinal)) ?? unknown;
        }

        static Mark[] Read(Stream s)
        {
            var r = new BinaryReader(s, Encoding.UTF8);
            if (r.ReadInt32() != Magic) throw new InvalidDataException("marks.bin");
            var list = new Mark[r.ReadInt32()];
            for (int i = 0; i < list.Length; i++)
            {
                var m = list[i] = new Mark { Code = r.ReadString(), Name = r.ReadString(), Japan = r.ReadBoolean(), Group = r.ReadByte(), Meters = r.ReadSingle(), Tall = r.ReadSingle(), Edge = r.ReadUInt32() };
                m.Rim = new Pt[r.ReadByte()];
                for (int k = 0; k < m.Rim.Length; k++) m.Rim[k] = new Pt(r.ReadUInt16() / 65535f, r.ReadUInt16() / 65535f);
                m.At = r.ReadInt32();
                m.Size = r.ReadInt32();
            }
            return list;
        }

        /// <summary>그림(0xRRGGBB, 위 줄부터 256 × 256).</summary>
        internal static uint[] Pixels(Mark m)
        {
            if (m.Size == 0)
            {
                var flat = new uint[Side * Side];
                for (int i = 0; i < flat.Length; i++) flat[i] = m.Edge;
                return flat;
            }
            var raw = new byte[m.Size];
            using (var s = System.IO.File.OpenRead(File))
            {
                s.Position = m.At;
                for (int at = 0, got; at < raw.Length; at += got)
                    if ((got = s.Read(raw, at, raw.Length - at)) <= 0) throw new EndOfStreamException("marks.bin");
            }
            var px = new uint[Side * Side];
            int colors = raw[0] + 1, to = 0;
            for (int i = 1 + colors * 3; i + 1 < raw.Length; i += 2)
            {
                int c = 1 + raw[i + 1] * 3;
                uint v = (uint)(raw[c] << 16 | raw[c + 1] << 8 | raw[c + 2]);
                for (int n = raw[i]; n >= 0; n--) px[to++] = v;
            }
            if (to != px.Length) throw new InvalidDataException("marks.bin " + m.Code);
            return px;
        }

        /// <summary>도안을 점 배열에 맞춰 그림. 크게 줄일 때는 먼저 반씩 줄여 선이 끊기지 않게.</summary>
        internal static void Draw(Painter p, Mark m)
        {
            var px = Pixels(m);
            int side = Side;
            for (; side >= p.W * 2 && side >= p.H * 2; side /= 2) Baked.Halve(px, side, side);
            Array.Copy(SignModel.Stretch(px, side, side, p.W, p.H), p.Pixels, p.W * p.H);
        }

        /// <summary>자가 검사(문제 없으면 null): 도안마다 윤곽이 볼록하고 그림이 읽힘.</summary>
        internal static string SelfCheck()
        {
            foreach (var m in All)
            {
                if (m.Rim.Length < 3 || !(m.Meters > 0.3f && m.Meters < 2f && m.Tall > 0.5f && m.Tall < 2f) || m.Name.Length == 0 || Find(m.Code) != m) return m.Code;
                for (int i = 0; i < m.Rim.Length; i++)
                {
                    Pt a = m.Rim[i], b = m.Rim[(i + 1) % m.Rim.Length], c = m.Rim[(i + 2) % m.Rim.Length];
                    if ((b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X) > 1e-6f) return m.Code + " 윤곽 " + i;
                }
                Pixels(m);
            }
            foreach (bool jp in new[] { false, true })
                for (int g = 0; g < 2; g++)
                    if (!Array.Exists(All, m => m.Japan == jp && m.Group == g)) return "빈 묶음";
            return Find("k없음").Japan || !Find("j없음").Japan ? "모르는 번호" : null;
        }
    }
}
