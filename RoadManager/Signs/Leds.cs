using System;
using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Roads;
using RoadManager.Traffic;
using UnityEngine;

namespace RoadManager.Signs
{
    /// <summary>전광판에 보일 것. 번호가 곧 차례이고, 세이브에는 1 &lt;&lt; 번호로 남음.</summary>
    internal enum Topic { Disaster, Jam, Weather, Words }

    /// <summary>한 줄의 글 토막.</summary>
    internal struct Run
    {
        public string Text;
        public uint Color;
        public Run(string text, uint color) { Text = text; Color = color; }
    }

    /// <summary>전광판 화면 하나.</summary>
    internal sealed class Page
    {
        public Kind Kind;
        public Topic Topic;
        public Run[][] Lines;
        /// <summary>같은 화면이면 그림을 함께 쓰는 열쇠.</summary>
        public string Key;
    }

    /// <summary>
    /// 도로 전광판: 앞길의 첫 정체 · 날씨 · 재난 대피 · 직접 적은 문구를 재난 → 정체 → 날씨 → 문구 차례로 번갈아 보임.
    /// 글이 달라질 때만 그림을 새로 그리고, 그리기는 뒤에서 도는 스레드에 맡김. 나머지는 메인 스레드 전용.
    /// </summary>
    internal static class Leds
    {
        internal const uint Red = 0xFF3B2F, Orange = 0xFFA51F, Green = 0xB9E34B, Dark = 0x0B0C0D;
        internal const int AllShown = 15;
        internal const float Reach = 5000f;

        /// <summary>전광판이 선 자리에서 본 지금 상황.</summary>
        internal struct State
        {
            public bool Evacuating;
            /// <summary>0 없음 · 1 비 · 2 눈 · 3 안개.</summary>
            public int Weather;
            /// <summary>앞길 첫 정체까지 거리와 길이(m, 길이 0 = 정체 없음), 그 자리 이름, 지금 길 이름.</summary>
            public float Far, Length;
            public string Place, Road;
            /// <summary>아직 교통을 재지 못함: 정체도 원활도 말하지 않음.</summary>
            public bool Blind;
        }

        // ---------------- 문구

        /// <summary>글자 칸 수(반각 = 반 칸).</summary>
        internal static float Cells(string t)
        {
            float n = 0f;
            foreach (char c in t) n += c < 0x100 ? 0.5f : 1f;
            return n;
        }

        /// <summary>문구 칸에 적을 수 있는 글자 수. 문형에서 길게 적은 것을 기둥으로 옮겨도 글 칸이 뒤를 잘라 버리지 않게 이미 적힌 만큼은 둠.</summary>
        internal static int Limit(Kind k, string now) => Mathf.Max(Faces.Korean(k) || Faces.Gantry(k) ? 14 : 7, now.Length);

        /// <summary>일본 판에서 칸을 넘어 뒤가 안 보이는 문구가 있음(한국 판은 줄여서 다 보임).</summary>
        internal static bool Cut(Sign s) => !Faces.Korean(s.Kind) && Mathf.Max(Cells(s.Text[0]), Cells(s.Text[1])) > (Faces.Gantry(s.Kind) ? 14f : 7f);

        static string M(float m) => m < 950f ? Mathf.Max(100, Mathf.RoundToInt(m / 100f) * 100) + "m" : (m / 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "km";

        /// <summary>지금 보일 화면들(차례대로). 보일 것이 없으면 빈 배열.</summary>
        internal static Page[] Pages(Kind kind, int show, string[] words, State s)
        {
            bool kor = Faces.Korean(kind), big = Faces.Gantry(kind);
            var all = new List<Page>();
            void Add(Topic topic, Run[] a, Run[] b)
            {
                // 한국 고속도로는 세 줄: 첫 줄에 지금 길 이름
                var lines = kor && big ? new[] { One(s.Road ?? "", Green), a, b } : new[] { a, b };
                string key = (int)kind + "";
                foreach (var l in lines)
                {
                    key += "\n";
                    foreach (var r in l) key += r.Text + "\t" + r.Color + "\t";
                }
                all.Add(new Page { Kind = kind, Topic = topic, Lines = lines, Key = key });
            }
            bool On(Topic t) => (show >> (int)t & 1) != 0;
            if (On(Topic.Disaster) && s.Evacuating)
            {
                if (kor) Add(Topic.Disaster, One("재난 대피 중", Red), One("안내에 따라 이동", Orange));
                else Add(Topic.Disaster, One("避難指示中", Red), One("走行注意", Orange));
            }
            if (On(Topic.Jam) && !s.Blind)
            {
                string far = M(s.Far), place = s.Place ?? "";
                bool here = s.Far < 100f;
                if (s.Length <= 0f) Add(Topic.Jam, One(kor ? "앞길 원활" : "渋滞なし", Green), One("", Green));
                else if (kor) Add(Topic.Jam, One(here ? "여기부터" : (place.Length > 0 ? place + " " : "") + "앞 " + far, Orange), One("정체 " + M(s.Length), Red));
                else
                {
                    string first = here ? "ここから" : place + " " + far + "先";
                    // 칸을 넘으면 이름을 빼고 거리만
                    if (!here && (place.Length == 0 || Cells(first) > (big ? 14f : 7f))) first = (big ? "この先 " : "") + far + "先";
                    Add(Topic.Jam, One(first, Orange), big ? new[] { new Run("渋滞 " + M(s.Length) + " ", Red), new Run("通行注意", Orange) } : One("渋滞" + M(s.Length), Red));
                }
            }
            if (On(Topic.Weather) && s.Weather > 0)
            {
                if (kor) Add(Topic.Weather, One(s.Weather == 1 ? "빗길 미끄럼 주의" : s.Weather == 2 ? "눈길 미끄럼 주의" : "안개 주의", Orange), One("천천히 운전하세요", Orange));
                else
                {
                    string sky = s.Weather == 1 ? "雨" : s.Weather == 2 ? "雪" : "霧", why = s.Weather == 3 ? "視界不良" : "スリップ注意";
                    if (big || s.Weather == 3) Add(Topic.Weather, One(sky + " " + why, Orange), One("徐行", Orange));
                    else Add(Topic.Weather, One(sky + " 徐行", Orange), One(why, Orange));
                }
            }
            if (On(Topic.Words) && words[0].Length + words[1].Length > 0) Add(Topic.Words, One(words[0], Green), One(words[1], Green));
            return all.ToArray();
        }

        static Run[] One(string text, uint color) => new[] { new Run(text, color) };

        // ---------------- 그림

        /// <summary>화면 판: 단위 cm. 일본은 45cm 칸(반각 22.5cm)에 왼쪽부터, 한국은 줄마다 가운데.</summary>
        internal static Plate Face(Kind kind, Page page)
        {
            bool kor = Faces.Korean(kind), big = Faces.Gantry(kind);
            float w = kor ? big ? 900f : 450f : big ? 672f : 336f, h = kor ? big ? 330f : 138f : 96f;
            return new Plate
            {
                W = w, H = h, Ground = Dark, Meters = w / 100f, Glow = true,
                Draw = p =>
                {
                    if (page == null) return;
                    float size = big ? 60f : 45f, gap = (h - page.Lines.Length * size) / (page.Lines.Length + 1);
                    for (int i = 0; i < page.Lines.Length; i++)
                    {
                        if (kor)
                        {
                            foreach (var r in page.Lines[i]) p.Text(w * 0.5f, gap + (size + gap) * i + size * 0.86f, size, r.Text, r.Color, 0, w - 24f);
                            continue;
                        }
                        float x = 0f;
                        foreach (var r in page.Lines[i])
                            foreach (char c in r.Text)
                            {
                                bool half = c < 0x100;
                                if (c != ' ') p.Text(x + (half ? 12f : 24f), i * 48f + 41f, half ? 44f : 43f, c.ToString(), r.Color, 0, half ? 23f : 46f, half);
                                x += half ? 24f : 48f;
                            }
                    }
                },
            };
        }

        /// <summary>LED 점 하나의 크기(cm)와 그림에서 점 하나를 그리는 화소 수.</summary>
        static float Dot(Kind k) => k == Kind.KrLedGantry ? 2.5f : 1.5f;
        internal const int Zoom = 3;

        /// <summary>점마다 한 화소로 그린 뒤 키워서 점 사이에 어두운 틈을 냄. 위가 0 줄.</summary>
        internal static uint[] Matrix(Kind kind, Page page, out int w, out int h)
        {
            var plate = Face(kind, page);
            var a = SignModel.Paint(plate, Faces.Korean(kind), Mathf.RoundToInt(plate.W / Dot(kind)));
            w = a.W * Zoom;
            h = a.H * Zoom;
            var c = new uint[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    uint v = a.Pixels[y / Zoom * a.W + x / Zoom];
                    c[y * w + x] = x % Zoom == Zoom - 1 || y % Zoom == Zoom - 1 ? (v >> 1 & 0x7F7F7F) + (v >> 3 & 0x1F1F1F) : v;
                }
            a.Done();
            return c;
        }

        sealed class Shot { public Texture2D Face; public int Used; }

        const int Most = 96;
        static readonly Dictionary<string, Shot> shots = new();

        /// <summary>점 틈까지 넣은 화면을 올릴 크기로 맞춰 압축.</summary>
        internal static Baked Bake(Kind kind, Page page)
        {
            var v = Matrix(kind, page, out int w, out int h);
            int wide = SignModel.Up(w), tall = SignModel.Up(h);
            return new Baked(SignModel.Stretch(v, w, h, wide, tall), wide, tall);
        }

        /// <summary>화면 그림. 아직 그리는 중이면 null(다음 프레임에 다시 물음).</summary>
        internal static Texture2D Picture(Kind kind, Page page)
        {
            string key = page?.Key ?? "";
            if (!shots.TryGetValue(key, out var s))
            {
                var b = SignModel.Later(key, () => Bake(page?.Kind ?? kind, page));
                if (b == null) return null;
                Trim();
                shots[key] = s = new Shot { Face = b.Texture("전광판 화면") };
            }
            s.Used = Time.frameCount;
            return s.Face;
        }

        /// <summary>넘치면 가장 오래 안 쓴 것을 버림(지금 보이는 것은 프레임마다 쓰므로 남음).</summary>
        static void Trim()
        {
            if (shots.Count < Most) return;
            string old = null;
            foreach (var s in shots)
                if (old == null || s.Value.Used < shots[old].Used) old = s.Key;
            UnityEngine.Object.Destroy(shots[old].Face);
            shots.Remove(old);
        }

        internal static void Clear()
        {
            foreach (var s in shots.Values) UnityEngine.Object.Destroy(s.Face);
            shots.Clear();
            next = 0;
            turnAt = 0f;
        }

        // ---------------- 도시에서

        static int next;
        static float turnAt;

        /// <summary>프레임마다: 0.2초에 하나씩 돌아가며 상황을 다시 봄.</summary>
        internal static void Tick()
        {
            if (Time.realtimeSinceStartup < turnAt) return;
            turnAt = Time.realtimeSinceStartup + 0.2f;
            var all = SignSave.All;
            for (int i = 0; i < all.Length; i++)
            {
                next = (next + 1) % all.Length;
                if (!Faces.Led(all[next].Kind)) continue;
                World.Busy(); // 글이 자주 바뀌므로 글꼴을 들고 있음
                Look(all[next]);
                return;
            }
        }

        /// <summary>이 전광판의 화면들을 지금 상황으로.</summary>
        internal static void Look(Sign s)
        {
            try
            {
                s.Now = Around(s);
                s.Pages = Pages(s.Kind, s.Show, s.Text, s.Now);
            }
            catch (Exception e)
            {
                s.Pages ??= new Page[0];
                CSModernLog.Exception(e, "전광판 상황 보기");
            }
        }

        static State Around(Sign s)
        {
            var w = Singleton<WeatherManager>.instance;
            var now = new State { Evacuating = Singleton<DisasterManager>.instance.IsEvacuating(s.At), Blind = !Speeds.Known };
            if (w.m_currentRain > 0.2f) now.Weather = w.m_properties != null && w.m_properties.m_rainIsSnow ? 2 : 1;
            else if (w.m_currentFog > 0.2f) now.Weather = 3;
            if (!Route.Road(s, out ushort seg, out var mid, out bool toEnd))
            {
                now.Blind = true; // 길이 없어진 판에 '앞길 원활'이 나오지 않게
                return now;
            }
            var net = Singleton<NetManager>.instance;
            ref var road = ref net.m_segments.m_buffer[seg];
            now.Road = net.GetSegmentName(seg) ?? "";
            float at = Route.Along(seg, mid);
            if (!Bundle.Roads().Queue(seg, toEnd ? road.m_endNode : road.m_startNode, (toEnd ? 1f - at : at) * road.m_averageLength, Reach, (id, end) => Flows.Now(id, end) == Flow.Jam, out now.Far, out now.Length, out ushort where)) return now;
            // 막힌 곳 이름: 구역, 없으면 다른 길로 넘어간 뒤의 길 이름
            var spot = net.m_segments.m_buffer[where].m_middlePosition;
            byte d = Singleton<DistrictManager>.instance.GetDistrict(spot);
            string name = net.GetSegmentName(where) ?? "";
            now.Place = d != 0 ? Singleton<DistrictManager>.instance.GetDistrictName(d) ?? "" : name != now.Road ? name : "";
            return now;
        }

        /// <summary>지금 차례인 화면(보일 것이 없으면 null = 꺼진 판).</summary>
        internal static Page Turn(Sign s)
        {
            // 대어 보다 고속도로로 넘어가면 판 모양이 바뀜
            if (s.Pages == null || s.Pages.Length > 0 && s.Pages[0].Kind != s.Kind) Look(s);
            int n = s.Pages.Length;
            return n == 0 ? null : s.Pages[(int)(Time.realtimeSinceStartup / Mathf.Max(1, s.Period)) % n];
        }
    }
}
