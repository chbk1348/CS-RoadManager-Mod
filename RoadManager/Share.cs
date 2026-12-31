using System;
using CSModernUX;
using RoadManager.Roads;
using RoadManager.Signs;
using RoadManager.Traffic;

namespace RoadManager
{
    /// <summary>다른 모드가 이름으로 찾아 부르는 곳(대중교통 모드가 씀). 메인 스레드 전용. 이름과 인수를 바꾸면 상대가 못 찾음. 번호는 int(한도 모드가 ushort 를 uint 로 바꿈).</summary>
    public static class Share
    {
        /// <summary>도시에서 도는 중. 거짓이면 아래 함수를 부르지 않음(꺼진 모드의 파일도 게임이 불러옴).</summary>
        public static bool Live() => Host.Alive;

        /// <summary>노선을 긋기 전의 길 이름(노선이 바꾸지 않은 길이면 지금 이름).</summary>
        public static string Road(int seg) => Names.Before((ushort)seg);

        /// <summary>소통 상태: 0 모름 · 1 원활 · 2 서행 · 3 정체. toEnd = 구간의 끝 노드 쪽으로 가는 차로.</summary>
        public static int Flow(int seg, bool toEnd) => Speeds.Known ? (int)Flows.Now((ushort)seg, toEnd) : 0;

        /// <summary>그 방향 차들의 평균 속도(km/h). 차가 드물면 0.</summary>
        public static float Pace(int seg, bool toEnd) => Speeds.Known && Speeds.Read(Speeds.Slot((ushort)seg, toEnd), out _, out float kmh) >= 0.5f ? kmh : 0f;

        /// <summary>한국어 이름의 일본어 표기. 한자로 다 바꾸지 못하면 null.</summary>
        public static string Kanji(string name) => Reading.Kanaed(name) ? null : Reading.Japanese(name);
    }

    /// <summary>대중교통 모드에서 읽는 것. 그 모드가 없거나 꺼졌거나 모양이 다르면 빈 값.</summary>
    static class Transit
    {
        delegate bool Alive();
        delegate bool Outside(int building, out string name, out string roman);
        delegate string Booth(int building);
        delegate int Line(int seg, bool toEnd, int i);

        static Alive alive;
        static Outside city;
        static Booth toll;
        static Line bus;
        static bool asked;

        internal static bool On
        {
            get
            {
                if (!asked)
                {
                    asked = true;
                    try
                    {
                        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                            if (a.GetName().Name == "CS-Transit-Mod" && a.GetType("TransitExtension.Share") is { } t)
                            {
                                T Of<T>(string name) where T : class => Delegate.CreateDelegate(typeof(T), t.GetMethod(name)) as T;
                                city = Of<Outside>("City");
                                toll = Of<Booth>("Toll");
                                bus = Of<Line>("Bus");
                                alive = Of<Alive>("Live");
                            }
                    }
                    catch (Exception e)
                    {
                        alive = null;
                        CSModernLog.Exception(e, "대중교통 모드와 잇기 · 따로 동작함");
                    }
                }
                return alive != null && alive();
            }
        }

        /// <summary>외부 연결에 사용자가 정한 이름(그 방위의 도시 이름까지)과 로마자. 없으면 거짓.</summary>
        internal static bool City(int building, out string name, out string roman)
        {
            name = roman = "";
            return On && city(building, out name, out roman);
        }

        /// <summary>요금소에 사용자가 지은 이름(없으면 빈 글).</summary>
        internal static string Toll(int building) => On ? toll(building) ?? "" : "";

        /// <summary>이 구간을 이 방향으로 지나는 i 번째 버스 노선(없으면 0).</summary>
        internal static int Bus(int seg, bool toEnd, int i) => On ? bus(seg, toEnd, i) : 0;

        /// <summary>모드를 다시 켜면 새 판을 찾게.</summary>
        internal static void Clear()
        {
            alive = null;
            city = null;
            toll = null;
            bus = null;
            asked = false;
        }
    }
}
