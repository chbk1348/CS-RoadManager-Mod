using System;
using System.Collections.Generic;
using System.IO;
using CSModernUX;
using ICities;
using UnityEngine;

namespace RoadManager.Signs
{
    /// <summary>이정표 한 줄의 목적지와 도로를 따라 잰 거리(m, 0 = 모름).</summary>
    internal struct Dest
    {
        public bool Set;
        public Vector3 At;
        public int Distance;
    }

    /// <summary>놓은 안내판 하나. 자리는 길 끝선에 맞춘 뒤의 값이라 도로를 지워도 그대로 남음.</summary>
    internal sealed class Sign
    {
        public Kind Kind;
        public string[] Text;
        /// <summary>한국 방향 예고: 시내 파랑(아니면 교외 녹색).</summary>
        public bool Blue;
        /// <summary>교차로나 나가는 곳까지 잰 거리(m, 0 = 모름).</summary>
        public int Distance;
        /// <summary>문형: 나가는 곳까지 거리를 적음. 저장에는 거리가 있는지로 남음.</summary>
        public bool Ahead;
        /// <summary>이정표: 줄마다 목적지(다른 종류는 0칸).</summary>
        public Dest[] To;
        /// <summary>칸마다 이어진 노선 번호(0 = 직접 적음). 노선 묶음의 첫 칸에만 있음(Links).</summary>
        public int[] Link;
        /// <summary>함께 세운 한 벌의 번호(0 = 따로 세움).</summary>
        public int Set;
        /// <summary>거리를 재는 갈림목(비면 앞으로 처음 갈라지는 곳).</summary>
        public Dest Goal;
        /// <summary>전광판: 보여 줄 것(Topic 마다 1비트) · 화면이 바뀌는 시간(초).</summary>
        public byte Show = Leds.AllShown, Period = 4;

        /// <summary>기둥 발. 문형은 길 가운데 선 위.</summary>
        public Vector3 At;
        /// <summary>차가 가는 쪽(도, 유니티 Y 회전). 판 앞면은 그 반대를 봄.</summary>
        public float Yaw;
        /// <summary>기둥이 차가 가는 쪽의 왼쪽에 섬.</summary>
        public bool Left;
        /// <summary>판 폭 상한(m).</summary>
        public float Room;
        /// <summary>문형: 두 기둥의 옆 자리(차가 가는 쪽의 오른쪽이 +)와 발 높이 차이.</summary>
        public float PostL, PostR, FootL, FootR;
        /// <summary>문형: 차로 묶음의 왼쪽 끝 · 오른쪽 끝 · 차로 수.</summary>
        public float LaneL, LaneR;
        public int Lanes;

        /// <summary>그려 둔 것(그릴 때 만들고, 바뀌거나 지우면 버림).</summary>
        [NonSerialized] public SignModel Model;
        /// <summary>전광판이 지금 보는 상황과 화면들.</summary>
        [NonSerialized] public Leds.State Now;
        [NonSerialized] public Page[] Pages;

        public static Sign New(Kind k)
        {
            var d = Faces.Defs(k);
            var s = new Sign { Kind = k, Text = new string[d.Length], To = new Dest[Faces.Rows(k)], Link = new int[d.Length] };
            for (int i = 0; i < d.Length; i++) s.Text[i] = d[i].Default;
            return s;
        }

        public Sign Copy()
        {
            var s = (Sign)MemberwiseClone();
            s.Text = (string[])Text.Clone();
            s.To = (Dest[])To.Clone();
            s.Link = (int[])Link.Clone();
            s.Model = null;
            return s;
        }

        public string DistanceText => Far(Distance);

        public static string Far(int m) => m <= 0 ? "" : m < 1000 ? m + "m" : (m / 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "km";

        /// <summary>목록에 보일 이름.</summary>
        public string Title
        {
            get
            {
                string t = "";
                var d = Faces.Defs(Kind);
                for (int i = 0; i < d.Length; i++)
                    if ((d[i].Name == "지명" || Kind == Kind.KrOut) && Text[i].Length > 0) t += (t.Length > 0 ? " · " : "") + Text[i];
                if (Faces.Led(Kind)) t = (Text[0] + " " + Text[1]).Trim();
                return t.Length > 0 ? t : "글 없음";
            }
        }

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Kind);
            w.Write((byte)Text.Length);
            foreach (string t in Text) w.Write(t);
            w.Write(Blue);
            w.Write(Distance);
            w.Write(At.x); w.Write(At.y); w.Write(At.z);
            w.Write(Yaw);
            w.Write(Left);
            // 첫 값은 예전에 쓰던 자리(판 폭에서 나오므로 이제 안 씀)
            foreach (float v in new[] { 0f, Room, PostL, PostR, FootL, FootR, LaneL, LaneR }) w.Write(v);
            w.Write((byte)Lanes);
            foreach (var t in To)
            {
                w.Write(t.Set);
                w.Write(t.At.x); w.Write(t.At.y); w.Write(t.At.z);
                w.Write(t.Distance);
            }
            w.Write((byte)Array.FindAll(Link, l => l != 0).Length);
            for (int i = 0; i < Link.Length; i++)
                if (Link[i] != 0) { w.Write((byte)i); w.Write(Link[i]); }
            w.Write(Set);
            w.Write(Goal.Set);
            w.Write(Goal.At.x); w.Write(Goal.At.y); w.Write(Goal.At.z);
            w.Write(Show);
            w.Write(Period);
        }

        public static Sign Read(BinaryReader r)
        {
            int k = r.ReadByte(), n = r.ReadByte();
            if (!Faces.Placed((Kind)k)) throw new InvalidDataException("모르는 안내판 종류 " + k);
            var s = New((Kind)k);
            for (int i = 0; i < n; i++)
            {
                string t = r.ReadString();
                if (i < s.Text.Length) s.Text[i] = t;
            }
            s.Blue = r.ReadBoolean();
            s.Distance = r.ReadInt32();
            s.At = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            s.Yaw = r.ReadSingle();
            s.Left = r.ReadBoolean();
            r.ReadSingle();
            s.Room = r.ReadSingle(); s.PostL = r.ReadSingle(); s.PostR = r.ReadSingle();
            s.FootL = r.ReadSingle(); s.FootR = r.ReadSingle(); s.LaneL = r.ReadSingle(); s.LaneR = r.ReadSingle();
            s.Lanes = r.ReadByte();
            s.Ahead = Faces.Gantry(s.Kind) && s.Distance > 0;
            float sum = s.At.x + s.At.y + s.At.z + s.Yaw + s.Room + s.PostL + s.PostR + s.FootL + s.FootR + s.LaneL + s.LaneR;
            for (int i = 0; i < s.To.Length; i++)
            {
                s.To[i] = new Dest { Set = r.ReadBoolean(), At = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), Distance = r.ReadInt32() };
                sum += s.To[i].At.x + s.To[i].At.y + s.To[i].At.z;
            }
            if (float.IsNaN(sum) || float.IsInfinity(sum) || s.PostR - s.PostL > 200f) throw new InvalidDataException("안내판 자리가 이상함");
            // 노선 연결이 생기기 전의 저장은 여기서 끝남
            if (r.BaseStream.Position < r.BaseStream.Length)
                for (int n2 = r.ReadByte(); n2 > 0; n2--)
                {
                    int at = r.ReadByte(), id = r.ReadInt32();
                    if (at < s.Link.Length) s.Link[at] = id;
                }
            // 한 벌이 생기기 전의 저장은 여기서 끝남
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                s.Set = r.ReadInt32();
                s.Goal = new Dest { Set = r.ReadBoolean(), At = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) };
                float goal = s.Goal.At.x + s.Goal.At.y + s.Goal.At.z;
                if (float.IsNaN(goal) || float.IsInfinity(goal)) s.Goal = default;
            }
            // 전광판이 생기기 전의 저장은 여기서 끝남
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                s.Show = r.ReadByte();
                s.Period = r.ReadByte();
            }
            return s;
        }
    }

    /// <summary>
    /// 세이브에 안내판을 넣고 꺼냄(키 "RoadManager.Signs"). 모드를 빼면 이 자료만 남고 세이브는 그대로 열림.
    /// 못 읽은 것은 원본을 두었다가 저장할 때 그대로 다시 씀(판이 맞지 않아도 안내판을 잃지 않게).
    /// </summary>
    public sealed class SignSave : SerializableDataExtensionBase
    {
        const string Key = "RoadManager.Signs";
        const uint Magic = 0x524D5331; // "RMS1"
        const int Format = 1;

        /// <summary>놓은 안내판. 배열째 바꿔 끼워 저장(시뮬레이션 스레드)과 그리기(메인 스레드)가 부딪히지 않음.</summary>
        internal static volatile Sign[] All = new Sign[0];

        static byte[] whole;
        static readonly List<byte[]> unread = new();
        static bool blocked;

        internal static void Clear()
        {
            All = new Sign[0];
            whole = null;
            unread.Clear();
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
                CSModernLog.Exception(e, "안내판 저장 꺼내기 · 이번에는 덮어쓰지 않음");
                return;
            }
            if (data == null || data.Length == 0) return;
            try
            {
                All = Unpack(data, unread).ToArray();
                CSModernLog.Info($"안내판 {All.Length}개 읽음" + (unread.Count > 0 ? $" · 못 읽은 {unread.Count}개는 원본을 둠" : ""));
            }
            catch (Exception e)
            {
                unread.Clear();
                whole = data;
                CSModernLog.Exception(e, "안내판 저장 읽기 · 원본을 통째로 둠");
            }
        }

        public override void OnSaveData()
        {
            if (blocked) return;
            try
            {
                var all = All;
                if (whole != null)
                {
                    // 통째로 못 읽은 원본은 따로 옮겨 두고 새로 놓은 것만 본 키에
                    serializableDataManager.SaveData(Key + ".Unread", whole);
                    whole = null;
                }
                if (all.Length + unread.Count > 0) serializableDataManager.SaveData(Key, Pack(all, unread));
                else serializableDataManager.EraseData(Key);
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "안내판 저장 쓰기");
            }
        }

        internal static byte[] Pack(Sign[] all, List<byte[]> raw)
        {
            using var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Magic);
            w.Write(Format);
            w.Write(all.Length + raw.Count);
            foreach (var s in all)
            {
                using var one = new MemoryStream();
                s.Write(new BinaryWriter(one));
                w.Write((int)one.Length);
                w.Write(one.ToArray());
            }
            foreach (var b in raw)
            {
                w.Write(b.Length);
                w.Write(b);
            }
            w.Flush();
            return ms.ToArray();
        }

        internal static List<Sign> Unpack(byte[] data, List<byte[]> raw)
        {
            var list = new List<Sign>();
            using var ms = new MemoryStream(data);
            var r = new BinaryReader(ms);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("머리 표가 다름");
            int format = r.ReadInt32(), n = r.ReadInt32();
            if (format != Format) throw new InvalidDataException("모르는 저장 판 " + format);
            if (n < 0 || n > data.Length / 4) throw new InvalidDataException("개수가 이상함");
            for (int i = 0; i < n; i++)
            {
                int len = r.ReadInt32();
                if (len < 0 || len > ms.Length - ms.Position) throw new InvalidDataException("잘린 저장");
                var block = r.ReadBytes(len);
                try
                {
                    list.Add(Sign.Read(new BinaryReader(new MemoryStream(block))));
                }
                catch (Exception e)
                {
                    raw.Add(block);
                    CSModernLog.Exception(e, "안내판 하나 읽기 · 원본을 두고 건너뜀");
                }
            }
            return list;
        }
    }
}
