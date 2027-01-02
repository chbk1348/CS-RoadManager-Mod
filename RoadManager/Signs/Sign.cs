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
        /// <summary>번호 · 이름 칸을 끌어다 쓴 분기점 · 나들목의 번호(0 = 손으로 적음).</summary>
        public int Place;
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
        /// <summary>앞의 갈림목에서 나가는 쪽이 왼쪽(Bundle.LeftExit). 화살표와 판의 좌우를 정함.</summary>
        public bool ExitLeft;
        /// <summary>일본: ETC 전용 판을 덧닮(Faces.Etc 인 종류만).</summary>
        public bool Etc;
        /// <summary>판에서 끈 것. 글은 남으므로 켜면 돌아옴.</summary>
        public Piece Off;
        /// <summary>주의 · 지시 표지 아래의 보조판: 0 없음 · 1 앞으로 남은 거리 · 2 이어지는 구간. 거리는 Distance, 지도에서 찍은 곳은 Goal(없으면 손으로 정한 거리).</summary>
        public byte Sub;
        /// <summary>보조판을 처음 달 때의 거리(m).</summary>
        internal const int SubFirst = 100;
        /// <summary>판 폭 상한(m).</summary>
        public float Room;
        /// <summary>문형: 두 기둥의 옆 자리(차가 가는 쪽의 오른쪽이 +)와 발 높이 차이.</summary>
        public float PostL, PostR, FootL, FootR;
        /// <summary>고가도로 옆면에 붙인 받침: 기둥에서 다리 옆면까지(m, 0 = 땅이나 길 위에 섬). 문형은 왼쪽 · 오른쪽 기둥의 것, 나머지는 기둥에서 왼쪽 · 오른쪽으로 뻗는 것.</summary>
        public float ShelfL, ShelfR;
        /// <summary>문형: 차로 묶음의 왼쪽 끝 · 오른쪽 끝 · 차로 수.</summary>
        public float LaneL, LaneR;
        public int Lanes;

        /// <summary>길을 보고 저절로 채울 노선 · 이름 칸(비트 = 묶음의 첫 칸 번호). 손으로 고치면 지워지고, 옮기면 새 길에 맞춰 다시 채움.</summary>
        public int Auto;

        /// <summary>손으로 돌린 각도(도, 위에서 볼 때 오른쪽이 +) · 옮긴 거리(m, 차가 가는 쪽 기준 오른쪽 · 위 · 앞이 +). At · Yaw 는 길에 맞춘 그대로라 거리 재기와 자리 다시 맞추기에 영향이 없음.</summary>
        public float Turn;
        public Vector3 Shift;

        /// <summary>실제로 서는 자리와 방향.</summary>
        public Vector3 Spot
        {
            get
            {
                float co = Mathf.Cos(Yaw * Mathf.Deg2Rad), si = Mathf.Sin(Yaw * Mathf.Deg2Rad);
                return At + new Vector3(Shift.x * co + Shift.z * si, Shift.y, Shift.z * co - Shift.x * si);
            }
        }
        public float Face => Yaw + Turn;

        /// <summary>고가 받침의 길이: 옆으로 옮긴 만큼 늘이고 줄여 다리 옆면에 닿게. shortcut: 돌린 각도는 셈하지 않음, 고가에서 크게 돌리는 일이 생기면 맞출 것.</summary>
        public float Reach(bool right)
        {
            float shelf = right ? ShelfR : ShelfL;
            return shelf > 0f ? Mathf.Max(0f, shelf + (right != Faces.Gantry(Kind) ? -Shift.x : Shift.x)) : 0f;
        }
        /// <summary>그려 둔 것(그릴 때 만들고, 바뀌거나 지우면 버림).</summary>
        [NonSerialized] public SignModel Model;
        /// <summary>모양을 만들다 실패함: 고칠 때까지 그리지 않음.</summary>
        [NonSerialized] public bool Bad;
        /// <summary>목록에서 살핀 것: 한 번 살핌 · 서 있던 길을 못 찾음 · 그 길이 고속도로.</summary>
        [NonSerialized] public bool Seen, Astray, Fast;
        /// <summary>찍은 곳까지의 거리를 아직 못 쟀음.</summary>
        [NonSerialized] public bool Waiting;
        /// <summary>전광판이 지금 보는 상황과 화면들.</summary>
        [NonSerialized] public Leds.State Now;
        [NonSerialized] public Page[] Pages;
        /// <summary>그림에서 지금 적고 있는 칸(−1 = 없음): 다 적을 때까지 일본어로 바꾸지 않음.</summary>
        [NonSerialized] public int Raw = -1;

        /// <summary>글 칸은 비우고, 고르는 칸(화살표 · 시설)만 처음 값. sample = 보기 글까지 넣음(자가 검사).</summary>
        public static Sign New(Kind k, bool sample = false)
        {
            var d = Faces.Defs(k);
            var s = new Sign { Kind = k, Text = new string[d.Length], To = new Dest[Faces.Rows(k)], Link = new int[d.Length] };
            for (int i = 0; i < d.Length; i++) s.Text[i] = sample || d[i].Type is Field.Turn or Field.Shop or Field.Mark ? d[i].Default : "";
            s.Auto = Roads.Numbers.Slots(k);
            return s;
        }

        public Sign Copy()
        {
            var s = (Sign)MemberwiseClone();
            s.Text = (string[])Text.Clone();
            s.To = (Dest[])To.Clone();
            s.Link = (int[])Link.Clone();
            s.Model = null;
            s.Bad = false;
            return s;
        }

        /// <summary>모양(바탕 · ETC · 끈 것 · 전광판에 보일 것 · 그림으로 고르는 칸)만 같은 새 판. 글 · 거리 · 자리 · 이어진 노선은 처음 상태라 새 자리의 길을 보고 채움.</summary>
        public Sign Alike()
        {
            var s = New(Kind);
            s.Blue = Blue;
            s.Ahead = Ahead;
            s.Etc = Etc;
            s.Off = Off;
            s.Show = Show;
            s.Period = Period;
            s.Sub = Sub;
            if (Sub != 0) s.Distance = SubFirst;
            var d = Faces.Defs(Kind);
            for (int i = 0; i < d.Length; i++)
                if (d[i].Type is Field.Turn or Field.Shop or Field.Mark) s.Text[i] = Text[i];
            return s;
        }

        /// <summary>한국 출구 예고를 화살표 판 ↔ 분기점 Y형으로 바꾼 사본. 나가는 쪽은 Y형에서 실제로 나가는 쪽이고, 다른 쪽에 없는 칸은 빔.</summary>
        public Sign Reshaped()
        {
            bool fork = Kind == Kind.KrAhead;
            var s = Copy();
            s.Kind = fork ? Kind.KrFork : Kind.KrAhead;
            s.Off &= Faces.Parts(s.Kind);
            var d = Faces.Defs(s.Kind);
            s.Text = new string[d.Length];
            s.Link = new int[d.Length];
            for (int i = 0; i < d.Length; i++) s.Text[i] = "";
            // 화살표 판의 칸 → Y형의 칸
            int g = ExitLeft ? 0 : 5, other = 5 - g;
            int[] a = { 0, 1, 2, 3, 6, 7 }, y = { g + 1, g + 2, g + 3, g + 4, 10, 11 };
            for (int i = 0; i < a.Length; i++) s.Text[fork ? y[i] : a[i]] = Text[fork ? a[i] : y[i]];
            s.Link[fork ? g + 1 : 0] = Link[fork ? 0 : g + 1];
            // Y형의 다른 쪽은 새로 생긴 칸이라 길의 노선으로 채우게 둠
            s.Auto = fork ? (Auto & 1) << g + 1 | 1 << other + 1 : Auto >> g + 1 & 1;
            s.Auto |= (fork ? Auto >> 6 & 1 : 0) << 10 | (fork ? 0 : Auto >> 10 & 1) << 6;
            s.Auto |= fork ? (Auto >> 2 & 1) << g + 3 | 1 << other + 3 : (Auto >> g + 3 & 1) << 2;
            if (fork && s.Text[11].Length > 0 && !s.Text[11].EndsWith("분기점")) s.Text[11] += "분기점";
            return s;
        }

        /// <summary>출구점 안내판의 기둥을 바꿈. 글은 두고 모자란 칸만 늘림.</summary>
        public void Restand(Kind k)
        {
            Kind = k;
            var d = Faces.Defs(k);
            int had = Text.Length;
            if (had < d.Length)
            {
                Array.Resize(ref Text, d.Length);
                Array.Resize(ref Link, d.Length);
                for (int i = had; i < d.Length; i++) Text[i] = "";
            }
            if (!Faces.Twin(k)) return;
            Ahead = false; // 갈라지는 끝에 서므로 거리를 안 적음
            Distance = 0;
        }

        /// <summary>자동 채우기가 바꾼 것을 채우기 전(was)으로. 채운 글(filled)을 그 뒤에 고쳤으면 그대로 두고 false.</summary>
        public bool Unfill(Sign was, Sign filled)
        {
            if (string.Join("\n", Text) != string.Join("\n", filled.Text) || Place != filled.Place || Auto != filled.Auto || Goal.Set != filled.Goal.Set || Goal.At != filled.Goal.At) return false;
            for (int i = 0; i < Link.Length; i++)
                if (Link[i] != filled.Link[i]) return false;
            for (int i = 0; i < To.Length; i++)
                if (To[i].Set != filled.To[i].Set || To[i].At != filled.To[i].At) return false; // 거리는 뒤에 재므로 안 봄
            Text = was.Text;
            Link = was.Link;
            To = was.To;
            Goal = was.Goal;
            Place = was.Place;
            Auto = was.Auto;
            Distance = was.Distance;
            return true;
        }

        public string DistanceText => Far(Distance);

        /// <summary>판에 적을 거리.</summary>
        public string Shown => (Off & Piece.Far) != 0 ? "" : DistanceText;

        /// <summary>꺼 둔 칸.</summary>
        public bool Hides(int i) => (Faces.Owns(Kind)[i] & Off) != 0;

        public static string Far(int m) => m <= 0 ? "" : m < 1000 ? m + "m" : (m / 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "km";

        /// <summary>목록에 보일 이름.</summary>
        public string Title
        {
            get
            {
                if (Faces.Notice(Kind)) return NoticeArt.Find(Text[0]).Name;
                string t = "";
                var d = Faces.Defs(Kind);
                for (int i = 0; i < d.Length; i++)
                    if ((d[i].Name is "지명" or "글" || Kind == Kind.KrOut || Faces.Street(Kind) && d[i].Name == "도로 이름") && Text[i].Length > 0) t += (t.Length > 0 ? " · " : "") + Text[i];
                if (Faces.Led(Kind)) t = (Text[0] + " " + Text[1]).Trim();
                return t.Length > 0 ? t : "글 없음";
            }
        }

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Kind);
            var text = Text; // 저장 중에 화면에서 칸 수를 늘려도 센 수와 적는 수가 같게
            w.Write((byte)text.Length);
            foreach (string t in text) w.Write(t);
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
            // 저장(시뮬레이션 스레드) 중에 화면에서 바꿔도 센 수와 적는 수가 같게 사본으로
            var link = (int[])Link.Clone();
            w.Write((byte)Array.FindAll(link, l => l != 0).Length);
            for (int i = 0; i < link.Length; i++)
                if (link[i] != 0) { w.Write((byte)i); w.Write(link[i]); }
            w.Write(Set);
            w.Write(Goal.Set);
            w.Write(Goal.At.x); w.Write(Goal.At.y); w.Write(Goal.At.z);
            w.Write(Show);
            w.Write(Period);
            w.Write(Ahead);
            w.Write(ShelfL); w.Write(ShelfR);
            w.Write(Place);
            w.Write(Turn);
            w.Write(Shift.x); w.Write(Shift.y); w.Write(Shift.z);
            w.Write(Auto);
            w.Write(ExitLeft);
            w.Write(Etc);
            w.Write((byte)Off);
            w.Write(Sub);
        }

        public static Sign Read(BinaryReader r)
        {
            int k = r.ReadByte(), n = r.ReadByte();
            if (!Faces.Placed((Kind)k)) throw new InvalidDataException("모르는 안내판 종류 " + k);
            var s = New((Kind)k);
            // 일본 이정표에 노선 이름이 생기기 전: 한 줄이 번호 · 지명 · 로마자 · 목적지 넷이던 것을 여섯 칸 자리로
            bool old = s.Kind == Kind.JpMiles && n == 12;
            int At(int i) => !old ? i : i / 4 * 6 + (i % 4 == 0 ? 0 : i % 4 + 2);
            // 기둥 양쪽에서 바꾼 판은 안 보이는 뒤 칸의 글도 지님(Restand)
            if (s.Kind is Kind.KrGantry or Kind.KrExitPole && n == Faces.Defs(Kind.KrTwin).Length)
            {
                s.Restand(Kind.KrTwin);
                s.Kind = (Kind)k;
            }
            for (int i = 0; old && i < s.Text.Length; i++) s.Text[i] = ""; // 노선 이름 칸에 보기 글이 남지 않게
            for (int i = 0; i < n; i++)
            {
                string t = r.ReadString();
                if (At(i) < s.Text.Length) s.Text[At(i)] = t;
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
            s.Ahead = Faces.Gore(s.Kind) && s.Distance > 0;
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
                    int at = At(r.ReadByte()), id = r.ReadInt32();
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
            // 길이 끊겨 거리가 0 인 채 저장해도 거리 적기를 켜 둔 것은 남게
            if (r.BaseStream.Position < r.BaseStream.Length) s.Ahead = r.ReadBoolean() && Faces.Gore(s.Kind);
            // 고가도로 받침이 생기기 전의 저장은 여기서 끝남
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                s.ShelfL = r.ReadSingle();
                s.ShelfR = r.ReadSingle();
                if (!(s.ShelfL >= 0f && s.ShelfL < 50f && s.ShelfR >= 0f && s.ShelfR < 50f)) s.ShelfL = s.ShelfR = 0f;
            }
            if (r.BaseStream.Position < r.BaseStream.Length) s.Place = r.ReadInt32();
            // 돌리기 · 옮기기가 생기기 전의 저장은 여기서 끝남. 그때는 보기 글이 남은 칸이 저절로 채울 칸
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                s.Turn = r.ReadSingle();
                s.Shift = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                if (!(Mathf.Abs(s.Turn) <= 360f && s.Shift.magnitude < 100f))
                {
                    s.Turn = 0f;
                    s.Shift = Vector3.zero;
                }
                int auto = r.ReadInt32();
                s.Auto = old ? 0 : auto;
                for (int i = 0; old && i < n; i++) s.Auto |= (auto >> i & 1) << At(i);
            }
            else s.Auto = Roads.Numbers.Untouched(s);
            // 나가는 쪽을 저장하기 전: 그때 그리던 모양(문형과 일본형은 기둥 쪽, 한국 기둥은 늘 오른쪽). 도구를 열면 길을 보고 다시 정함
            s.ExitLeft = r.BaseStream.Position < r.BaseStream.Length ? r.ReadBoolean() : s.Left && (Faces.Gantry(s.Kind) || s.Kind == Kind.JpExitPole);
            if (r.BaseStream.Position < r.BaseStream.Length) s.Etc = r.ReadBoolean();
            if (r.BaseStream.Position < r.BaseStream.Length) s.Off = (Piece)r.ReadByte() & Faces.Parts(s.Kind);
            // 보조판이 생기기 전의 저장은 여기서 끝남
            if (r.BaseStream.Position < r.BaseStream.Length && r.ReadByte() is var sub && sub <= 2 && Faces.Notice(s.Kind)) s.Sub = sub;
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
                    Aside(serializableDataManager, Key, whole);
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

        /// <summary>못 읽은 원본을 빈 이름으로 옮겨 둠(전에 옮겨 둔 것을 덮지 않음).</summary>
        internal static void Aside(ISerializableData to, string key, byte[] data)
        {
            string name = key + ".Unread";
            for (int i = 2; to.LoadData(name) != null; i++) name = key + ".Unread" + i;
            to.SaveData(name, data);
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
