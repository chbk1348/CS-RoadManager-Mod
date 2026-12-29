using System;
using System.IO;
using CSModernUX;
using ICities;
using UnityEngine;

namespace RoadManager.Fixtures
{
    /// <summary>시설물 종류. 세이브에 번호로 남음.</summary>
    internal enum FixKind { Rail, Median, Wall, Asset }

    /// <summary>
    /// 그은 시설물 하나. 자리는 그을 때 길에서 구한 4m 안팎 간격의 점들이고, 도로를 고치거나 지워도 그대로 남음(안내판과 같은 규칙).
    /// </summary>
    internal sealed class Fixture
    {
        public FixKind Kind;
        public bool Japan;
        /// <summary>중앙분리대: 위에 눈부심 방지판. 방음벽: 금속판(아니면 투명판)과 높이(m).</summary>
        public bool Glare = true, Metal;
        public byte Height = 3;
        /// <summary>점을 따라가는 쪽의 오른쪽이 길 바깥.</summary>
        public bool Right;
        /// <summary>울타리 에셋(네트워크 이름) · 길 가운데에 섬 · 앞뒤 뒤집기.</summary>
        public string Asset = "";
        public bool Centre, Flip;
        /// <summary>울타리 에셋으로 놓은 네트워크 구간들(null = 놓는 중). 시뮬레이션 스레드가 배열째 바꿈.</summary>
        public volatile ushort[] Segs;
        /// <summary>끊기지 않은 토막마다 바닥 점들.</summary>
        public Vector3[][] Runs = new Vector3[0][];

        /// <summary>그려 둔 것(토막을 64m 안팎으로 나눔).</summary>
        [NonSerialized] public Chunk[] Chunks;

        public float Length
        {
            get
            {
                float d = 0f;
                foreach (var r in Runs)
                    for (int i = 1; i < r.Length; i++) d += Vector3.Distance(r[i - 1], r[i]);
                return d;
            }
        }

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Kind);
            w.Write(Japan);
            w.Write(Glare);
            w.Write(Metal);
            w.Write(Height);
            w.Write(Right);
            w.Write(Asset);
            w.Write(Centre);
            w.Write(Flip);
            var segs = Segs ?? new ushort[0];
            w.Write(segs.Length);
            foreach (ushort s in segs) w.Write(s);
            w.Write(Runs.Length);
            foreach (var r in Runs)
            {
                w.Write(r.Length);
                foreach (var p in r) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
            }
        }

        public static Fixture Read(BinaryReader r)
        {
            var f = new Fixture { Kind = (FixKind)r.ReadByte(), Japan = r.ReadBoolean(), Glare = r.ReadBoolean(), Metal = r.ReadBoolean(), Height = r.ReadByte(), Right = r.ReadBoolean(), Asset = r.ReadString(), Centre = r.ReadBoolean(), Flip = r.ReadBoolean() };
            f.Segs = new ushort[Count(r, 2)];
            for (int i = 0; i < f.Segs.Length; i++) f.Segs[i] = r.ReadUInt16();
            if (f.Kind > FixKind.Asset || f.Height is not (2 or 3 or 5)) throw new InvalidDataException("모르는 시설물");
            f.Runs = new Vector3[Count(r, 4)][];
            for (int i = 0; i < f.Runs.Length; i++)
            {
                f.Runs[i] = new Vector3[Count(r, 12)];
                for (int k = 0; k < f.Runs[i].Length; k++)
                {
                    var p = f.Runs[i][k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    float sum = p.x + p.y + p.z;
                    if (float.IsNaN(sum) || float.IsInfinity(sum)) throw new InvalidDataException("시설물 자리가 이상함");
                }
            }
            return f;
        }

        static int Count(BinaryReader r, int each)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > (r.BaseStream.Length - r.BaseStream.Position) / each) throw new InvalidDataException("시설물 개수가 이상함");
            return n;
        }
    }

    /// <summary>세이브에 시설물을 넣고 꺼냄(키 "RoadManager.Fixtures"). 못 읽으면 원본을 따로 두고 덮어쓰지 않음.</summary>
    public sealed class FixtureSave : SerializableDataExtensionBase
    {
        const string Key = "RoadManager.Fixtures";
        const uint Magic = 0x524D4631; // "RMF1"
        const int Format = 1;

        /// <summary>배열째 바꿔 끼움(저장은 시뮬레이션 스레드, 그리기는 메인 스레드).</summary>
        internal static volatile Fixture[] All = new Fixture[0];

        static byte[] whole;
        static bool blocked;

        internal static void Clear()
        {
            All = new Fixture[0];
            whole = null;
            blocked = false;
        }

        public override void OnLoadData()
        {
            Clear();
            byte[] data;
            try
            {
                data = serializableDataManager.LoadData(Key);
            }
            catch (Exception e)
            {
                blocked = true;
                CSModernLog.Exception(e, "시설물 저장 꺼내기 · 이번에는 덮어쓰지 않음");
                return;
            }
            if (data == null || data.Length == 0) return;
            try
            {
                All = Unpack(data);
                CSModernLog.Info($"시설물 {All.Length}개 읽음");
            }
            catch (Exception e)
            {
                whole = data;
                CSModernLog.Exception(e, "시설물 저장 읽기 · 원본을 통째로 둠");
            }
        }

        public override void OnSaveData()
        {
            if (blocked) return;
            try
            {
                if (whole != null)
                {
                    serializableDataManager.SaveData(Key + ".Unread", whole);
                    whole = null;
                }
                var all = All;
                if (all.Length > 0) serializableDataManager.SaveData(Key, Pack(all));
                else serializableDataManager.EraseData(Key);
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "시설물 저장 쓰기");
            }
        }

        internal static byte[] Pack(Fixture[] all)
        {
            using var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Magic);
            w.Write(Format);
            w.Write(all.Length);
            foreach (var f in all) f.Write(w);
            w.Flush();
            return ms.ToArray();
        }

        internal static Fixture[] Unpack(byte[] data)
        {
            using var ms = new MemoryStream(data);
            var r = new BinaryReader(ms);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("머리 표가 다름");
            int format = r.ReadInt32(), n = r.ReadInt32();
            if (format != Format) throw new InvalidDataException("모르는 저장 판 " + format);
            if (n < 0 || n > data.Length) throw new InvalidDataException("개수가 이상함");
            var all = new Fixture[n];
            for (int i = 0; i < n; i++) all[i] = Fixture.Read(r);
            return all;
        }
    }
}
