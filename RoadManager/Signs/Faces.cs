using System;
using System.Collections.Generic;

namespace RoadManager.Signs
{
    /// <summary>안내판 종류. 세이브에 번호로 남으므로 차례를 바꾸지 않음. 짝수 = 한국(KrFork 만 예외). 거리 표지(Post)는 노선에서 만들고, 한 벌(Set)은 여러 판에 나눠 넣을 글을 받는 자리라 둘 다 저장하지 않음.</summary>
    internal enum Kind { KrGuide, JpGuide, KrGantry, JpGantry, KrAhead, JpAhead, KrMiles, JpMiles, KrPost, JpPost, KrOut, JpEnter, KrEntry, JpLedGantry, KrLedGantry, JpLedPost, KrLedPost, JpExitSet, KrExitSet, JpGateSet, KrGateSet, JpExitPole, KrExitPole, KrFork, KrTwin, JpTwin, KrRest, JpRest, KrToll, JpToll, KrNotice, JpNotice, KrStreet, JpStreet, KrRoads }

    internal enum Field { Text, Roman, Route, Number, Side, Place, Turn, Shop, Mark }

    /// <summary>판에서 켜고 끄는 것. 세이브에 비트로 남으므로 차례를 바꾸지 않음.</summary>
    [Flags]
    internal enum Piece : byte { Route = 1, Tag = 2, Far = 4, Side = 8, Roman = 16, Second = 32, Goal = 64, Fast = 128 }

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
        /// <summary>스스로 빛나는 화면(뒷면 · 받침 없이 앞면만) · 상자 깊이(m, 0 = 얇은 판).</summary>
        public bool Glow;
        public float Deep;
        /// <summary>네모가 아닌 판의 윤곽(0~1, y 는 아래가 +, 왼쪽에서 아래로 도는 차례). null = 모서리가 둥근 네모.</summary>
        public Pt[] Rim;

        public float Tall(float width) => width * H / W;
    }

    /// <summary>
    /// 표지판 앞면 도안. 수치는 시안(_design/Road-Sign/canvas/lib.pl)과 같고, 그 기준은 사용자가 준 규격표와 실물 사진.
    /// 한국 고속도로 방패는 위키미디어 커먼즈 'Korean Highway.svg'(공공저작물).
    /// </summary>
    internal static class Faces
    {
        const uint W = Painter.White, KrGreen = 0x00784B, KrBlue = 0x0A45CF, JpGreen = 0x00793F, JpMapGreen = 0x569438, JpBlue = 0x0A47A3, EtcPurple = 0x5B3672, Ink = 0x111315;

        static FieldDef T(string g, string n, string v) => new(g, n, Field.Text, v);
        static FieldDef R(string g, string v) => new(g, "로마자", Field.Roman, v);
        static FieldDef No(string g, string v) => new(g, "번호", Field.Number, v);
        /// <summary>목적지를 찍는 칸(글은 비워 둠).</summary>
        static FieldDef To(string g) => new(g, "목적지", Field.Place, "");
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
            K("나가는 쪽", "n"), No("나가는 쪽", "5"), T("나가는 쪽", "지명", "새솔"), R("나가는 쪽", "Saesol"), new("나가는 쪽", "방향", Field.Side, ""),
        };

        static readonly FieldDef[] jpGantry =
        {
            No("갈라지는 쪽", "E4"), T("갈라지는 쪽", "도로 이름", "北部道"), R("갈라지는 쪽", "HOKUBU EXP"),
            T("갈라지는 지명", "지명", "緑台"), R("갈라지는 지명", "Midoridai"), T("갈라지는 지명 둘째", "지명", "大橋"), R("갈라지는 지명 둘째", "Ohashi"),
            No("곧은 쪽", "C4"), T("곧은 쪽", "도로 이름", "環状道"), R("곧은 쪽", "KANJO EXP"), T("곧은 지명", "지명", "北港"), R("곧은 지명", "Kitako"),
            No("나들목", "70"), T("나들목", "이름", "北中央JCT."), R("나들목", "Kita-Chuo"),
        };

        static readonly FieldDef[] krAhead =
        {
            K("나가는 쪽", "n"), No("나가는 쪽", "5"), T("나가는 쪽", "지명", "새솔"), R("나가는 쪽", "Saesol"), T("나가는 쪽 둘째", "지명", ""), R("나가는 쪽 둘째", ""),
            No("나들목", "7"), T("나들목", "이름", "새솔"),
        };

        // 앞 열두 칸은 krGantry 와 같은 차례(기둥을 바꿔도 글이 남게)
        static readonly FieldDef[] krTwin =
        {
            new("곧은 쪽", "방향", Field.Side, ""), K("곧은 쪽", ""), No("곧은 쪽", ""), T("곧은 쪽", "지명", "새솔신도시"), R("곧은 쪽", "Saesol New Town"),
            No("나들목", "1"), T("나들목", "이름", "새솔분기점"),
            K("나가는 쪽", "e"), No("나가는 쪽", "60"), T("나가는 쪽", "지명", "북항"), R("나가는 쪽", "Bukhang"), new("나가는 쪽", "방향", Field.Side, ""), T("나가는 쪽", "도로 이름", ""),
            T("나가는 쪽 둘째", "지명", ""), R("나가는 쪽 둘째", ""),
        };

        static readonly FieldDef[] krFork =
        {
            new("왼쪽", "방향", Field.Side, "서W"), K("왼쪽", "e"), No("왼쪽", "60"), T("왼쪽", "지명", "강변"), R("왼쪽", "Gangbyeon"),
            new("오른쪽", "방향", Field.Side, "동E"), K("오른쪽", "e"), No("오른쪽", "15"), T("오른쪽", "지명", "북항"), R("오른쪽", "Bukhang"),
            No("분기점", "5"), T("분기점", "이름", "새솔분기점"),
        };

        static readonly FieldDef[] jpAhead =
        {
            T("곧은 쪽", "지명", "北港"), R("곧은 쪽", "Kitako"), No("곧은 도로", "E6"), T("곧은 도로", "도로 이름", "東海岸道"), R("곧은 도로", "TOKAIGAN EXP"),
            No("갈라진 도로", "E4"), T("갈라진 도로", "도로 이름", "北部道"), R("갈라진 도로", "HOKUBU EXP"), T("왼쪽", "지명", "緑台"), R("왼쪽", "Midoridai"), T("오른쪽", "지명", "大橋"), R("오른쪽", "Ohashi"),
            T("분기점", "이름", "北中央JCT."), R("분기점", "Kita-Chuo"),
        };

        static readonly FieldDef[] krMiles =
        {
            T("첫 줄", "지명", "북항"), R("첫 줄", "Bukhang"), To("첫 줄"), T("둘째 줄", "지명", "남산"), R("둘째 줄", "Namsan"), To("둘째 줄"), T("셋째 줄", "지명", "새솔"), R("셋째 줄", "Saesol"), To("셋째 줄"),
        };

        static readonly FieldDef[] jpMiles =
        {
            // 분기점 줄은 번호 · 노선 이름에 갈아탈 고속도로를 적음(기준 ref/일본-고속도로-안내-순서.png)
            No("첫 줄", "71"), T("첫 줄", "노선 이름", ""), R("첫 줄", ""), T("첫 줄", "지명", "緑台"), R("첫 줄", "Midoridai"), To("첫 줄"),
            No("둘째 줄", "72"), T("둘째 줄", "노선 이름", ""), R("둘째 줄", ""), T("둘째 줄", "지명", "川辺"), R("둘째 줄", "Kawabe"), To("둘째 줄"),
            No("셋째 줄", "E6"), T("셋째 줄", "노선 이름", "東海岸道"), R("셋째 줄", "TOKAIGAN EXP"), T("셋째 줄", "지명", "北港JCT."), R("셋째 줄", "Kitako"), To("셋째 줄"),
        };

        static readonly FieldDef[] post = { No("", "") }, krOut = { No("나들목", "7") };

        static readonly FieldDef[] jpEnter =
        {
            No("고속도로", "C4"), T("고속도로", "도로 이름", "環状道"), R("고속도로", "KANJO EXP"), No("입구", "75"), T("입구", "지명", "中央"), R("입구", "Chuo"), Arrow("l"),
        };

        static readonly FieldDef[] krEntry =
        {
            new("고속도로", "방향", Field.Side, ""), K("고속도로", "e"), No("고속도로", "60"), T("지명", "지명", "북항"), R("지명", "Bukhang"), T("지명 둘째", "지명", "강변"), R("지명 둘째", "Gangbyeon"), Arrow("r"),
        };

        // 전광판: 직접 적은 문구
        static readonly FieldDef[] krLed = { T("문구", "첫 줄", "안전거리 확보"), T("문구", "둘째 줄", "졸음운전 주의") }, jpLed = { T("문구", "첫 줄", "ゆずり合い"), T("문구", "둘째 줄", "安全運転") };

        // 시설 칸: f 식사 · g 주유 · r 정비 · s 숙박 · c 커피 · t 소풍(나무와 탁자)
        static readonly FieldDef[] krRest = { T("휴게소", "지명", "새솔"), R("휴게소", "Saesol"), new("시설", "시설", Field.Shop, "fgr") }, jpRest = { T("휴게소", "지명", "緑台"), R("휴게소", "Midoridai"), new("시설", "시설", Field.Shop, "gfr") },
            krToll = { T("요금소", "글", "요금내는곳"), R("요금소", "Tollgate") }, jpToll = { T("요금소", "글", "料金所"), R("요금소", "TOLL GATE") };

        // 주의 · 지시 표지: 도안 번호(NoticeArt)
        static readonly FieldDef[] krNotice = { new("표지", "표지", Field.Mark, "k101") }, jpNotice = { new("표지", "표지", Field.Mark, "j201-A") };

        static readonly FieldDef[] krStreet =
        {
            T("만나는 길", "도로 이름", "새솔로"), R("만나는 길", "Saesol-ro"), K("만나는 길", "e"), No("만나는 길", "60"),
            T("목적지", "왼쪽", "시청"), T("목적지", "직진", "구청"), T("목적지", "오른쪽", "새솔역"), new("양쪽 방향", "왼쪽", Field.Side, "북N"), new("양쪽 방향", "오른쪽", Field.Side, "남S"),
        };

        static readonly FieldDef[] krRoads =
        {
            T("왼쪽", "도로 이름", "강변로"), R("왼쪽", "Gangbyeon-ro"), T("왼쪽", "목적지", "강변역"),
            T("직진", "도로 이름", "새솔로"), R("직진", "Saesol-ro"), T("직진", "목적지", "시청"),
            T("오른쪽", "도로 이름", "북항대로"), R("오른쪽", "Bukhang-daero"), T("오른쪽", "목적지", "북항"),
        };

        static readonly FieldDef[] jpStreet = { T("이 길", "도로 이름", "緑台通り"), R("이 길", "Midoridai-dori Ave.") };

        static FieldDef Arrow(string v) => new("화살표", "화살표", Field.Turn, v);

        // 한 벌에 넣을 글(Bundle 이 판마다 나눠 넣음)
        static readonly FieldDef[] krExitSet =
        {
            No("이름판", "7"), T("이름판", "이름", "새솔"), T("지명", "지명", "새솔"), R("지명", "Saesol"), T("지명 둘째", "지명", ""), R("지명 둘째", ""), K("나가는 길", "n"), No("나가는 길", "5"),
        };

        static readonly FieldDef[] jpExitSet =
        {
            No("분기점", "70"), T("분기점", "이름", "北中央JCT."), R("분기점", "Kita-Chuo"),
            No("갈라지는 쪽", "E4"), T("갈라지는 쪽", "도로 이름", "北部道"), R("갈라지는 쪽", "HOKUBU EXP"), T("갈라지는 지명", "지명", "緑台"), R("갈라지는 지명", "Midoridai"), T("갈라지는 지명 둘째", "지명", "大橋"), R("갈라지는 지명 둘째", "Ohashi"),
            No("곧은 쪽", "C4"), T("곧은 쪽", "도로 이름", "環状道"), R("곧은 쪽", "KANJO EXP"), T("곧은 지명", "지명", "北港"), R("곧은 지명", "Kitako"),
        };

        static readonly FieldDef[] krGateSet =
        {
            T("입구", "이름", "새솔"), R("입구", "Saesol"), K("고속도로", "e"), No("고속도로", "60"),
            K("갈라지는 쪽", "e"), No("갈라지는 쪽", "60"), T("갈라지는 쪽", "지명", "강변"), R("갈라지는 쪽", "Gangbyeon"),
            new("곧은 쪽", "방향", Field.Side, "동E"), K("곧은 쪽", "e"), No("곧은 쪽", "60"), T("곧은 쪽", "지명", "북항"), R("곧은 쪽", "Bukhang"),
        };

        static readonly FieldDef[] jpGateSet =
        {
            No("입구", "75"), T("입구", "이름", "中央"), R("입구", "Chuo"), No("고속도로", "C4"), T("고속도로", "도로 이름", "環状道"), R("고속도로", "KANJO EXP"),
            No("갈라지는 쪽", "E6"), T("갈라지는 쪽", "도로 이름", "東海岸道"), R("갈라지는 쪽", "TOKAIGAN EXP"), T("갈라지는 지명", "지명", "北港JCT."), R("갈라지는 지명", "Kitako"),
            No("곧은 쪽", "E4"), T("곧은 쪽", "도로 이름", "北部道"), R("곧은 쪽", "HOKUBU EXP"), T("곧은 지명", "지명", "北中央JCT."), R("곧은 지명", "Kita-Chuo"),
        };

        static readonly FieldDef[][] defs = { krGuide, jpGuide, krGantry, jpGantry, krAhead, jpAhead, krMiles, jpMiles, post, post, krOut, jpEnter, krEntry, jpLed, krLed, jpLed, krLed, jpExitSet, krExitSet, jpGateSet, krGateSet, jpGantry, krGantry, krFork, krTwin, jpGantry, krRest, jpRest, krToll, jpToll, krNotice, jpNotice, krStreet, jpStreet, krRoads };
        /// <summary>마지막 종류.</summary>
        internal const Kind Last = Kind.KrRoads;

        public static FieldDef[] Defs(Kind k) => defs[(int)k];

        public static bool Korean(Kind k) => ((int)k & 1) == 0 || k == Kind.KrFork;

        public static bool Miles(Kind k) => k is Kind.KrMiles or Kind.JpMiles;

        /// <summary>세이브에 넣는 종류(놓을 수 있는 판).</summary>
        public static bool Placed(Kind k) => k <= Kind.KrLedPost && !Post(k) || k is >= Kind.JpExitPole and <= Last;

        /// <summary>주의 · 지시 표지.</summary>
        public static bool Notice(Kind k) => k is Kind.KrNotice or Kind.JpNotice;

        /// <summary>도로 이름을 적는 판.</summary>
        public static bool Street(Kind k) => k is >= Kind.KrStreet and <= Kind.KrRoads;

        /// <summary>길가의 가는 기둥에 단 작은 판.</summary>
        public static bool Small(Kind k) => Notice(k) || k == Kind.JpStreet;

        public static bool Led(Kind k) => k is >= Kind.JpLedGantry and <= Kind.KrLedPost;

        /// <summary>같은 나라의 전광판: 고속도로는 문형, 다른 길은 기둥.</summary>
        public static Kind Led(bool korean, bool fast) => fast ? korean ? Kind.KrLedGantry : Kind.JpLedGantry : korean ? Kind.KrLedPost : Kind.JpLedPost;

        public static bool Post(Kind k) => k is Kind.KrPost or Kind.JpPost;

        public static bool Rest(Kind k) => k is Kind.KrRest or Kind.JpRest;

        /// <summary>휴게소 · 요금소 예고: 그곳까지 거리를 적음.</summary>
        public static bool Stop(Kind k) => k is >= Kind.KrRest and <= Kind.JpToll;

        public static bool Exit(Kind k) => k is Kind.KrAhead or Kind.JpAhead or Kind.KrFork;

        /// <summary>출구점을 문형 대신 기둥 하나에 단 것(편지식). 글 칸은 문형과 같고 갈라지는 쪽 판만 보임.</summary>
        public static bool Pole(Kind k) => k is Kind.KrExitPole or Kind.JpExitPole;

        /// <summary>갈라지는 끝에 선 기둥 하나의 양쪽에 곧은 쪽 판과 나가는 쪽 판을 단 것.</summary>
        public static bool Twin(Kind k) => k is Kind.KrTwin or Kind.JpTwin;

        /// <summary>출구점 안내판(문형 · 기둥 하나): 나가는 곳까지 거리를 켜고 끔.</summary>
        public static bool Gore(Kind k) => k is Kind.KrGantry or Kind.JpGantry || Pole(k);

        /// <summary>같은 나라의 출구점 안내판. stand = 문형(0) · 기둥 한쪽(1) · 기둥 양쪽(2).</summary>
        public static Kind Gore(bool korean, int stand) => stand == 2 ? korean ? Kind.KrTwin : Kind.JpTwin : stand == 1 ? korean ? Kind.KrExitPole : Kind.JpExitPole : korean ? Kind.KrGantry : Kind.JpGantry;

        public static int Stand(Kind k) => Twin(k) ? 2 : Pole(k) ? 1 : 0;

        /// <summary>목적지까지 거리를 적는 줄 수.</summary>
        public static int Rows(Kind k) => Miles(k) ? 3 : 0;

        /// <summary>이정표 한 줄에서 지명 칸의 자리(일본은 번호 · 노선 이름 · 로마자 다음).</summary>
        public static int NameAt(Kind k) => k == Kind.JpMiles ? 3 : 0;

        /// <summary>나가는 쪽이 왼쪽인지에 따라 모양이 달라지는 판.</summary>
        public static bool Sided(Kind k) => Gore(k) || k is Kind.KrAhead or Kind.KrFork or Kind.KrRest or Kind.KrOut;

        /// <summary>ETC 전용 판을 덧달 수 있는 일본 안내판(기둥 하나).</summary>
        public static bool Etc(Kind k) => k is Kind.JpToll or Kind.JpExitPole or Kind.JpEnter;

        public static bool Gantry(Kind k) => k is Kind.KrGantry or Kind.JpGantry or Kind.KrLedGantry or Kind.JpLedGantry;

        // ---------------- 켜고 끄기

        static readonly Piece[][] owns = new Piece[defs.Length][];

        /// <summary>칸마다 딸린 것들(하나라도 끄면 그 칸을 안 그림).</summary>
        public static Piece[] Owns(Kind k)
        {
            if (owns[(int)k] != null) return owns[(int)k];
            var d = Defs(k);
            var all = new Piece[d.Length];
            for (int i = 0; i < d.Length; i++)
            {
                string g = d[i].Group;
                if (d[i].Type == Field.Roman) all[i] |= Piece.Roman;
                if (g.EndsWith("둘째")) all[i] |= Piece.Second;
                if (g is "나들목" or "분기점" or "이름판" || g == "입구" && d[i].Type == Field.Number) all[i] |= Piece.Tag;
                if (k == Kind.JpGuide && g == "고속도로") all[i] |= Piece.Fast;
                if (Street(k) && (g == "목적지" || d[i].Name == "목적지")) all[i] |= Piece.Goal;
                // 방위는 노선 표시 위에 얹힘(만나는 길의 양쪽 방향은 따로)
                if (d[i].Type == Field.Side) all[i] |= Street(k) ? Piece.Side : Piece.Side | Piece.Route;
                if (k == Kind.JpMiles && i % 6 < 3) all[i] |= Piece.Route;
                int size = Roads.Links.Slot(d, i);
                for (int n = 0; n < size; n++) all[i + n] |= Piece.Route;
            }
            return owns[(int)k] = all;
        }

        /// <summary>이 종류에서 켜고 끌 수 있는 것.</summary>
        public static Piece Parts(Kind k)
        {
            Piece all = k == Kind.KrGuide || Exit(k) || Gore(k) || Stop(k) || k is Kind.JpExitSet or Kind.KrExitSet or Kind.KrGateSet ? Piece.Far : 0;
            foreach (var o in Owns(k)) all |= o;
            return all;
        }

        /// <summary>창에 보일 이름.</summary>
        public static string Called(Kind k, Piece p) => p switch
        {
            Piece.Route => k == Kind.JpMiles ? "번호" : "노선 표시",
            Piece.Tag => k is Kind.JpEnter or Kind.JpGateSet ? "입구 번호" : k == Kind.KrOut ? "나들목 번호" : k == Kind.JpAhead ? "분기점 이름" : "이름판",
            Piece.Far => "거리",
            Piece.Side => "방위",
            Piece.Roman => "로마자",
            Piece.Second => "둘째 지명",
            Piece.Goal => "목적지",
            _ => "고속도로 이름",
        };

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

        /// <summary>이름과 그 아래(gap) 로마자. 로마자가 없으면 이름을 가운데로 내림. most = 로마자의 폭 상한(0 = max).</summary>
        static void Pair(Painter p, string[] f, int i, float x, float y, float size, float gap, float small, int align, float max, bool thin = true, uint color = W, float most = 0f)
        {
            Txt(p, f, i, x, f[i + 1].Length > 0 ? y : y + gap * 0.5f, size, align, max, false, color);
            Txt(p, f, i + 1, x, y + gap, small, align, most > 0f ? most : max, thin, color);
        }

        static bool Marked(string[] f, int type) => f[type].Length > 0 && f[type + 1].Length > 0;

        /// <summary>노선 표시 자리에 그릴 것이 있음(번호 없이 방위만 고른 것도).</summary>
        static bool Marked(string[] f, int type, int side) => Marked(f, type) || side >= 0 && f[side].Length > 0;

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

        /// <summary>경로에 넣을 수(소수점이 쉼표인 윈도우에서도 점으로).</summary>
        static string F(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>갈림길 화살촉: 끝점 · 방향 · 길 굵기. blunt = 굵은 길(422 Y형)의 뭉툭한 촉.</summary>
        static void Head(Painter p, float x, float y, float deg, float w, bool blunt = false)
        {
            float h = w * (blunt ? 1.1f : 1.22f), b = w * (blunt ? 1.5f : 1.95f), n = w * (blunt ? 1.2f : 1.5f);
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
            if (up || l || r) p.Way($"M{c} {(dist.Length > 0 ? 172f : 184f)}V{(up ? t + 14f : 142f)}", 10f, W);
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
                Pair(p, f, 0, 62f, 136f, 28f, 24f, 20f, 0, 104f);
            }
            if (r)
            {
                KrRoute(p, f, 12, 13, c + 40f, 142f, f[12] == "e" ? 30f : 23f);
                float x = l ? 338f : 212f, m = l ? 104f : 174f;
                int al = l ? 0 : -1;
                Pair(p, f, 10, x, 136f, 28f, 24f, 20f, al, m);
            }
            p.Text(c, 192f, 20f, dist, W, 0, 90f, true);
        });

        // ---------------- 도로명

        /// <summary>목적지 상자: 녹색 바탕에 흰 테두리.</summary>
        static void Goal(Painter p, string[] f, int i, float x, float y, float max)
        {
            if (f[i].Length == 0) return;
            float w = Math.Min(max, p.Width(f[i], 21f) + 12f);
            p.Rect(x - w * 0.5f, y - 14f, w, 28f, W, 3f);
            p.Rect(x - w * 0.5f + 1.5f, y - 12.5f, w - 3f, 25f, KrGreen, 2f);
            Txt(p, f, i, x, y + 7.5f, 21f, 0, w - 10f);
        }

        /// <summary>도로명형 방향 안내판(기준 ref/한국-한길체-도로명.png 위 그림): 방향마다 녹색 상자에 목적지, 그 아래 도로 이름. 폭은 410 과 같게 어림.</summary>
        public static Plate KrRoads(string[] f) => Board(400f, 200f, KrBlue, 3.9f, 8f, p =>
        {
            bool l = f[0].Length + f[2].Length > 0, u = f[3].Length + f[5].Length > 0, r = f[6].Length + f[8].Length > 0;
            // 왼쪽 길이 없으면 왼쪽으로 당기고 오른쪽 글에 자리를 더 줌
            float c = l ? 200f : 130f;
            if (u || l || r) p.Way($"M{c} 190V{(u ? 104f : 156f)}", 11f, W);
            if (u) Head(p, c, 90f, 0f, 11f);
            if (l) { p.Way("M200 156H140", 11f, W); Head(p, 124f, 156f, -90f, 11f); }
            if (r) { p.Way($"M{c} 156H{c + 60f}", 11f, W); Head(p, c + 76f, 156f, 90f, 11f); }
            void Name(int i, float x, float y, float max)
            {
                // 목적지나 로마자가 없으면 남은 것을 가운데로
                if (f[i + 2].Length == 0) y -= 16f;
                else if (f[i + 1].Length == 0) y += 8f;
                Goal(p, f, i + 2, x, y, max);
                Txt(p, f, i, x, y + 39f + (f[i + 2].Length + f[i + 1].Length == 0 ? 8f : 0f), 25f, 0, max);
                Txt(p, f, i + 1, x, y + 56f, 15f, 0, max, true);
            }
            Name(3, c, 24f, 190f);
            Name(0, 62f, 112f, 108f);
            Name(6, l ? 338f : 303f, 112f, l ? 108f : 174f);
        });

        /// <summary>만나는 길의 이름을 미리 알리는 판(같은 자료의 아래 그림): 위에 방향마다 목적지, 아래에 도로 이름과 양쪽이 가는 방위. 폭은 어림.</summary>
        public static Plate KrStreet(string[] f)
        {
            bool goals = f[4].Length + f[5].Length + f[6].Length > 0;
            float top = goals ? 36f : 0f, h = top + 70f;
            return new Plate
            {
                W = 344f, H = h, Ground = goals ? KrGreen : KrBlue, Meters = 3.9f,
                Draw = p =>
                {
                    if (goals)
                    {
                        p.Rect(0f, top, 344f, h - top, KrBlue);
                        p.Rect(0f, top - 2f, 344f, 2f, W);
                        foreach (float x in new[] { 114f, 229f }) p.Rect(x, 0f, 2f, top, W);
                        if (f[4].Length > 0)
                        {
                            Head(p, 9f, 17.5f, -90f, 4.5f);
                            p.Way("M12 17.5H24", 4.5f, W);
                            Txt(p, f, 4, 29f, 26f, 23f, -1, 81f);
                        }
                        if (f[5].Length > 0)
                        {
                            float w = Math.Min(86f, p.Width(f[5], 23f)), x = 172f - w * 0.5f - 11f;
                            Head(p, x, 9f, 0f, 4.5f);
                            p.Way($"M{F(x)} 12V26", 4.5f, W);
                            Txt(p, f, 5, 172f + 11f, 26f, 23f, 0, 86f);
                        }
                        if (f[6].Length > 0)
                        {
                            Head(p, 335f, 17.5f, 90f, 4.5f);
                            p.Way("M332 17.5H320", 4.5f, W);
                            Txt(p, f, 6, 315f, 26f, 23f, 1, 81f);
                        }
                    }
                    float c = top + 35f;
                    KrRoute(p, f, 2, 3, 26f, c, f[2] == "e" ? 36f : 26f);
                    void Way(int i, float x, float d)
                    {
                        if (f[i].Length == 0) return;
                        p.Key = i;
                        p.Way($"M{F(x + d * 13f)} {F(c - 17f)}L{F(x)} {F(c)}L{F(x + d * 13f)} {F(c + 17f)}", 6f, W);
                        p.Text(x + d * 23f, c + 7f, 20f, f[i].Substring(f[i].Length - 1), W, 0, 0f, true);
                        p.Key = -1;
                    }
                    // 노선 표시나 방위가 없으면 그 자리까지 이름에 내줌
                    bool mark = Marked(f, 2), l = f[7].Length > 0, r = f[8].Length > 0;
                    float from = mark ? 55f : 20f;
                    Way(7, from, 1f);
                    Way(8, 318f, -1f);
                    bool whole = mark && l && r;
                    float a = whole ? 91f : l ? from + 36f : mark ? 52f : 14f, b = whole ? 281f : r ? 282f : 330f;
                    Pair(p, f, 0, (a + b) * 0.5f, c + 3f, 31f, 22f, 20f, 0, b - a);
                },
            };
        }

        /// <summary>일본 道路の通称名(119-B, 국토교통성 일람표): 양 끝이 뾰족한 파란 테에 흰 바탕. 폭은 어림.</summary>
        public static Plate JpStreet(string[] f) => new()
        {
            W = 292f, H = 88f, Ground = JpBlue, Meters = 1.2f,
            Rim = new Pt[] { new(0f, 0.5f), new(0.075f, 1f), new(0.925f, 1f), new(1f, 0.5f), new(0.925f, 0f), new(0.075f, 0f) },
            Draw = p =>
            {
                p.Way("M4.5 44L24 4H268L287.5 44L268 84H24Z", 2f, W);
                p.Path("M40 9H252L263 44L252 79H40L29 44Z", W);
                Pair(p, f, 0, 146f, 48f, 38f, 23f, 23f, 0, 210f, true, JpBlue);
            },
        };

        // ---------------- 주의 · 지시 표지

        public static Plate Notice(string code)
        {
            var m = NoticeArt.Find(code);
            return new Plate { W = 100f, H = 100f * m.Tall, Ground = m.Edge, Meters = m.Meters, Rim = m.Rim, Draw = p => NoticeArt.Draw(p, m) };
        }

        /// <summary>보조판의 글(한국 별표 6의 401 · 402, 일본 거리 · 구역 501).</summary>
        internal static string SubText(bool korean, bool zone, string far) => korean ? zone ? "여기부터 " + far : far + " 앞부터" : (zone ? "ここから" : "この先") + far;

        /// <summary>
        /// 거리 · 구간 보조판. 한국은 60 × 20cm(글자 8cm, 모서리 2cm), 일본 도안은 위키미디어의 501(퍼블릭 도메인).
        /// shortcut: 일본 판의 폭 60cm 는 어림, 실제 치수를 구하면 맞출 것.
        /// </summary>
        public static Plate Sub(bool korean, bool zone, string far)
        {
            string t = SubText(korean, zone, far);
            return korean
                ? new Plate
                {
                    W = 600f, H = 200f, Ground = W, Meters = 0.6f, Rim = Rounded(600f, 200f, 20f),
                    Draw = p =>
                    {
                        p.Frame(12f, 12f, 576f, 176f, 5f, Ink, 12f);
                        p.Text(300f, 132f, 88f, t, Ink, 0, 480f, true);
                    },
                }
                : new Plate
                {
                    W = 1800f, H = 300f, Ground = W, Meters = 0.6f, Rim = Rounded(1800f, 300f, 50f),
                    Draw = p =>
                    {
                        p.Frame(7f, 7f, 1786f, 286f, 14f, Ink, 50f);
                        p.Text(900f, 222f, 205f, t, Ink, 0, 1420f);
                    },
                };
        }

        /// <summary>창에 보일 보조판(모서리 밖은 비침).</summary>
        public static Plate SubIcon(bool korean, bool zone, string far)
        {
            var face = Sub(korean, zone, far);
            var b = new Plate { W = face.W, H = face.H };
            b.Draw = p =>
            {
                p.Rect(0f, 0f, b.W, b.H, face.Ground);
                face.Draw(p);
                p.Cut(face.Rim, b.W, b.H, b.Ground);
            };
            return b;
        }

        /// <summary>모서리가 둥근 네모의 윤곽(Plate.Rim).</summary>
        static Pt[] Rounded(float w, float h, float r)
        {
            var all = new Pt[16];
            for (int i = 0; i < all.Length; i++)
            {
                int q = i / 4;
                double a = Math.PI * (1.0 + q * 0.5 + i % 4 / 6.0);
                all[i] = new Pt(((q is 0 or 3 ? r : w - r) + r * (float)Math.Cos(a)) / w, 1f - ((q < 2 ? r : h - r) + r * (float)Math.Sin(a)) / h);
            }
            return all;
        }

        /// <summary>목록에 보일 그림(바탕은 비침).</summary>
        public static Plate Icon(Mark m)
        {
            var b = new Plate { W = 100f, H = 100f * m.Tall };
            b.Draw = p =>
            {
                NoticeArt.Draw(p, m);
                p.Cut(m.Rim, b.W, b.H, b.Ground);
            };
            return b;
        }

        // ---------------- 노선

        /// <summary>
        /// 거리 표지: 한국 = 녹색 바탕에 흰 글자(도로표지규칙), 일본 = 흰 바탕(JAF Mate 의 キロポスト 설명).
        /// shortcut: 글자 크기 · 판 크기와 일본 글자 색은 어림, 실물 규격이나 사진을 구하면 맞출 것.
        /// </summary>
        public static Plate Post(string km, bool korean) => new()
        {
            W = 60f, H = 74f, Ground = korean ? KrGreen : W, Meters = 0.6f,
            Draw = p =>
            {
                uint ink = korean ? W : Ink;
                p.Frame(2.5f, 2.5f, 55f, 69f, 1.5f, ink, 4f);
                p.Text(30f, 43f, 34f, km, ink, 0, 48f);
                p.Text(30f, 63f, 16f, "km", ink, 0, 48f, true);
            },
        };

        /// <summary>네 모서리를 c 만큼 45도 모따기한 사각형 경로.</summary>
        static string Chamfer(float x, float y, float w, float h, float c)
        {
            string s(float v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return $"M{s(x + c)} {s(y)}H{s(x + w - c)}L{s(x + w)} {s(y + c)}V{s(y + h - c)}L{s(x + w - c)} {s(y + h)}H{s(x + c)}L{s(x)} {s(y + h - c)}V{s(y + c)}Z";
        }

        /// <summary>지도 · 목록 · 미리보기에 보일 노선 표시(바탕은 비침). 작게 보이므로 이름 없이 번호만. 번호가 없거나 도안이 없는 것(한국 지방도)은 null.</summary>
        public static Plate Badge(Roads.Line l)
        {
            string no = l.No.Trim();
            if (no.Length == 0 || !l.Japan && l.Kind == Roads.LineKind.Local) return null;
            string key = l.Kind == Roads.LineKind.Highway ? "e" : l.Kind == Roads.LineKind.National ? "n" : "p";
            if (l.Japan && key == "e")
            {
                float w = no.Length <= 2 ? 52f : no.Length == 3 ? 60f : 68f, h = 52f;
                return new Plate
                {
                    W = w, H = h,
                    Draw = p =>
                    {
                        // 바깥 녹색 외곽선 → 굵은 흰 테두리 → 안쪽 녹색 면 → 정중앙 흰 굵은 번호
                        p.Path(Chamfer(0f, 0f, w, h, 8f), JpMapGreen);
                        p.Path(Chamfer(2.5f, 2.5f, w - 5f, h - 5f, 6.5f), W);
                        p.Path(Chamfer(7.5f, 7.5f, w - 15f, h - 15f, 4f), JpMapGreen);
                        p.Text(w * 0.5f, 36.5f, 28f, no, W, 0, w - 19f);
                    },
                };
            }
            return new Plate
            {
                W = 64f, H = l.Japan ? 50f : key == "e" ? 64f : 43f,
                Draw = p =>
                {
                    var f = new[] { key, l.No };
                    if (l.Japan) JpRoute(p, f, 0, 1, 32f, 25f, true);
                    else KrRoute(p, f, 0, 1, 32f, key == "e" ? 32f : 21.5f, key == "e" ? 62f : 42f);
                },
            };
        }

        // ---------------- 일본 국도 방향 안내판

        /// <summary>big = 지도 마크: 작게 보이므로 번호를 판의 것보다 크게.</summary>
        static void JpRoute(Painter p, string[] f, int type, int no, float x, float y, bool big = false)
        {
            if (f[type].Length == 0 || f[no].Length == 0) return;
            p.Key = no;
            p.Push(x, y);
            string path = f[type] == "n" ? "M-19 -18Q0 -23 19 -18Q29 -14 25 -4Q17 11 7 20Q0 25 -7 20Q-17 11 -25 -4Q-29 -14 -19 -18Z" : "M-13 -23H13L25 0L13 23H-13L-25 0Z";
            p.Path(path, JpBlue);
            p.Way(path, 3f, W);
            if (f[type] == "n") p.Text(0f, big ? 5f : 4f, big ? 26f : 18f, f[no], W, 0, 34f);
            else p.Text(0f, big ? 9.5f : 8f, big ? 26f : 22f, f[no], W, 0, big ? 38f : 36f);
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
                Pair(p, f, i, x, y - 6f, 29f, 22f, 18f, 0, 150f);
                return;
            }
            Pair(p, f, i, x, y, 35f, 23f, 21f, 0, 176f);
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
                        Pair(p, f, 4, 343f, 49f, 35f, 26f, 22f, 0, 170f);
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

        /// <summary>노선 표시 위의 방위(동E).</summary>
        static void KrSide(Painter p, string[] f, int i, float x, float y, float big)
        {
            if (f[i].Length == 0) return;
            p.Key = i;
            p.Text(x - 7f, y - big * 0.6f, big * 0.34f, f[i].Substring(0, 1));
            p.Text(x + big * 0.24f, y - big * 0.6f, big * 0.27f, f[i].Substring(1), W, 0, 0f, true);
            p.Key = -1;
        }

        /// <summary>423-5 나가는 곳(갈라지는 끝에 낮게 섬). left = 왼쪽으로 나감(화살표와 번호의 자리를 바꿈).</summary>
        public static Plate KrOut(string[] f, bool left) => Board(300f, 120f, KrGreen, 2.4f, 8f, p =>
        {
            bool no = f[0].Length > 0;
            // 번호가 없으면 글과 화살표를 가운데로
            float move = no ? 0f : left ? 36f : -36f, x = (left ? 66f : 92f) + move;
            if (no) p.Rect(left ? 221f : 9f, 9f, 70f, 102f, Ink);
            Txt(p, f, 0, left ? 256f : 44f, 76f, 46f, 0, 58f, true);
            p.Text(x, 52f, 36f, "나가는 곳", W, -1, 146f);
            p.Text(x, 98f, 36f, "Exit", W, -1, 0f, true);
            Arrow(p, ExitArrow, (left ? 44f : 256f) + move, 96f, 42f, left ? -45f : 45f);
        });

        /// <summary>425-4 진입부: 지명 하나나 둘, 아래에 들어가는 쪽 화살표.</summary>
        public static Plate KrEntry(string[] f) => Board(248f, 208f, KrGreen, 3f, 8f, p =>
        {
            KrRoute(p, f, 1, 2, 54f, 92f, KrMark(f, 1, 60f));
            KrSide(p, f, 0, 54f, 92f, 60f);
            bool l = f[7] == "l", two = f[3].Length > 0 && f[5].Length > 0, mark = Marked(f, 1, 0) || l && two; // 왼쪽 화살표 위로는 한 줄만
            float x = mark ? 100f : 22f, max = 230f - x;
            float y = two ? 46f : 80f;
            for (int i = 3; i <= 5; i += 2)
            {
                if (f[i].Length == 0) continue;
                Pair(p, f, i, x, y, 36f, 32f, 28f, -1, max, most: !l && y > 100f ? 166f - x : max); // 오른쪽 화살표 앞에서 멈춤
                y += 78f;
            }
            Arrow(p, ExitArrow, l ? 64f : 184f, 186f, 62f, l ? -45f : 45f);
        });

        /// <summary>425 차로 지정: 차로 수만큼 아래 화살표.</summary>
        public static Plate KrLane(string[] f, int lanes)
        {
            float w = lanes == 1 ? 250f : lanes == 2 ? 360f : lanes * 200f;
            return Board(w, 204f, KrGreen, 99f, 8f, p =>
            {
                float x = w * 0.5f, big = lanes < 3 ? 66f : 72f, mx = f[3].Length + f[4].Length == 0 ? x : x - (lanes < 3 ? 44f : 96f), my = lanes < 3 ? 82f : 86f, h = KrMark(f, 1, big);
                KrRoute(p, f, 1, 2, mx, my, h);
                KrSide(p, f, 0, mx, my, big);
                bool mark = Marked(f, 1, 0);
                if (lanes < 3)
                {
                    if (mark) Pair(p, f, 3, x, 78f, 44f, 42f, 34f, -1, 112f);
                    else Pair(p, f, 3, x, 72f, 44f, 42f, 34f, 0, w - 36f);
                }
                else
                {
                    float t = Math.Min(p.Width(f[3], 48f), w * 0.5f - 10f);
                    // 노선 표시나 로마자가 없으면 남은 글을 가운데로(노선 표시가 있으면 그것까지 셈해 조금만)
                    float roman = f[4].Length > 0 ? Math.Min(p.Width(f[4], 34.5f, true), w * 0.5f + 20f - t) + 8f : 0f, at = mark ? x - 46f : x - (t + roman) * 0.5f;
                    Txt(p, f, 3, at, 100f, 48f, -1, w * 0.5f - 10f);
                    Txt(p, f, 4, at + 8f + t, 100f, 34.5f, -1, w * 0.5f + 20f - t, true);
                }
                for (int i = 0; i < lanes; i++) Arrow(p, LaneArrow, w * (0.5f + (i - (lanes - 1) * 0.5f) / (lanes * 0.96f)), 140f, 46f, 180f);
            });
        }

        /// <summary>422 출구점 · 출구 예고(dist 가 있으면). at = 노선 종류 칸 번호, side = 방향 칸(분기점 422-5B, 없으면 -1), two = 둘째 지명 칸이 있음(적으면 판이 넓어짐), left = 왼쪽으로 나감(화살표가 왼쪽, 글이 오른쪽).</summary>
        public static Plate KrExit(string[] f, int at, bool two, string dist, bool left, int side = -1)
        {
            two = two && f[at + 4].Length > 0;
            float w = two ? 410f : 300f;
            return Board(w, 186f, KrGreen, two ? 6.3f : 4.6f, 8f, p =>
            {
                float y = side >= 0 && f[side].Length > 0 ? 104f : 96f;
                p.Push(left ? two ? 100f : 74f : 0f, 0f);
                KrRoute(p, f, at, at + 1, 56f, y, KrMark(f, at, 66f));
                if (side >= 0) KrSide(p, f, side, 56f, y, 66f);
                // 노선 표시가 없으면 그 자리부터 글
                bool mark = Marked(f, at, side);
                if (two)
                {
                    float x = mark ? 100f : 24f;
                    KrLine(p, f, at + 2, x, 82f, 44f, 296f - x);
                    KrLine(p, f, at + 4, x, 140f, 44f, 296f - x);
                }
                else
                {
                    float x = mark ? 102f : 24f;
                    Pair(p, f, at + 2, x, 88f, 46f, 46f, 36f, -1, 210f - x, most: 214f - x);
                }
                p.Pop();
                float turn = left ? -45f : 45f;
                if (dist.Length == 0) { Arrow(p, ExitArrow, left ? 66f : w - 66f, 112f, 66f, turn); return; }
                Arrow(p, ExitArrow, left ? 62f : w - 62f, 92f, 62f, turn);
                p.Text(left ? 20f : w - 20f, 164f, 28f, dist, W, left ? -1 : 1, 84f, true);
            });
        }

        /// <summary>양쪽 판의 곧은 쪽: 왼쪽에 위로 가는 화살표, 노선을 적으면 지명 위에. 치수는 사용자가 준 실물 사진에서 잼.</summary>
        public static Plate KrAlong(string[] f) => Board(300f, 260f, KrGreen, 3.7f, 8f, p =>
        {
            p.Path("M35 216V80H21L46 42L71 80H57V216Z", W);
            bool mark = f[1].Length > 0 && f[2].Length > 0;
            float y = mark ? 172f : 132f;
            if (mark) KrRoute(p, f, 1, 2, 184f, 92f, KrMark(f, 1, 70f));
            if (mark) KrSide(p, f, 0, 184f, 92f, 70f);
            Pair(p, f, 3, 184f, y, 44f, 44f, 34f, 0, 200f);
        });

        /// <summary>양쪽 판의 나가는 쪽: 위에 파란 도로 이름, 지명 하나나 둘, 옆에 노선과 화살표(right = 오른쪽으로 나감).</summary>
        public static Plate KrOff(string[] f, bool right) => Board(300f, 260f, KrGreen, 3.7f, 8f, p =>
        {
            bool name = f[12].Length > 0, two = f[9].Length > 0 && f[13].Length > 0;
            float tx = right ? 22f : 278f, rx = right ? 248f : 52f, top = name ? 0f : -24f;
            int align = right ? -1 : 1;
            if (name)
            {
                p.Rect(12f, 14f, 276f, 48f, W);
                p.Rect(14f, 16f, 272f, 44f, 0x2B3FA8);
                Txt(p, f, 12, 150f, 50f, 34f, 0, 258f);
            }
            KrRoute(p, f, 7, 8, rx, 132f + top, KrMark(f, 7, 72f));
            if (f[7].Length > 0 && f[8].Length > 0) KrSide(p, f, 11, rx, 132f + top, 72f);
            float y = two ? 112f + top : 146f + top;
            for (int i = 9; i <= 13; i += 4)
            {
                if (f[i].Length == 0) continue;
                // 노선 표시가 없는 첫 줄은 끝까지 씀
                Pair(p, f, i, tx, y, 42f, 34f, 30f, align, Marked(f, 7) || y > 150f ? 176f : 256f, most: 176f);
                y += 88f;
            }
            Arrow(p, ExitArrow, right ? 226f : 74f, 230f, 62f, right ? 45f : -45f);
        });

        /// <summary>422-1C · 2C 직결 분기점 예고: 두 갈래로 갈라지는 길과 양쪽 노선 · 지명, 아래에 거리.</summary>
        public static Plate KrFork(string[] f, string dist) => Board(400f, 220f, KrGreen, 6.1f, 8f, p =>
        {
            p.Push(0f, dist.Length > 0 ? 0f : 10f);
            for (int i = 0; i <= 5; i += 5)
            {
                float x = i == 0 ? 66f : 334f;
                KrRoute(p, f, i + 1, i + 2, x, 82f, KrMark(f, i + 1, 64f));
                KrSide(p, f, i, x, 82f, 64f);
                Pair(p, f, i + 3, x, Marked(f, i + 1, i) ? 150f : 120f, 38f, 36f, 30f, 0, 108f, most: 104f);
            }
            p.Way("M200 173C199 139 186 124 144 82L138 76", 18f, W);
            p.Way("M200 173C201 139 214 124 256 82L262 76", 18f, W);
            Head(p, 124f, 62f, -45f, 18f, true);
            Head(p, 276f, 62f, 45f, 18f, true);
            p.Pop();
            p.Text(200f, 206f, 27f, dist, W, 0, 90f, true);
        });

        /// <summary>한 줄에 지명과 로마자.</summary>
        static void KrLine(Painter p, string[] f, int i, float x, float y, float size, float max)
        {
            float most = f[i + 1].Length > 0 ? max * 0.56f : max, w = Math.Min(p.Width(f[i], size), most);
            Txt(p, f, i, x, y, size, -1, most);
            Txt(p, f, i + 1, x + w + 8f, y, size * 0.72f, -1, max - w - 8f, true);
        }

        /// <summary>421 이정표: 지명을 적은 줄만큼.</summary>
        public static Plate KrMiles(string[] f, Dest[] to)
        {
            int n = 0;
            for (int i = 0; i < to.Length; i++) if (f[i * 3].Length > 0) n++;
            return Board(420f, 20f + 62f * Math.Max(1, n), KrGreen, 5f, 8f, p =>
            {
                float y = 54f;
                for (int i = 0; i < to.Length; i++)
                {
                    if (f[i * 3].Length == 0) continue;
                    KrLine(p, f, i * 3, 20f, y, 44f, 250f);
                    p.Text(400f, y, 40f, Sign.Far(to[i].Distance), W, 1, 124f, true);
                    y += 62f;
                }
            });
        }

        /// <summary>출구 판 위에 얹는 나들목 이름판.</summary>
        public static Plate KrTag(string[] f, int at)
        {
            // 나들목에는 갈림길 그림, 분기점에는 없음(규격표 423)
            bool ramp = !f[at + 1].EndsWith("분기점");
            float bw = f[at].Length > 2 ? 66f : f[at].Length > 1 ? 58f : 48f, x = f[at].Length > 0 ? 11f + bw : 8f, tw = 0f;
            foreach (char ch in f[at + 1]) tw += ch > 0x2E80 ? 29.5f : 20f;
            tw = Math.Min(170f, tw);
            float w = x + tw + (ramp ? 80f : 24f);
            return Board(w, 64f, KrGreen, w / 300f * 4.6f, 8f, p =>
            {
                if (f[at].Length > 0)
                {
                    p.Rect(8f, 8f, bw, 48f, Ink);
                    Txt(p, f, at, 8f + bw * 0.5f, 45f, 36f, 0, bw - 10f, true);
                }
                Txt(p, f, at + 1, x + 10f, 43f, 32f, -1, tw);
                if (!ramp) return;
                p.Push(w - 62f, 0f);
                p.Path("M0 50L7 14H17L15 50Z", W);
                p.Path("M22 50L20 14H30L32 28L38 22L34 16L51 13L49 30L44 27L34 38L37 50Z", W);
                p.Pop();
            });
        }

        // ---------------- 휴게소 · 요금소
        // 한국: 도로표지규칙 별표 428-1 · 2(소풍), 428-3 · 6(종합), 433-1 · 2(매표소). 일본: 표식 일람 116の2-A, 115(실물 크기는 어림)

        /// <summary>시설 그림 하나(높이 120, 가운데 x). ground = 뚫린 곳에 칠할 바탕.</summary>
        static void Shop(Painter p, char what, float x, float y, float k, uint ground, bool kor)
        {
            float w = what switch { 'f' => 64f, 'g' => 76f, 'r' => kor ? 96f : 44f, 's' => 80f, _ => 88f };
            p.Push(x - w * k * 0.5f, y, k);
            switch (what)
            {
                case 'f':
                    p.Path("M2 0V34C2 46 7 50 11 53L8 120H24L21 53C25 50 30 46 30 34V0H24V30H19V0H13V30H8V0Z", W);
                    if (kor)
                    {
                        p.Ellipse(49f, 24f, 15f, 24f, W);
                        p.Path("M45 40L42 120H57L53 40Z", W);
                    }
                    else p.Path("M43 0C56 6 62 26 60 62L56 66V120H43Z", W);
                    break;
                case 'g':
                    p.Rect(22f, 0f, 54f, 120f, W, 3f);
                    p.Rect(29f, 11f, 40f, 12f, ground);
                    p.Rect(29f, 29f, 40f, 12f, ground);
                    p.Way("M24 14L10 22L4 100C4 113 15 113 15 100L20 46", 5f, W);
                    break;
                case 'r' when kor:
                    p.Ellipse(16f, 18f, 16f, 17f, W);
                    p.Ellipse(80f, 18f, 16f, 17f, W);
                    p.Rect(16f, 11f, 64f, 14f, W);
                    p.Path("M-3 4L15 12V24L-3 32Z", ground);
                    p.Path("M99 4L81 12V24L99 32Z", ground);
                    p.Path("M18 80L27 52C28 49 30 48 33 48H63C66 48 68 49 69 52L78 80C83 82 85 86 85 91V111H11V91C11 86 13 82 18 80Z", W);
                    p.Path("M27 78L34 56H62L69 78Z", ground);
                    p.Ellipse(24f, 93f, 6f, 5f, ground);
                    p.Ellipse(72f, 93f, 6f, 5f, ground);
                    p.Rect(15f, 108f, 14f, 12f, W, 3f);
                    p.Rect(67f, 108f, 14f, 12f, W, 3f);
                    break;
                case 'r':
                    p.Ellipse(22f, 22f, 22f, 23f, W);
                    p.Path("M12 -4H32V24L22 30L12 24Z", ground);
                    p.Rect(14f, 36f, 16f, 84f, W, 8f);
                    break;
                case 's':
                    p.Way("M2 44L40 12L78 44", 10f, W);
                    p.Rect(3f, 54f, 8f, 66f, W);
                    p.Rect(69f, 78f, 8f, 42f, W);
                    p.Rect(3f, 100f, 74f, 9f, W);
                    p.Ellipse(21f, 84f, 8f, 9f, W);
                    p.Path("M31 97V88C40 68 66 72 68 97Z", W);
                    break;
                case 'c':
                    p.Path("M8 34H68C68 62 60 78 48 82H28C16 78 8 62 8 34Z", W);
                    p.Way("M66 40C86 35 88 56 74 63C70 65 66 66 60 66", 6f, W);
                    p.Path("M0 88H78C74 96 68 98 62 98H16C10 98 4 96 0 88Z", W);
                    break;
            }
            p.Pop();
        }

        /// <summary>한국 휴게소 예고. 거리가 없으면(들어가는 곳 앞) 화살표.</summary>
        public static Plate KrRest(string[] f, string dist, bool left)
        {
            if (f[2] == "t") return Board(242f, 150f, KrBlue, 2.42f, 8f, p =>
            {
                p.Path("M140 15C132 28 118 38 106 41C112 44 118 44 124 43C118 56 108 66 99 68C108 72 120 72 131 69L126 101H154L149 69C160 72 172 72 181 68C172 66 162 56 156 43C162 44 168 44 174 41C162 38 148 28 140 15Z", W);
                p.Rect(20f, 100f, 161f, 6f, W);
                p.Rect(39f, 70f, 42f, 3f, W);
                p.Rect(57f, 73f, 6f, 28f, W);
                p.Rect(29f, 84f, 18f, 17f, W);
                p.Rect(73f, 84f, 18f, 17f, W);
                Txt(p, f, 0, 95f, 136f, 24f, 0, 140f);
                Arrow(p, ExitArrow, left ? dist.Length > 0 ? 217f : 222f : dist.Length > 0 ? 200f : 196f, dist.Length > 0 ? 114f : 134f, dist.Length > 0 ? 24f : 36f, left ? -45f : 45f);
                p.Text(202f, 137f, 20f, dist, W, 0, 62f);
            });
            return new Plate
            {
                W = 400f, H = 280f, Ground = KrBlue, Meters = 4f,
                Draw = p =>
                {
                    p.Frame(4f, 4f, 392f, 193f, 2.5f, W, 9f);
                    p.Frame(4f, 202f, 392f, 74f, 2.5f, W, 9f);
                    p.Key = 2;
                    int n = f[2].Length;
                    float step = n > 3 ? 88f : 131f;
                    for (int i = 0; i < n; i++) Shop(p, f[2][i], 200f + (i - (n - 1) * 0.5f) * step, 40f, 1f, KrBlue, true);
                    p.Key = -1;
                    KrLine(p, f, 0, left && dist.Length == 0 ? 120f : 30f, 256f, 48f, 210f);
                    if (dist.Length > 0) p.Text(370f, 256f, 48f, dist, W, 1, 120f);
                    else Arrow(p, ExitArrow, left ? 62f : 338f, 262f, 50f, left ? -45f : 45f);
                    p.Key = -1;
                },
            };
        }

        /// <summary>한국 요금소 예고.</summary>
        public static Plate KrToll(string[] f, string dist) => Board(300f, 225f, KrGreen, 3f, 10f, p =>
        {
            float y = dist.Length > 0 ? 0f : 28f;
            Pair(p, f, 0, 150f, 78f + y, 50f, 48f, 38f, 0, 256f, false);
            p.Text(150f, 184f, 52f, dist, W, 0, 200f);
        });

        /// <summary>일본 휴게소 예고의 위 판(P 와 시설).</summary>
        public static Plate JpRest(string[] f)
        {
            bool small = f[2].Length < 2;
            float w = small ? 194f : 326f, h = small ? 85f : 115f, k = small ? 0.5f : 0.68f;
            return new Plate
            {
                W = w, H = h, Ground = JpGreen, Meters = small ? 2.4f : 3.6f,
                Draw = p =>
                {
                    int n = f[2].Length + 1;
                    float step = (w - 20f) / n, x = 10f + step * 0.5f;
                    p.Text(x, h * 0.5f + 60f * k, 166f * k, "P");
                    p.Key = 2;
                    for (int i = 1; i < n; i++) Shop(p, f[2][i - 1], x + step * i, h * 0.5f - 60f * k, k, JpGreen, false);
                    p.Key = -1;
                },
            };
        }

        /// <summary>일본 휴게소 예고의 아래 판(거리와 이름).</summary>
        public static Plate JpRestName(string[] f, string dist)
        {
            bool small = f[2].Length < 2;
            float w = small ? 194f : 326f, h = small ? 71f : 87f, cut = dist.Length == 0 ? 3f : small ? 84f : 128f;
            return new Plate
            {
                W = w, H = h, Ground = JpGreen, Meters = small ? 2.4f : 3.6f,
                Draw = p =>
                {
                    p.Rect(cut, 3f, w - cut - 3f, h - 6f, W);
                    p.Text(cut * 0.5f, h * 0.68f, h * 0.52f, dist, W, 0, cut - 12f);
                    float x = (cut + w - 3f) * 0.5f, max = w - cut - 18f;
                    Txt(p, f, 0, x, h * (f[1].Length > 0 ? 0.54f : 0.66f), h * 0.42f, 0, max, false, JpGreen);
                    Txt(p, f, 1, x, h * 0.86f, h * 0.27f, 0, max, false, JpGreen);
                    p.Key = -1;
                },
            };
        }

        /// <summary>일본 요금소 예고: 글과 거리를 한 줄에.</summary>
        /// <summary>ETC 전용 요금소 알림: 안내판 기둥에 덧다는 작은 판(사진 ref/일본-ETC전용-표시판.jpg, 폭은 어림).</summary>
        public static Plate JpEtc() => new()
        {
            W = 145f, H = 113f, Ground = EtcPurple, Meters = 1.2f,
            Draw = p =>
            {
                p.Text(72.5f, 40f, 40f, "ETC", W, 0, 110f);
                p.Text(72.5f, 78f, 40f, "専用", W, 0, 110f);
                p.Text(72.5f, 105f, 28f, "ONLY", W, 0, 110f, true);
            },
        };

        public static Plate JpToll(string[] f, string dist) => new()
        {
            W = 292f, H = 133f, Ground = JpGreen, Meters = 3.4f,
            Draw = p =>
            {
                float a = Math.Min(dist.Length > 0 ? 160f : 264f, p.Width(f[0], 50f)), b = dist.Length > 0 ? Math.Min(100f, p.Width(dist, 44f)) + 6f : 0f, x = 146f - (a + b) * 0.5f;
                float y = f[1].Length > 0 ? 62f : 84f;
                Txt(p, f, 0, x, y, 50f, -1, a);
                p.Text(x + a + 6f, y, 44f, dist, W, -1, 100f);
                Txt(p, f, 1, 146f, 112f, 44f, 0, 250f);
                p.Key = -1;
            },
        };

        // ---------------- 일본 고속도로

        /// <summary>노선 표시: 흰 바탕에 녹색 번호칸과 도로 이름. line = 녹색 바탕에 흰 테(이어서 가는 도로).</summary>
        static void JpMark(Painter p, string[] f, int no, float x, float y, float w, bool line = false)
        {
            if (f[no].Length == 0 && f[no + 1].Length == 0) return;
            float h = w * 0.31f, bw = h * 0.92f, tx = h * 0.1f + bw * 0.9f, mid = tx + (w - tx) * 0.5f, m = w - bw - h * 0.25f;
            p.Push(x, y);
            uint ink = line ? W : JpGreen;
            if (line) p.Frame(0f, 0f, w, h, 2f, W);
            else p.Rect(0f, 0f, w, h, W);
            if (line) p.Frame(h * 0.1f, h * 0.17f, bw * 0.9f, h * 0.66f, 1.5f, W, 3f);
            else p.Rect(h * 0.1f, h * 0.17f, bw * 0.9f, h * 0.66f, JpGreen, 3f);
            Txt(p, f, no, h * 0.1f + bw * 0.45f, h * 0.67f, h * 0.48f, 0, bw * 0.76f);
            Txt(p, f, no + 1, mid, h * (f[no + 2].Length > 0 ? 0.55f : 0.68f), h * 0.5f, 0, m, false, ink);
            Txt(p, f, no + 2, mid, h * 0.9f, h * 0.28f, 0, m, false, ink);
            p.Pop();
        }

        static void Straight(Painter p, float x, float y, float len, float deg)
        {
            const float t = 13f, h = t * 2.4f, hw = t * 1.6f;
            p.Push(x, y, 1f, deg);
            p.Path($"M{F(-t / 2)} 0V{F(h - len)}H{F(-hw)}L0 {F(-len)}L{F(hw)} {F(h - len)}H{F(t / 2)}V0Z", W);
            p.Pop();
        }

        /// <summary>갈라지는 쪽(right = 오른쪽으로 갈라짐).</summary>
        public static Plate JpGore(string[] f, bool right) => Board(300f, 196f, JpGreen, 4.7f, 14f, p =>
        {
            float cx = right ? 119f : 181f;
            Straight(p, right ? 216f : 84f, 168f, 108f, right ? 30f : -30f);
            JpMark(p, f, 0, cx - 70f, 14f, 140f);
            p.Push(0f, JpMarked(f, 0) ? 0f : -20f); // 노선 표시가 없으면 지명을 가운데로
            Names(p, f, 3, cx, 208f);
            p.Pop();
        });

        public static Plate JpThrough(string[] f) => Board(250f, 196f, JpGreen, 3.9f, 14f, p =>
        {
            Straight(p, 216f, 178f, 132f, 0f);
            JpMark(p, f, 7, 24f, 14f, 140f);
            Pair(p, f, 10, 94f, JpMarked(f, 7) ? 120f : 100f, 31f, 22f, 18f, 0, 158f, false);
        });

        static bool JpMarked(string[] f, int no) => f[no].Length + f[no + 1].Length > 0;

        static void Names(Painter p, string[] f, int i, float cx, float max)
        {
            if (f[i].Length > 0 && f[i + 2].Length > 0)
            {
                Pair(p, f, i, cx - 48f, 118f, 28f, 21f, 17f, 0, 88f, false, most: 90f);
                Pair(p, f, i + 2, cx + 52f, 118f, 28f, 21f, 17f, 0, 88f, false, most: 90f);
                return;
            }
            int k = f[i].Length > 0 ? i : i + 2;
            Pair(p, f, k, cx, 120f, 31f, 22f, 18f, 0, max, false);
        }

        /// <summary>나들목 · 분기점 이름.</summary>
        public static Plate JpTag(string[] f, string dist)
        {
            // 번호가 없으면 그만큼 좁은 판
            float cut = f[12].Length > 0 ? 0f : 56f, w = (dist.Length > 0 ? 330f : 246f) - cut;
            return Board(w, 50f, JpGreen, dist.Length > 0 ? 4.3f * w / 330f : 3.2f * w / 246f, 6f, p =>
            {
                if (cut == 0f) p.Rect(3f, 3f, 56f, 44f, W, 5f);
                Txt(p, f, 12, 31f, 36f, 30f, 0, 46f, false, JpGreen);
                Pair(p, f, 13, 70f - cut, 27f, 22f, 15f, 12f, -1, 164f, false);
                p.Text(w - 10f, 37f, 30f, dist, W, 1, 84f);
            });
        }

        /// <summary>고속도로 입구: 위 흰 칸에 들어갈 도로, 아래에 입구 번호 · 이름과 들어가는 쪽.</summary>
        public static Plate JpEnter(string[] f)
        {
            // 들어갈 도로를 안 적으면 위 흰 칸을 없앤 낮은 판
            float top = JpMarked(f, 0) ? 96f : 0f, h = top + 138f;
            bool road = f[0].Length > 0, no = f[3].Length > 0;
            return new Plate
            {
                W = 230f, H = h, Ground = JpGreen, Meters = 2.6f,
                Draw = p =>
                {
                    if (top > 0f)
                    {
                        p.Rect(0f, 0f, 230f, 96f, W);
                        if (road) p.Rect(12f, 24f, 56f, 50f, JpGreen, 5f);
                        Txt(p, f, 0, 40f, 62f, 34f, 0, 46f);
                        Pair(p, f, 1, road ? 148f : 115f, 50f, 34f, 28f, 20f, 0, road ? 140f : 200f, false, JpGreen);
                    }
                    p.Push(0f, top - 96f);
                    if (no) p.Rect(20f, 112f, 60f, 42f, W);
                    Txt(p, f, 3, 50f, 145.6f, 33.6f, 0, 50f, false, JpGreen);
                    Pair(p, f, 4, no ? 150f : 115f, 144f, 34f, 24f, 19f, 0, no ? 124f : 200f, false);
                    bool l = f[6] == "l";
                    Straight(p, l ? 140f : 100f, 222f, 60f, l ? -45f : 45f);
                    p.Pop();
                    p.Frame(1.5f, 1.5f, 227f, h - 3f, 3f, Ink);
                },
            };
        }

        /// <summary>분기점 예고: 갈라지는 길 그림과 분기점까지 거리.</summary>
        public static Plate JpAhead(string[] f, string dist) => Board(328f, f[12].Length + f[13].Length + dist.Length > 0 ? 388f : 342f, JpGreen, 3.6f, 14f, p =>
        {
            bool l = f[8].Length > 0, r = f[10].Length > 0, up = f[2].Length > 0 || f[3].Length > 0;
            float x = up ? 120f : 164f;
            float y = JpMarked(f, 5) ? 158f : 144f;
            Pair(p, f, 0, x, 46f, 30f, 21f, 17f, 0, up ? 110f : 290f, false);
            JpMark(p, f, 2, 186f, 24f, 118f, true);
            p.Way("M164 318V108", 12f, W);
            p.Path("M164 82L184 114H144Z", W);
            if (l)
            {
                JpMark(p, f, 5, 16f, 92f, 112f);
                Pair(p, f, 8, 72f, y, 30f, 22f, 16f, 0, 104f, false);
                p.Way("M164 262C140 250 150 212 110 212H54", 10f, W);
                p.Path("M22 212L56 194V230Z", W);
            }
            if (r)
            {
                JpMark(p, f, 5, 200f, 92f, 112f);
                Pair(p, f, 10, 256f, y, 30f, 22f, 16f, 0, 104f, false);
                p.Way("M164 292C196 290 214 268 196 250C182 236 196 212 226 212H270", 10f, W);
                p.Path("M304 212L270 194V230Z", W);
            }
            p.Key = f[12].Length > 0 ? 12 : -1;
            p.Text(164f, f[13].Length > 0 ? 352f : 360f, 24f, (f[12] + "  " + dist).Trim(), W, 0, 280f);
            p.Key = -1;
            Txt(p, f, 13, 164f, 372f, 14f, 0, 220f);
        });

        /// <summary>거리표 한 장(줄마다 판이 따로). 노선 이름을 적은 줄은 번호 자리에 노선 표시가 들어가고 판이 넓어짐.</summary>
        public static Plate JpMile(string[] f, int row, int distance)
        {
            int i = row * 6;
            bool road = f[i + 1].Length + f[i + 2].Length > 0;
            float w = road ? 440f : 380f;
            return Board(w, 64f, JpGreen, w / 100f, 7f, p =>
        {
            float x = road ? 164f : f[i].Length > 0 ? 82f : 16f;
            if (road) JpMark(p, f, i, 12f, 10f, 140f);
            else if (f[i].Length > 0)
            {
                p.Rect(12f, 13f, 60f, 38f, W, 3f);
                Txt(p, f, i, 42f, 43f, 31f, 0, 50f, false, JpGreen);
            }
            Pair(p, f, i + 3, x, 36f, 29f, 19f, 15f, -1, w - 122f - x, false);
            p.Text(w - 16f, 42f, 30f, Sign.Far(distance), W, 1, 98f);
            });
        }
    }
}
