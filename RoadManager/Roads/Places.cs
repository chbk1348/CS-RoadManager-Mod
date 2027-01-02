using System;
using System.Collections.Generic;
using System.IO;
using ColossalFramework;
using CSModernUX;
using ICities;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>고속도로에 붙은 곳의 종류. 세이브에 번호로 남으므로 차례를 바꾸지 않음. Not = 손으로 '아님'으로 둔 것.</summary>
    internal enum PlaceKind { Jct, Ic, Sa, Pa, Toll, Not }

    /// <summary>분기점 · 나들목 · 휴게소 · 요금소 하나: 저절로 찾은 자리에 번호와 이름을 적어 안내판이 끌어다 씀.</summary>
    internal sealed class Place
    {
        public int Id;
        public PlaceKind Kind;
        /// <summary>종류를 손으로 정함(다시 판정해도 안 바뀜) · 손으로 찍음(길에서 못 찾아도 남음).</summary>
        public bool Fixed, Added;
        /// <summary>글을 손으로 적음(처음 넣은 구역 이름 그대로면 false).</summary>
        public bool Edited;
        public string No = "", Name = "", Roman = "";
        public Vector3 At;

        // 찾은 것(저장하지 않음)
        public PlaceKind Judged;
        public bool Lost;
        /// <summary>요금소 건물들.</summary>
        public ushort[] Booths = new ushort[0];
        /// <summary>휴게소가 상행 · 하행에 따로 있으면 그 들어가는 곳마다 하나(지도 이름표의 자리).</summary>
        public Side[] Sides = new Side[0];

        /// <summary>방향: 상행 = 노선의 기점(처음 찍은 점) 쪽으로, 하행 = 기점에서 멀어짐, 0 = 모름.</summary>
        internal const byte Up = 1, Down = 2;

        internal sealed class Side
        {
            public ushort Node;
            public Vector3 At;
            public byte Way;
        }

        /// <summary>지도에 띄울 이름표 수 · i 번째의 자리와 방향. 휴게소만 방향마다 따로.</summary>
        public int Spots => Kind is PlaceKind.Sa or PlaceKind.Pa && Sides.Length > 0 ? Sides.Length : 1;

        public bool Spot(int i, out Vector3 at, out byte way)
        {
            at = At;
            way = 0;
            if (Kind is not (PlaceKind.Sa or PlaceKind.Pa) || Sides.Length == 0) return true;
            at = Sides[i].At;
            way = Sides[i].Way;
            for (int k = 0; k < i && way != 0; k++)
                if (Sides[k].Way == way) return false; // 같은 방향에 들어가는 곳이 둘이면 이름표는 하나
            return true;
        }

        public bool Named => No.Trim().Length + Name.Trim().Length > 0;

        /// <summary>안내판에 적는 이름: 분기점은 뒷말을 붙이고(적었으면 그대로), 나들목은 이름만.</summary>
        public string Called(bool korean)
        {
            string n = Name.Trim();
            if (n.Length == 0) return "";
            // 일본형에는 뒷말이 JCT. · SA 로 붙으므로 한글 뒷말은 뺌
            if (!korean && Kind != PlaceKind.Ic && n.Length > 3 && (n.EndsWith("분기점") || n.EndsWith("휴게소"))) n = n.Substring(0, n.Length - 3).Trim();
            if (Kind == PlaceKind.Jct) return korean ? n.EndsWith("분기점") ? n : n + "분기점" : n.EndsWith("JCT") || n.EndsWith("JCT.") ? n : n + "JCT.";
            if (Kind is PlaceKind.Sa or PlaceKind.Pa) return korean ? n.EndsWith("휴게소") ? n : n + "휴게소" : n.EndsWith("A") ? n : n + (Kind == PlaceKind.Sa ? "SA" : "PA");
            return n;
        }

        /// <summary>글로 말할 때의 이름. 늘 '분기점' · '나들목' · '휴게소' · '요금소'로 끝남. 이름이 없으면 번호, 번호도 없으면 뒷말만.</summary>
        public string Spoken
        {
            get
            {
                string n = Bare(Name), no = No.Trim(), end = Kind switch { PlaceKind.Jct => "분기점", PlaceKind.Ic => "나들목", PlaceKind.Toll => "요금소", _ => "휴게소" };
                return n.Length > 0 ? n + " " + end : no.Length > 0 ? no + "번 " + end : end;
            }
        }

        /// <summary>일본 요금소 예고에 적는 이름과 로마자(예: 大阪料金所 · Osaka TOLL GATE). 나들목에서 따온 이름이면 IC 를 뺌.</summary>
        public string Gate => Name.Trim().Length == 0 ? "" : Bare(Name) + (Reading.Korean(Bare(Name)) ? " 料金所" : "料金所");
        public string GateRoman
        {
            get
            {
                string r = Bare(Read(false));
                return r.Length == 0 || r.EndsWith("GATE", StringComparison.OrdinalIgnoreCase) ? r : r + " TOLL GATE";
            }
        }

        /// <summary>안내판에 적는 로마자: 비워 두었으면 이름을 읽은 것.</summary>
        public string Read(bool korean) => Roman.Trim().Length > 0 ? Roman.Trim() : Reading.Roman(Name, korean);

        public string Title => Named ? Tag : "이름 없음";

        string tag, tagNo, tagName;
        /// <summary>번호와 이름(없으면 빈 글). 지도에 늘 떠 있어 바뀔 때만 다시 합침.</summary>
        public string Tag
        {
            get
            {
                if (tag != null && tagNo == No && tagName == Name) return tag;
                tagNo = No;
                tagName = Name;
                return tag = (No.Trim() + " " + Name.Trim()).Trim();
            }
        }

        readonly string[][] sign = new string[3][];
        string signNo, signName, signRoman;
        PlaceKind signKind;
        bool signKorean;
        /// <summary>
        /// 지도 이름표의 글: 로마자 · 그 나라 말(예: Osaka JCT · 大阪JCT). 이름이 없거나, 못 읽거나, 한자로 못 바꾼 이름(가타카나는 안 적음)이면 한 줄. 늘 떠 있어 바뀔 때만 다시 지음.
        /// 일본의 휴게소를 한국어로 적었으면 첫 줄은 한국어(예: 오사카 휴게소(상행) · 大阪 SA (上り)).
        /// </summary>
        public string[] Label(bool korean, byte way = 0)
        {
            if (signNo != No || signName != Name || signRoman != Roman || signKind != Kind || signKorean != korean) Array.Clear(sign, 0, sign.Length);
            else if (sign[way] != null) return sign[way];
            signNo = No;
            signName = Name;
            signRoman = Roman;
            signKind = Kind;
            signKorean = korean;
            string end = Kind switch { PlaceKind.Jct => "JCT", PlaceKind.Ic => "IC", PlaceKind.Sa => "SA", PlaceKind.Pa => "PA", PlaceKind.Toll => korean ? "요금소" : "料金所", _ => "숨김" };
            string name = Bare(Name), roman = Bare(Read(korean));
            if (name.Length == 0) return sign[way] = new[] { (end + " " + No.Trim()).Trim() + Toward(korean, way) };
            bool rest = Kind is PlaceKind.Sa or PlaceKind.Pa, kana = !korean && Reading.Kanaed(name);
            if (rest)
            {
                string kor = name + (Kind == PlaceKind.Sa ? " 휴게소" : " PA") + Toward(true, way), jp = Reading.Japanese(name) + " " + end + Toward(false, way);
                string first = !korean && Reading.Korean(name) ? kor : roman.Length == 0 || roman == name ? null : roman + " " + end, last = korean ? kor : jp;
                return sign[way] = kana ? new[] { kor } : first == null ? new[] { last } : new[] { first, last };
            }
            string own = (korean || kana ? name : Reading.Japanese(name)) + end, latin = roman + " " + (Kind == PlaceKind.Toll ? "TG" : end);
            return sign[way] = roman.Length == 0 || roman == name ? new[] { own } : kana ? new[] { latin } : new[] { latin, own };
        }

        static string Toward(bool korean, byte way) => way == 0 ? "" : korean ? way == Up ? "(상행)" : "(하행)" : way == Up ? " (上り)" : " (下り)";

        static readonly string[] Ends = { "분기점", "나들목", "휴게소", "요금소", "톨게이트", "料金所", "JCT.", "JCT", "IC", "SA", "PA" };

        /// <summary>적은 이름에 이미 붙은 뒷말을 뗌(두 번 붙지 않게).</summary>
        static string Bare(string name)
        {
            name = name.Trim();
            foreach (string e in Ends)
                if (name.Length > e.Length && name.EndsWith(e, StringComparison.Ordinal)) return name.Substring(0, name.Length - e.Length).Trim();
            return name;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Id);
            // 손으로 바꾼 종류면 윗자리에 길로 본 판정도(요금소를 숨겨도 다시 열 때 그 요금소인 줄 알게)
            w.Write((byte)((int)Kind | (Kind != Judged ? (int)Judged + 1 << 4 : 0)));
            w.Write(Fixed);
            w.Write(Added);
            w.Write(Edited);
            w.Write(No); w.Write(Name); w.Write(Roman);
            w.Write(At.x); w.Write(At.y); w.Write(At.z);
        }

        public static Place Read(BinaryReader r)
        {
            int id = r.ReadInt32(), kind = r.ReadByte();
            var p = new Place { Id = id, Kind = (PlaceKind)(kind & 15), Judged = (PlaceKind)(kind > 15 ? (kind >> 4) - 1 : kind), Fixed = r.ReadBoolean(), Added = r.ReadBoolean(), Edited = r.ReadBoolean(), No = r.ReadString(), Name = r.ReadString(), Roman = r.ReadString(), At = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) };
            float sum = p.At.x + p.At.y + p.At.z;
            if (p.Kind > PlaceKind.Not || p.Judged > PlaceKind.Not || float.IsNaN(sum) || float.IsInfinity(sum)) throw new InvalidDataException("분기점 자료가 이상함");
            return p;
        }
    }

    /// <summary>한 갈림목이나 요금소를 판정한 것.</summary>
    internal sealed class Gore
    {
        public ushort Node, Booth;
        public PlaceKind Kind;
        public Vector3 At;
        /// <summary>연결로들의 가운데(휴게소가 있는 쪽).</summary>
        public Vector3 Mid;
        public ushort[] Ramps = new ushort[0];
    }

    /// <summary>
    /// 갈림목을 모두 훑어 분기점 · 나들목 · 휴게소를 가리고, 요금소 건물을 더해 가까운 것끼리 묶음. 메인 스레드 전용.
    /// 글을 손으로 적은 것과 손으로 고친 것은 길을 못 찾아도 남김.
    /// </summary>
    internal static class Places
    {
        /// <summary>같은 곳으로 묶는 거리(m): 분기점 · 나들목 / 휴게소 · 요금소. 다시 찾은 것을 앞의 것과 잇는 거리.</summary>
        const float Together = 700f, Close = 350f, Same = 600f;

        /// <summary>배열째 바꿔 끼움.</summary>
        internal static volatile Place[] All = new Place[0];
        internal static int Next = 1;
        /// <summary>한 바퀴를 다 훑은 적이 있음.</summary>
        internal static bool Ready;

        static readonly Dictionary<ushort, int> of = new();
        static readonly List<Gore> gores = new();
        /// <summary>요금소 건물의 자리와 그것이 든 곳.</summary>
        static readonly List<KeyValuePair<Vector3, int>> booths = new();
        static Judge judge;
        static int scan = -1;
        static HashSet<ushort> rest;

        internal static void Clear()
        {
            All = new Place[0];
            Next = 1;
            Ready = false;
            of.Clear();
            booths.Clear();
            gores.Clear();
            judge = null;
            scan = -1;
            rest = null;
        }

        /// <summary>자가 검사 뒤: 갈림목 표를 비움(다시 훑으며 채움).</summary>
        internal static void Forget()
        {
            of.Clear();
            booths.Clear();
        }

        internal static Place Find(int id)
        {
            foreach (var p in All)
                if (p.Id == id) return p;
            return null;
        }

        /// <summary>이 갈림목이 든 곳(없으면 null).</summary>
        internal static Place Of(ushort node) => of.TryGetValue(node, out int id) ? Shown(Find(id)) : null;

        static Place Shown(Place p) => p == null || p.Kind == PlaceKind.Not ? null : p;

        /// <summary>가까운 곳(only = 이 종류만, lost = 길에서 못 찾은 것까지). 휴게소처럼 상 · 하행 자리가 따로 있는 곳은 모든 자리까지 잼.</summary>
        internal static Place Near(Vector3 at, float reach, PlaceKind? only = null, bool lost = false)
        {
            Place best = null;
            foreach (var p in All)
            {
                if (p.Kind == PlaceKind.Not || p.Lost && !lost || only != null && p.Kind != only) continue;
                float d = SignTool.Flat(p.At, at);
                for (int i = 0; i < p.Spots; i++)
                    if (p.Spot(i, out var sp, out _)) d = Mathf.Min(d, SignTool.Flat(sp, at));
                if (d >= reach) continue;
                reach = d;
                best = p;
            }
            return best;
        }

        /// <summary>이 자리에서 가장 가까운 휴게소(들어가는 연결로에서 잼).</summary>
        internal static Place RestBy(Vector3 at, float reach)
        {
            Place best = null;
            foreach (var p in All)
            {
                if (p.Kind is not (PlaceKind.Sa or PlaceKind.Pa)) continue;
                float d = SignTool.Flat(p.At, at);
                foreach (var s in p.Sides) d = Mathf.Min(d, SignTool.Flat(s.At, at));
                if (d >= reach) continue;
                reach = d;
                best = p;
            }
            return best;
        }

        // ---------------- 훑기

        /// <summary>도로가 바뀜: 처음부터 다시 훑음.</summary>
        internal static void Again()
        {
            gores.Clear();
            rest = null;
            scan = 0;
        }

        internal static void Tick()
        {
            if (scan < 0) return;
            try
            {
                var net = Singleton<NetManager>.instance;
                var nodes = net.m_nodes.m_buffer;
                if (scan == 0)
                {
                    judge = new Judge(Bundle.Roads(), s => Route.Ways(s) != 0, Served);
                    rest = Lots.Rest();
                }
                // 프레임마다 교차로 4,000칸, 판정은 하나까지
                for (int end = Mathf.Min(nodes.Length, scan + 4000); scan < end;)
                {
                    ushort id = (ushort)scan++;
                    if ((nodes[id].m_flags & NetNode.Flags.Created) == 0 || !Forked(ref nodes[id]) || !judge.Look(id)) continue;
                    Add(id, nodes[id].m_position);
                    return;
                }
                if (scan < nodes.Length) return;
                scan = -1;
                Tolls();
                Match(Group(gores));
                gores.Clear();
                Ready = true;
                Numbers.Sync();
            }
            catch (Exception e)
            {
                scan = -1;
                gores.Clear();
                CSModernLog.Exception(e, "분기점 · 나들목 찾기 · 앞서 찾은 것을 그대로 둠");
            }
        }

        static bool Forked(ref NetNode n)
        {
            int c = 0;
            for (int k = 0; k < 8; k++)
                if (n.GetSegment(k) != 0) c++;
            return c > 2;
        }

        static void Add(ushort node, Vector3 at)
        {
            var f = judge.Found;
            if (f == Judge.Meets.None) return;
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            foreach (ushort e in judge.Ends) at += nodes[e].m_position;
            at /= judge.Ends.Count + 1;
            var ramps = new ushort[judge.Ramps.Count];
            judge.Ramps.CopyTo(ramps);
            var kind = (f & Judge.Meets.Highway) != 0 ? PlaceKind.Jct : (f & Judge.Meets.Road) != 0 ? PlaceKind.Ic : PlaceKind.Pa;
            if (kind == PlaceKind.Pa)
                foreach (ushort s in ramps)
                    if (rest.Contains(s)) kind = PlaceKind.Sa;
            var mid = Vector3.zero;
            foreach (ushort s in ramps) mid += Singleton<NetManager>.instance.m_segments.m_buffer[s].m_middlePosition / ramps.Length;
            gores.Add(new Gore { Node = node, Kind = kind, At = at, Mid = ramps.Length > 0 ? mid : at, Ramps = ramps });
        }

        /// <summary>이 연결로에 건물이나 휴게소 형식 주차장이 붙어 있음.</summary>
        static bool Served(ushort seg)
        {
            if (rest.Contains(seg)) return true;
            var mid = Singleton<NetManager>.instance.m_segments.m_buffer[seg].m_middlePosition;
            var man = Singleton<BuildingManager>.instance;
            int cx = Mathf.Clamp((int)(mid.x / 64f + 135f), 1, 268), cz = Mathf.Clamp((int)(mid.z / 64f + 135f), 1, 268);
            for (int z = cz - 1; z <= cz + 1; z++)
                for (int x = cx - 1; x <= cx + 1; x++)
                {
                    int guard = 0;
                    for (ushort id = man.m_buildingGrid[z * 270 + x]; id != 0 && guard++ < 49152; id = man.m_buildings.m_buffer[id].m_nextGridBuilding)
                        if (man.m_buildings.m_buffer[id].m_accessSegment == seg && man.m_buildings.m_buffer[id].Info?.m_buildingAI is not (null or TollBoothAI)) return true;
                }
            return false;
        }

        static void Tolls()
        {
            var man = Singleton<BuildingManager>.instance;
            var list = man.GetServiceBuildings(ItemClass.Service.Road);
            for (int i = 0; i < list.m_size; i++)
            {
                ref var b = ref man.m_buildings.m_buffer[list.m_buffer[i]];
                if (b.Info?.m_buildingAI is TollBoothAI) gores.Add(new Gore { Kind = PlaceKind.Toll, At = b.m_position, Booth = list.m_buffer[i] });
            }
        }

        // ---------------- 묶기 · 잇기(게임 밖에서도 검사)

        /// <summary>연결로를 함께 쓰는 갈림목과, 가까운 같은 종류를 한 곳으로. 섞이면 분기점 → 나들목 → 휴게소 차례로 앞세움.</summary>
        internal static List<List<Gore>> Group(List<Gore> all)
        {
            var top = new int[all.Count];
            for (int i = 0; i < top.Length; i++) top[i] = i;
            int Top(int i) => top[i] == i ? i : top[i] = Top(top[i]);
            var owner = new Dictionary<ushort, int>();
            for (int i = 0; i < top.Length; i++)
            {
                foreach (ushort s in all[i].Ramps)
                    if (owner.TryGetValue(s, out int j)) top[Top(i)] = Top(j);
                    else owner.Add(s, i);
                for (int j = 0; j < i; j++)
                    if (all[i].Kind == all[j].Kind && SignTool.Flat(all[i].At, all[j].At) < (all[i].Kind is PlaceKind.Jct or PlaceKind.Ic ? Together : Close)) top[Top(i)] = Top(j);
            }
            var by = new Dictionary<int, List<Gore>>();
            var groups = new List<List<Gore>>();
            for (int i = 0; i < top.Length; i++)
            {
                if (!by.TryGetValue(Top(i), out var g)) groups.Add(by[Top(i)] = g = new List<Gore>());
                g.Add(all[i]);
            }
            return groups;
        }

        internal static void Match(List<List<Gore>> groups)
        {
            var left = new List<Place>(All);
            var made = new List<Place>();
            of.Clear();
            booths.Clear();
            foreach (var g in groups)
            {
                var kind = PlaceKind.Toll;
                var at = Vector3.zero;
                foreach (var one in g)
                {
                    at += one.At / g.Count;
                    if (one.Kind < kind) kind = one.Kind;
                }
                Place was = null;
                float min = Same;
                foreach (var p in left)
                {
                    // 요금소는 나들목 곁에 있어 서로 섞이지 않게
                    float d = SignTool.Flat(p.At, at);
                    if (d >= min || (p.Added ? p.Kind : p.Judged) == PlaceKind.Toll != (kind == PlaceKind.Toll)) continue;
                    min = d;
                    was = p;
                }
                if (was != null) left.Remove(was);
                else was = new Place { Id = Next++, Kind = kind };
                was.Judged = kind;
                was.Lost = false;
                was.At = at;
                was.Sides = g.FindAll(o => o.Node != 0).ConvertAll(o => new Place.Side { Node = o.Node, At = o.Mid }).ToArray();
                was.Booths = g.FindAll(o => o.Booth != 0).ConvertAll(o => o.Booth).ToArray();
                if (!was.Fixed) was.Kind = kind;
                foreach (var one in g)
                    if (one.Node != 0) of[one.Node] = was.Id;
                    else if (one.Kind == PlaceKind.Toll) booths.Add(new KeyValuePair<Vector3, int>(one.At, was.Id));
                made.Add(was);
            }
            foreach (var p in left)
            {
                if (!p.Added && !p.Fixed && !p.Edited) continue;
                p.Lost = !p.Added;
                made.Add(p);
            }
            All = made.ToArray();
            // 손으로 적지 않은 이름은 구역 이름을 따라감
            foreach (var p in made)
            {
                string name = p.Edited || p.Added ? "" : Area(p);
                if (name.Length == 0 || name == p.Name) continue;
                p.Roman = Reading.Follow(p.Name, name, p.Roman, Setting.Current.Korean);
                p.Name = name;
            }
        }

        /// <summary>휴게소마다 들어가는 길이 고속도로 노선의 상행인지 하행인지(노선이 없거나 두 방향이 한 길이면 모름).</summary>
        internal static void Aim(Walk w, IEnumerable<Line> lines)
        {
            var at = new Dictionary<ushort, Place.Side>();
            foreach (var p in All)
                foreach (var s in p.Sides)
                {
                    s.Way = 0;
                    at[s.Node] = s;
                }
            foreach (var l in lines)
            {
                if (l.Kind != LineKind.Highway) continue;
                var down = new HashSet<ushort>();
                var up = new HashSet<ushort>();
                foreach (var s in l.There.Steps) down.Add(w.Head(s.Seg, s.ToEnd));
                foreach (var s in l.Back.Steps) up.Add(w.Head(s.Seg, s.ToEnd));
                foreach (var s in at.Values)
                    if (s.Way == 0 && down.Contains(s.Node) != up.Contains(s.Node)) s.Way = down.Contains(s.Node) ? Place.Down : Place.Up;
            }
        }

        /// <summary>찾은 곳의 이름: 요금소는 대중교통 모드에서 지은 이름이나 곁의 나들목, 나머지는 그 자리의 구역(나들목은 구역 밖에 있을 때가 많아 4km 안의 가장 가까운 구역까지). 없으면 빈 글.</summary>
        static string Area(Place p)
        {
            if (!Singleton<DistrictManager>.exists) return "";
            foreach (ushort b in p.Booths)
                if (Transit.Toll(b) is { Length: > 0 } own) return own;
            if (p.Kind == PlaceKind.Toll) return Near(p.At, 1500f, PlaceKind.Ic)?.Name ?? "";
            string here = District(p.At);
            for (float r = 200f; here.Length == 0 && r <= 4000f; r += 200f)
                for (int i = 0; here.Length == 0 && i < 16; i++) here = District(p.At + new Vector3(Mathf.Cos(i * Mathf.PI / 8f), 0f, Mathf.Sin(i * Mathf.PI / 8f)) * r);
            return here;
        }

        /// <summary>이 자리의 구역 이름(구역 밖이면 빈 글).</summary>
        internal static string District(Vector3 at)
        {
            var man = Singleton<DistrictManager>.instance;
            byte d = man.GetDistrict(at);
            return d == 0 ? "" : man.GetDistrictName(d) ?? "";
        }

        /// <summary>분기점 이름이 없을 때 지명을 찾을 곳.</summary>
        internal static readonly Atlas Map = new() { Area = District, Toward = Toward, Edge = Edge };

        static string Toward(Vector3 from, Vector3 to, string here, string but)
        {
            var man = Singleton<DistrictManager>.instance;
            var go = new Vector2(to.x - from.x, to.z - from.z).normalized;
            string best = "";
            float min = float.MaxValue;
            for (int i = 1; i < man.m_districts.m_size; i++)
            {
                ref var d = ref man.m_districts.m_buffer[i];
                if ((d.m_flags & global::District.Flags.Created) == 0 || d.m_nameLocation == Vector3.zero) continue;
                var v = new Vector2(d.m_nameLocation.x - from.x, d.m_nameLocation.z - from.z);
                float far = v.magnitude;
                // 앞쪽 45도 안
                if (far >= min || Vector2.Dot(v, go) < far * 0.7f) continue;
                string name = man.GetDistrictName(i) ?? "";
                if (name.Length == 0 || name == here || name == but) continue;
                min = far;
                best = name;
            }
            return best;
        }

        /// <summary>게임이 지은 외부 연결 이름은 이 도시와 상관없는 먼 도시라, 손으로 적은 것(대중교통 모드의 방위 도시까지)만.</summary>
        static string Edge(ushort node)
        {
            ref var n = ref Singleton<NetManager>.instance.m_nodes.m_buffer[node];
            if ((n.m_flags & NetNode.Flags.Outside) == 0) return "";
            var man = Singleton<BuildingManager>.instance;
            foreach (ushort id in man.GetOutsideConnections())
            {
                if (SignTool.Flat(man.m_buildings.m_buffer[id].m_position, n.m_position) >= 100f) continue;
                if (Transit.City(id, out string name, out string roman))
                {
                    Reading.Give(name, roman);
                    return name;
                }
                if ((man.m_buildings.m_buffer[id].m_flags & Building.Flags.CustomName) != 0) return man.GetBuildingName(id, InstanceID.Empty) ?? "";
            }
            return "";
        }

        // ---------------- 안내판의 번호 · 이름 칸

        /// <summary>이 종류의 번호 · 이름 · 로마자 칸(없으면 −1).</summary>
        internal static void Slots(Kind k, out int no, out int name, out int roman)
        {
            no = name = roman = -1;
            switch (k)
            {
                case Kind.KrGantry: case Kind.KrExitPole: case Kind.KrTwin: no = 5; name = 6; break;
                case Kind.KrAhead: no = 6; name = 7; break;
                case Kind.KrFork: no = 10; name = 11; break;
                case Kind.KrOut: no = 0; break;
                case Kind.JpGantry: case Kind.JpExitPole: case Kind.JpTwin: no = 12; name = 13; roman = 14; break;
                case Kind.JpAhead: name = 12; roman = 13; break;
                // 한국 요금소 예고는 규정 글이 '요금내는곳'이라 이름을 넣지 않음
                case Kind.KrRest: case Kind.JpRest: case Kind.JpToll: name = 0; roman = 1; break;
                case Kind.JpEnter: no = 3; name = 4; roman = 5; break;
                case Kind.KrExitSet: no = 0; name = 1; break;
                case Kind.JpExitSet: case Kind.JpGateSet: no = 0; name = 1; roman = 2; break;
                case Kind.KrGateSet: name = 0; roman = 1; break;
            }
        }

        static int First(int no, int name) => no >= 0 ? no : name;

        /// <summary>번호 · 이름 묶음의 첫 칸(없으면 −1).</summary>
        internal static int Key(Kind k)
        {
            Slots(k, out int no, out int name, out _);
            return First(no, name);
        }

        internal static bool Has(Kind k) => Key(k) >= 0;

        internal static bool Blank(Sign s)
        {
            Slots(s.Kind, out int no, out int name, out int roman);
            bool None(int i) => i < 0 || s.Text[i].Length == 0;
            return None(no) && None(name) && None(roman);
        }

        /// <summary>번호 · 이름 묶음이 보기 글 그대로임.</summary>
        internal static bool Plain(Sign s)
        {
            Slots(s.Kind, out int no, out int name, out int roman);
            var d = Faces.Defs(s.Kind);
            bool Same(int i) => i < 0 || s.Text[i] == d[i].Default;
            return Same(no) && Same(name) && Same(roman);
        }

        /// <summary>Numbers.Put 과 같은 규칙: 손대지 않은 칸만, force 면 손으로 적은 칸도.</summary>
        internal static bool Put(Sign s, Place p, bool draft, bool force)
        {
            Slots(s.Kind, out int no, out int name, out int roman);
            int first = First(no, name);
            if (first < 0) return false;
            bool auto = (s.Auto >> first & 1) != 0;
            if (!auto && !force) return false;
            if (p != null && p.Named)
            {
                bool other = Write(s, p) | s.Place != p.Id;
                s.Place = p.Id;
                s.Auto |= 1 << first;
                return other;
            }
            if (!auto || !draft) return false;
            bool any = s.Place != 0;
            foreach (int i in new[] { no, name, roman })
            {
                if (i < 0) continue;
                any |= s.Text[i].Length > 0;
                s.Text[i] = "";
            }
            s.Place = 0;
            return any;
        }

        /// <summary>휴게소 · 요금소 예고: 앞길 8km 안의 첫 휴게소나 요금소를 찾아 거리와 이름을 맞춤. 못 찾으면 대어 보는 판만 비움.</summary>
        internal static bool Aim(Walk w, Sign s, ushort seg, ushort node, bool draft, bool force)
        {
            var net = Singleton<NetManager>.instance;
            Place p = null;
            var at = Vector3.zero;
            float far = 0f;
            for (int i = 0; i < 96 && seg != 0 && far < 8000f; i++)
            {
                if (!Faces.Rest(s.Kind)) p = Booth(seg, i == 0 ? s : null, out at);
                else if (w.Fork(node, seg) == seg && Of(node) is { Kind: PlaceKind.Sa or PlaceKind.Pa } rest)
                {
                    p = rest;
                    at = net.m_nodes.m_buffer[node].m_position;
                }
                if (p != null) break;
                seg = w.Next(node, seg);
                if (seg == 0) break;
                node = w.Other(seg, node);
                far += w.Length(seg);
            }
            bool other = false;
            if (p != null ? !s.Goal.Set || SignTool.Flat(s.Goal.At, at) > 1f : draft && s.Goal.Set)
            {
                s.Goal = p != null ? new Dest { Set = true, At = at } : default;
                s.Distance = 0;
                other = true;
            }
            int was = s.Place;
            other |= Put(s, p, draft, force);
            if (!Faces.Rest(s.Kind) || !draft || p == null || was == s.Place) return other;
            // 고르지 않은 시설은 SA · PA 에 맞춤
            string sa = Faces.Defs(s.Kind)[2].Default, pa = Faces.Korean(s.Kind) ? "t" : "c";
            if (s.Text[2] == sa || s.Text[2] == pa) s.Text[2] = p.Kind == PlaceKind.Pa ? pa : sa;
            return true;
        }

        /// <summary>이 구간 위의 요금소(건물이나 손으로 찍은 것). from = 이 판보다 앞에 있는 것만.</summary>
        static Place Booth(ushort seg, Sign from, out Vector3 at)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            var go = from == null ? Vector3.zero : Quaternion.Euler(0f, from.Yaw, 0f) * Vector3.forward;
            bool On(Vector3 p, out Vector3 q)
            {
                q = b[seg].GetClosestPosition(p);
                return SignTool.Flat(q, p) < b[seg].Info.m_halfWidth + 8f && Mathf.Abs(q.y - p.y) < 8f && (from == null || Vector3.Dot(q - from.At, go) > 0f);
            }
            foreach (var k in booths)
                if (On(k.Key, out at) && Find(k.Value) is { Kind: PlaceKind.Toll } p) return p;
            foreach (var p in All)
                if (p.Added && p.Kind == PlaceKind.Toll && On(p.At, out at)) return p;
            at = Vector3.zero;
            return null;
        }

        static bool Write(Sign s, Place p)
        {
            Slots(s.Kind, out int no, out int name, out int roman);
            bool any = false;
            void Set(int i, string t)
            {
                if (i < 0 || s.Text[i] == t) return;
                s.Text[i] = t;
                any = true;
            }
            Set(no, p.No.Trim());
            if (s.Kind == Kind.JpToll)
            {
                Set(name, p.Gate);
                Set(roman, p.GateRoman);
                return any;
            }
            Set(name, Faces.Rest(s.Kind) ? p.Name.Trim() : p.Called(Faces.Korean(s.Kind)));
            Set(roman, p.Read(Faces.Korean(s.Kind)));
            return any;
        }

        /// <summary>손으로 고친 칸이면 끊음.</summary>
        internal static void Untie(Sign s, int field)
        {
            Slots(s.Kind, out int no, out int name, out int roman);
            if (field != no && field != name && field != roman) return;
            s.Place = 0;
            s.Auto &= ~(1 << First(no, name));
        }

        /// <summary>이름이나 종류를 고친 뒤: 이어진 판에 다시 적음.</summary>
        internal static void Refresh(Place p)
        {
            foreach (var s in SignSave.All)
            {
                if (s.Place != p.Id || !Write(s, p)) continue;
                World.Free(s);
                Editor.Relist();
            }
        }

        internal static int Count(Place p)
        {
            int n = 0;
            foreach (var s in SignSave.All)
                if (s.Place == p.Id) n++;
            return n;
        }

        /// <summary>이정표의 이 줄에 고른 곳의 번호와 이름을 넣음. 손으로 적은 줄은 둠(auto = 저절로 채우던 줄).</summary>
        internal static void Row(Sign s, int row, Place p, bool auto = false)
        {
            if (!Faces.Miles(s.Kind) || p == null || p.Name.Trim().Length == 0) return;
            bool kor = Faces.Korean(s.Kind);
            var d = Faces.Defs(s.Kind);
            int size = d.Length / s.To.Length, name = row * size + Faces.NameAt(s.Kind);
            string now = s.Text[name];
            bool ours = auto || now.Length == 0 || now == d[name].Default;
            // 이름은 그곳 것이어도 로마자나 번호를 고쳤으면 손으로 적은 줄
            foreach (var o in All) ours |= now == o.Called(kor) && s.Text[name + 1] == o.Read(kor) && (kor || s.Text[name - 3] == o.No.Trim());
            if (!ours) return;
            s.Text[name] = p.Called(kor);
            s.Text[name + 1] = p.Read(kor);
            // 지명만 비워 둔 줄에 적어 둔 노선은 둠
            if (kor || now.Length == 0 && s.Text[name - 2].Length > 0) return;
            s.Text[name - 3] = p.No.Trim();
            s.Text[name - 2] = s.Text[name - 1] = "";
        }
    }

    /// <summary>주차장 그리기 모드의 휴게소 형식 주차장. 그 모드가 없거나 모양이 다르면 빈 목록.</summary>
    static class Lots
    {
        internal static HashSet<ushort> Rest()
        {
            var on = new HashSet<ushort>();
            try
            {
                const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
                Type type = null;
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "CS-ParkingLot-Mod") type = a.GetType("ParkingLotTool.Data.Lots");
                if (type?.GetProperty("Snapshot", F)?.GetValue(null, null) is not Array lots) return on;
                foreach (object lot in lots)
                {
                    object set = lot.GetType().GetField("Settings", F)?.GetValue(lot);
                    if (set?.GetType().GetField("Rest", F)?.GetValue(set) is not true) continue;
                    if (lot.GetType().GetField("Outline", F)?.GetValue(lot) is not List<Vector2> line || line.Count == 0) continue;
                    // 주차장 둘레 80m 안의 길
                    Vector2 mid = Vector2.zero;
                    float reach = 0f;
                    foreach (var p in line) mid += p / line.Count;
                    foreach (var p in line) reach = Mathf.Max(reach, (p - mid).magnitude);
                    Around(new Vector3(mid.x, 0f, mid.y), reach + 80f, on);
                }
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "주차장 그리기의 휴게소 읽기 · 휴게소를 PA 로 둠");
            }
            return on;
        }

        static void Around(Vector3 at, float reach, HashSet<ushort> on)
        {
            var net = Singleton<NetManager>.instance;
            var b = net.m_segments.m_buffer;
            int n = Mathf.CeilToInt(reach / 64f), cx = (int)(at.x / 64f + 135f), cz = (int)(at.z / 64f + 135f);
            for (int z = Mathf.Max(0, cz - n); z <= Mathf.Min(269, cz + n); z++)
                for (int x = Mathf.Max(0, cx - n); x <= Mathf.Min(269, cx + n); x++)
                {
                    int guard = 0;
                    for (ushort id = net.m_segmentGrid[z * 270 + x]; id != 0 && guard++ < 36864; id = b[id].m_nextGridSegment)
                        if (Route.Ways(id) != 0 && SignTool.Flat(b[id].m_middlePosition, at) < reach) on.Add(id);
                }
        }
    }

    /// <summary>세이브에 분기점 · 나들목을 넣고 꺼냄(키 "RoadManager.Places"). 못 읽으면 원본을 따로 두고 덮어쓰지 않음.</summary>
    public sealed class PlaceSave : SerializableDataExtensionBase
    {
        const string Key = "RoadManager.Places";
        const uint Magic = 0x524D5031; // "RMP1"
        const int Format = 1;

        static byte[] whole;
        static bool blocked;

        public override void OnLoadData()
        {
            Places.Clear();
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
                CSModernLog.Exception(e, "분기점 저장 꺼내기 · 이번에는 덮어쓰지 않음");
                return;
            }
            if (data == null || data.Length == 0) return;
            try
            {
                Places.All = Unpack(data, out Places.Next);
            }
            catch (Exception e)
            {
                Places.Clear();
                whole = data;
                CSModernLog.Exception(e, "분기점 저장 읽기 · 원본을 통째로 둠");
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
                var all = Places.All;
                // 지운 곳의 번호가 안내판에 남아 있을 수 있어, 다 지웠어도 다음 번호는 이어 감
                if (all.Length > 0 || Places.Next > 1) serializableDataManager.SaveData(Key, Pack(all, Places.Next));
                else serializableDataManager.EraseData(Key);
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "분기점 저장 쓰기");
            }
        }

        internal static byte[] Pack(Place[] all, int next)
        {
            using var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Magic);
            w.Write(Format);
            w.Write(next);
            w.Write(all.Length);
            foreach (var p in all) p.Write(w);
            w.Flush();
            return ms.ToArray();
        }

        internal static Place[] Unpack(byte[] data, out int next)
        {
            using var ms = new MemoryStream(data);
            var r = new BinaryReader(ms);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("머리 표가 다름");
            int format = r.ReadInt32();
            if (format != Format) throw new InvalidDataException("모르는 저장 판 " + format);
            next = r.ReadInt32();
            int n = r.ReadInt32();
            if (n < 0 || n > data.Length) throw new InvalidDataException("개수가 이상함");
            var all = new Place[n];
            for (int i = 0; i < n; i++) all[i] = Place.Read(r);
            return all;
        }
    }
}
