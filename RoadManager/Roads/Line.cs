using System;
using System.Collections.Generic;
using System.IO;
using ColossalFramework.Math;
using CSModernUX;
using ICities;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>노선 종류. 세이브에 번호로 남고, 겹치는 구간의 이름은 앞선 것이 이김.</summary>
    internal enum LineKind { Highway, National, Local }

    /// <summary>길을 따라 지나는 구간 하나와 가는 쪽.</summary>
    internal struct Step { public ushort Seg; public bool ToEnd; }

    /// <summary>한 방향으로 지나는 길.</summary>
    internal sealed class Path
    {
        public static readonly Path None = new();

        public Step[] Steps = new Step[0];
        /// <summary>구간마다 지나는 부분만 자른 곡선(가는 쪽으로).</summary>
        public Bezier3[] Curves = new Bezier3[0];
        public float[] Lengths = new float[0];
    }

    /// <summary>노선 하나. 저장하는 것은 찍은 점이고(도로를 업그레이드하면 구간 번호가 바뀌므로), 지나는 구간은 점에서 다시 찾음.</summary>
    internal sealed class Line
    {
        public int Id;
        public bool Japan;
        public LineKind Kind = LineKind.National;
        public string No = "", Name = "", Roman = "";
        /// <summary>1km마다 거리 표지.</summary>
        public bool Posts = true;
        public Vector3[] Points = new Vector3[0];

        // 찾은 것(저장하지 않음). There = 찍은 차례로, Back = 거꾸로 가는 길
        public Path There = Path.None, Back = Path.None;
        public float[] Legs = new float[0];
        public float Length;
        public bool Solved, Broken;
        /// <summary>지도에 긋는 곡선: 두 방향이 같은 길이면 한 번만.</summary>
        public Bezier3[] Shown = new Bezier3[0];

        public void Show()
        {
            var on = new HashSet<ushort>();
            var all = new List<Bezier3>();
            foreach (var p in new[] { There, Back })
            {
                var seen = new HashSet<ushort>(on);
                for (int i = 0; i < p.Steps.Length; i++)
                    if (!seen.Contains(p.Steps[i].Seg)) { on.Add(p.Steps[i].Seg); all.Add(p.Curves[i]); }
            }
            Shown = all.ToArray();
            Marks = Along(There.Steps.Length > 0 ? There : Back);
            if (Split) Centre(Marks, Back.Curves);
        }

        /// <summary>상행 · 하행이 따로 깔린 곳에서는 마크를 한쪽 길이 아니라 두 길의 가운데로. 60m 넘게 떨어진 곳은 그대로.</summary>
        internal static void Centre(Vector3[] marks, Bezier3[] other)
        {
            for (int i = 0; i < marks.Length; i++)
            {
                float min = 60f * 60f;
                var near = marks[i];
                foreach (var c in other)
                {
                    float d = c.DistanceSqr(marks[i], out float u);
                    if (d >= min) continue;
                    min = d;
                    near = c.Position(u);
                }
                marks[i] = (marks[i] + near) * 0.5f;
            }
        }

        /// <summary>길 위에 띄우는 이름과 그림(처음 보일 때 만듦). 다 그은 노선의 글은 바뀌지 않고 통째로 바꿔 끼움.</summary>
        public string Tag;
        public Texture2D Badge;
        public bool Drawn;
        /// <summary>그림을 만들 때의 화면 배율.</summary>
        public float DrawnAt;

        /// <summary>노선 표시를 띄울 자리: 길을 따라 500m 마다(짧은 노선은 가운데 하나).</summary>
        public Vector3[] Marks = new Vector3[0];

        internal static Vector3[] Along(Path p)
        {
            var at = new List<Vector3>();
            float total = 0f, done = 0f;
            foreach (float d in p.Lengths) total += d;
            float next = Mathf.Min(total, Lines.MarkEvery) * 0.5f;
            for (int i = 0; i < p.Lengths.Length; i++)
            {
                for (; next < done + p.Lengths[i]; next += Lines.MarkEvery) at.Add(p.Curves[i].Position((next - done) / p.Lengths[i]));
                done += p.Lengths[i];
            }
            return at.ToArray();
        }

        /// <summary>상행과 하행이 다른 길로 감.</summary>
        public bool Split => There.Steps.Length > 0 && Back.Steps.Length > 0 && Shown.Length > There.Steps.Length;

        public Line Copy()
        {
            var l = (Line)MemberwiseClone();
            l.Points = (Vector3[])Points.Clone();
            l.Tag = null;
            l.Badge = null;
            return l;
        }

        /// <summary>목록과 도로 이름에 쓰는 이름. 번호와 이름이 다 비면 빈 글.</summary>
        public string Label
        {
            get
            {
                string no = No.Trim(), name = Name.Trim();
                if (no.Length == 0) return name;
                if (Kind == LineKind.Highway) return Japan ? (no + " " + name).Trim() : name.Length > 0 ? name : "고속도로 " + no + "호선";
                string road = Japan ? (Kind == LineKind.National ? "国道" : "県道") + no + "号" : (Kind == LineKind.National ? "국도 " : "지방도 ") + no + "호선";
                return (road + " " + name).Trim();
            }
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Id);
            w.Write(Japan);
            w.Write((byte)Kind);
            w.Write(No);
            w.Write(Name);
            w.Write(Roman);
            w.Write(Posts);
            w.Write(Points.Length);
            foreach (var p in Points) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
        }

        public static Line Read(BinaryReader r)
        {
            var l = new Line { Id = r.ReadInt32(), Japan = r.ReadBoolean(), Kind = (LineKind)r.ReadByte(), No = r.ReadString(), Name = r.ReadString(), Roman = r.ReadString(), Posts = r.ReadBoolean() };
            int n = r.ReadInt32();
            if (l.Kind > LineKind.Local || n < 0 || n > (r.BaseStream.Length - r.BaseStream.Position) / 12) throw new InvalidDataException("노선 자료가 이상함");
            l.Points = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                l.Points[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                float sum = l.Points[i].x + l.Points[i].y + l.Points[i].z;
                if (float.IsNaN(sum) || float.IsInfinity(sum)) throw new InvalidDataException("노선 점이 이상함");
            }
            return l;
        }
    }

    /// <summary>노선 모음: 길 찾기 차례와, 다 찾은 뒤 도로 이름 · 거리 표지 맞추기. 메인 스레드 전용(All 은 저장할 때 시뮬레이션 스레드도 읽음).</summary>
    internal static class Lines
    {
        internal const float MarkEvery = 500f;

        /// <summary>배열째 바꿔 끼움.</summary>
        internal static volatile Line[] All = new Line[0];
        /// <summary>다음 번호(지운 번호를 다시 쓰지 않음: 안내판이 번호로 이어짐).</summary>
        internal static int Next = 1;
        /// <summary>세이브에서 막 읽어 아직 길을 찾지 않음.</summary>
        internal static volatile bool Fresh;

        static readonly List<Line> jobs = new();
        static Finder finder;
        static bool settle;

        internal static Line Find(int id)
        {
            foreach (var l in All)
                if (l.Id == id) return l;
            return null;
        }

        /// <summary>이 노선의 길을 (다시) 찾음. 긋는 중인 것은 먼저.</summary>
        internal static void Solve(Line l, bool first = false)
        {
            if (finder != null && finder.Line == l) finder = null;
            jobs.Remove(l);
            if (first) { finder = null; jobs.Insert(0, l); }
            else jobs.Add(l);
        }

        /// <summary>도로가 바뀌었을 때 · 도시를 열었을 때.</summary>
        internal static void SolveAll()
        {
            foreach (var l in All) Solve(l);
            if (Editor.Drawing != null) Solve(Editor.Drawing);
            Places.Again();
            settle = true;
        }

        /// <summary>새로 찍은 점을 덜 돌아가는 자리에 끼움: 끝에 잇기 · 시작 앞에 잇기 · 두 점 사이.</summary>
        internal static Vector3[] Insert(Vector3[] all, Vector3 p)
        {
            int at = all.Length;
            float min = at == 0 ? 0f : Vector3.Distance(all[at - 1], p);
            for (int i = 0; i < all.Length && all.Length > 1; i++)
            {
                float more = Vector3.Distance(all[i], p);
                if (i > 0) more += Vector3.Distance(all[i - 1], p) - Vector3.Distance(all[i - 1], all[i]);
                if (more >= min) continue;
                min = more;
                at = i;
            }
            var list = new List<Vector3>(all);
            list.Insert(at, p);
            return list.ToArray();
        }

        /// <summary>노선이 바뀜: 길을 다 찾으면 이름과 거리 표지를 맞춤.</summary>
        internal static void Changed() => settle = true;

        internal static void Tick()
        {
            try
            {
                if (Fresh)
                {
                    Fresh = false;
                    SolveAll();
                }
                if (Names.Renamed)
                {
                    Names.Renamed = false;
                    Numbers.Sync();
                }
                if (finder == null && jobs.Count > 0) finder = new Finder(jobs[0]);
                if (finder != null)
                {
                    if (!finder.Tick()) return;
                    jobs.Remove(finder.Line);
                    finder = null;
                }
                if (!settle || jobs.Count > 0) return;
                settle = false;
                Names.Sync();
                Numbers.Sync();
                Posts.Rebuild();
            }
            catch (Exception e)
            {
                if (jobs.Count > 0) jobs.RemoveAt(0);
                finder = null;
                CSModernLog.Exception(e, "노선 길 찾기 · 이 노선은 건너뜀");
            }
        }

        internal static void Clear()
        {
            All = new Line[0];
            Next = 1;
            Fresh = false;
            jobs.Clear();
            finder = null;
            settle = false;
            Finder.Clear();
            Names.Clear();
            Numbers.Clear();
            Posts.Clear();
        }
    }

    /// <summary>세이브에 노선과 바꾸기 전 도로 이름을 넣고 꺼냄(키 "RoadManager.Lines"). 못 읽으면 원본을 따로 두고 덮어쓰지 않음.</summary>
    public sealed class LineSave : SerializableDataExtensionBase
    {
        const string Key = "RoadManager.Lines";
        const uint Magic = 0x524D4C31; // "RML1"
        /// <summary>판 2: 바꾼 이름의 구간 번호 32비트(한도 모드의 전체 모드는 65535 를 넘음).</summary>
        const int Format = 2;

        static byte[] whole;
        static bool blocked;

        public override void OnLoadData()
        {
            Lines.Clear();
            whole = null;
            blocked = false;
            byte[] data;
            try
            {
                data = serializableDataManager.LoadData(Key);
            }
            catch (Exception e)
            {
                blocked = true;
                CSModernLog.Exception(e, "노선 저장 꺼내기 · 이번에는 덮어쓰지 않음");
                return;
            }
            if (data == null || data.Length == 0) return;
            try
            {
                Lines.All = Unpack(data, Names.Kept, out Lines.Next, out Names.Off);
                Lines.Fresh = true;
                Names.Publish();
                CSModernLog.Info($"노선 {Lines.All.Length}개 · 바꾼 도로 이름 {Names.Kept.Count}곳 읽음");
            }
            catch (Exception e)
            {
                Lines.Clear();
                whole = data;
                CSModernLog.Exception(e, "노선 저장 읽기 · 원본을 통째로 둠");
            }
        }

        public override void OnSaveData()
        {
            if (blocked) return;
            try
            {
                if (whole != null)
                {
                    SignSave.Aside(serializableDataManager, Key, whole);
                    whole = null;
                }
                var all = Lines.All;
                if (all.Length > 0 || Names.Kept.Count > 0 || Names.Off) serializableDataManager.SaveData(Key, Packed(all));
                else serializableDataManager.EraseData(Key);
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "노선 저장 쓰기");
            }
        }

        /// <summary>메인 스레드가 이름 표를 고치는 사이 훑다 던지면 잠깐 쉬고 다시(세 번).</summary>
        static byte[] Packed(Line[] all)
        {
            for (int left = 2; ; left--)
            {
                try { return Pack(all, Names.Kept, Lines.Next, Names.Off); }
                catch (InvalidOperationException) when (left > 0) { System.Threading.Thread.Sleep(10); }
            }
        }

        internal static byte[] Pack(Line[] all, Dictionary<ushort, Names.Was> kept, int next, bool off)
        {
            using var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Magic);
            w.Write(Format);
            w.Write(next);
            w.Write(off);
            w.Write(all.Length);
            foreach (var l in all) l.Write(w);
            w.Write(kept.Count);
            foreach (var k in kept)
            {
                w.Write((uint)k.Key);
                w.Write(k.Value.Old);
                w.Write(k.Value.Now);
            }
            w.Flush();
            return ms.ToArray();
        }

        static ushort ReadId(BinaryReader r, int format) => (ushort)(format >= 2 ? r.ReadUInt32() : r.ReadUInt16());

        internal static Line[] Unpack(byte[] data, Dictionary<ushort, Names.Was> kept, out int next, out bool off)
        {
            using var ms = new MemoryStream(data);
            var r = new BinaryReader(ms);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("머리 표가 다름");
            int format = r.ReadInt32();
            if (format < 1 || format > Format) throw new InvalidDataException("모르는 저장 판 " + format);
            next = r.ReadInt32();
            off = r.ReadBoolean();
            int n = r.ReadInt32();
            if (n < 0 || n > data.Length) throw new InvalidDataException("개수가 이상함");
            var all = new Line[n];
            for (int i = 0; i < n; i++) all[i] = Line.Read(r);
            kept.Clear();
            for (int i = r.ReadInt32(); i > 0; i--)
            {
                ushort id = ReadId(r, format);
                kept[id] = new Names.Was { Old = r.ReadString(), Now = r.ReadString() };
            }
            return all;
        }
    }
}
