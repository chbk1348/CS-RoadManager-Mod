using System;
using System.Collections.Generic;
using System.Text;

namespace RoadManager.Signs
{
    /// <summary>
    /// 한글로 적은 이름을 판에 쓸 글로: 한국형은 로마자(국어의 로마자 표기법), 일본형은 일본어와 로마자(헵번).
    /// 큰 도시는 표의 한자로, 나머지는 소리대로 가타카나로. 한자만 적은 이름은 표에 있는 것만 읽음(읽는 법이 여럿이라).
    /// </summary>
    internal static class Reading
    {
        const int Max = 32; // 로마자 칸의 길이

        // ---------------- 한국

        static readonly string[] Ini = { "g", "kk", "n", "d", "tt", "r", "m", "b", "pp", "s", "ss", "", "j", "jj", "ch", "k", "t", "p", "h" };
        static readonly string[] Mid = { "a", "ae", "ya", "yae", "eo", "e", "yeo", "ye", "o", "wa", "wae", "oe", "yo", "u", "wo", "we", "wi", "yu", "eu", "ui", "i" };
        static readonly string[] End = { "", "k", "k", "k", "n", "n", "n", "t", "l", "k", "m", "l", "l", "l", "p", "l", "m", "p", "p", "t", "t", "ng", "t", "t", "k", "t", "p", "t" };
        /// <summary>뒤가 모음일 때의 받침(낙원 → Nagwon).</summary>
        static readonly string[] Over = { "", "g", "kk", "ks", "n", "nj", "n", "d", "r", "lg", "lm", "lb", "ls", "lt", "lp", "r", "m", "b", "ps", "s", "ss", "ng", "j", "ch", "k", "t", "p", "" };

        static readonly string[][] krEnds =
        {
            new[] { "신도시", "New Town" }, new[] { "고속도로", "Expwy" }, new[] { "나들목", "IC" }, new[] { "분기점", "JC" }, new[] { "휴게소", "Service Area" }, new[] { "요금소", "Tollgate" }, new[] { "요금내는곳", "Tollgate" }, new[] { "표받는곳", "Tollgate" },
            new[] { "터미널", "Terminal" }, new[] { "공항", "Airport" }, new[] { "시청", "City Hall" }, new[] { "공원", "Park" }, new[] { "터널", "Tunnel" }, new[] { "대교", "Bridge" }, new[] { "대학교", "Univ." }, new[] { "병원", "Hospital" }, new[] { "박물관", "Museum" }, new[] { "해수욕장", "Beach" }, new[] { "입구", "Entrance" }, new[] { "역", "Stn." },
        };

        /// <summary>세 글자부터 붙임표로 나눠 적는 뒷말(종로 → Jongno, 세종로 → Sejong-ro). 리는 청량리 · 왕십리처럼 이름의 일부일 때가 많아 뺌.</summary>
        static readonly string[][] krTails = { new[] { "대로", "-daero" }, new[] { "로", "-ro" }, new[] { "길", "-gil" }, new[] { "동", "-dong" }, new[] { "구", "-gu" }, new[] { "시", "-si" }, new[] { "군", "-gun" }, new[] { "읍", "-eup" }, new[] { "면", "-myeon" } };
        static readonly string[] krWhole = { "출구", "항구", "지구" };

        static string Kr(string w)
        {
            foreach (var e in krEnds)
            {
                if (w == e[0]) return e[1];
                if (w.EndsWith(e[0]) && (e[0].Length > 1 || w.Length > 2)) return Kr(w.Substring(0, w.Length - e[0].Length)) + " " + e[1];
            }
            if (w.Length > 2 && !Array.Exists(krWhole, w.EndsWith))
                foreach (var t in krTails)
                    if (w.EndsWith(t[0])) return Big(Sound(w.Substring(0, w.Length - t[0].Length))) + t[1];
            return Big(Sound(w));
        }

        static int Hangul(string w, int i) => i < w.Length && w[i] >= 0xAC00 && w[i] <= 0xD7A3 ? w[i] - 0xAC00 : -1;

        static string Sound(string w)
        {
            var o = new StringBuilder();
            string head = null; // 앞 받침 때문에 달라진 첫소리
            for (int k = 0; k < w.Length; k++)
            {
                int c = Hangul(w, k), next = Hangul(w, k + 1);
                if (c < 0)
                {
                    if (w[k] < 0x3130 || w[k] > 0x318F) o.Append(w[k]); // 치는 중인 낱자는 뺌
                    continue;
                }
                o.Append(head ?? Ini[c / 588]).Append(Mid[c % 588 / 28]);
                head = null;
                int f = c % 28;
                string end = End[f];
                if (f > 0 && next >= 0)
                {
                    int n = next / 588;
                    if (n == 11) end = Over[f];
                    else if (n == 5 && end is "n" or "l" && n == 5 || n == 2 && end == "l") { end = "l"; head = "l"; }
                    else if (n is 2 or 5 or 6)
                    {
                        end = end == "k" ? "ng" : end == "t" ? "n" : end == "p" ? "m" : end;
                        if (n == 5) head = "n";
                    }
                }
                o.Append(end);
            }
            return o.ToString();
        }

        static string Big(string t) => t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t.Substring(1);

        // ---------------- 일본

        /// <summary>한글 · 일본어 · 로마자. 한글의 쓰와 츠는 같게 봄.</summary>
        const string Cities = "홋카이도 北海道 Hokkaido,삿포로 札幌 Sapporo,하코다테 函館 Hakodate,아오모리 青森 Aomori,모리오카 盛岡 Morioka,센다이 仙台 Sendai,아키타 秋田 Akita,야마가타 山形 Yamagata,후쿠시마 福島 Fukushima,미토 水戸 Mito,우츠노미야 宇都宮 Utsunomiya,마에바시 前橋 Maebashi,다카사키 高崎 Takasaki,오미야 大宮 Omiya,사이타마 埼玉 Saitama,지바 千葉 Chiba,치바 千葉 Chiba,도쿄 東京 Tokyo,신주쿠 新宿 Shinjuku,시부야 渋谷 Shibuya,이케부쿠로 池袋 Ikebukuro,우에노 上野 Ueno,시나가와 品川 Shinagawa,긴자 銀座 Ginza,하네다 羽田 Haneda,나리타 成田 Narita,요코하마 横浜 Yokohama,가와사키 川崎 Kawasaki,가마쿠라 鎌倉 Kamakura,오다와라 小田原 Odawara,하코네 箱根 Hakone,니가타 新潟 Niigata,도야마 富山 Toyama,가나자와 金沢 Kanazawa,후쿠이 福井 Fukui,고후 甲府 Kofu,나가노 長野 Nagano,마츠모토 松本 Matsumoto,기후 岐阜 Gifu,시즈오카 静岡 Shizuoka,하마마츠 浜松 Hamamatsu,나고야 名古屋 Nagoya,오츠 大津 Otsu,교토 京都 Kyoto,오사카 大阪 Osaka,우메다 梅田 Umeda,난바 難波 Namba,사카이 堺 Sakai,고베 神戸 Kobe,히메지 姫路 Himeji,나라 奈良 Nara,와카야마 和歌山 Wakayama,돗토리 鳥取 Tottori,마츠에 松江 Matsue,오카야마 岡山 Okayama,구라시키 倉敷 Kurashiki,히로시마 広島 Hiroshima,야마구치 山口 Yamaguchi,시모노세키 下関 Shimonoseki,도쿠시마 徳島 Tokushima,다카마츠 高松 Takamatsu,마츠야마 松山 Matsuyama,고치 高知 Kochi,후쿠오카 福岡 Fukuoka,하카타 博多 Hakata,기타큐슈 北九州 Kitakyushu,고쿠라 小倉 Kokura,사가 佐賀 Saga,나가사키 長崎 Nagasaki,구마모토 熊本 Kumamoto,오이타 大分 Oita,벳푸 別府 Beppu,미야자키 宮崎 Miyazaki,가고시마 鹿児島 Kagoshima,오키나와 沖縄 Okinawa,나하 那覇 Naha,중앙 中央 Chuo,공항 空港 Airport,시청 市役所 City_Hall,공원 公園 Park,요금소 料金所 Toll_Gate";
        static readonly string[][] jpEnds =
        {
            new[] { "신도시", "ニュータウン", "New Town" }, new[] { "고속도로", "高速道", "EXP" }, new[] { "요금소", "料金所", "Toll Gate" }, new[] { "공항", "空港", "Airport" }, new[] { "시청", "市役所", "City Hall" }, new[] { "공원", "公園", "Park" }, new[] { "대교", "大橋", "Ohashi" }, new[] { "터널", "トンネル", "Tunnel" }, new[] { "온천", "温泉", "Onsen" }, new[] { "신사", "神社", "Shrine" }, new[] { "대학", "大学", "Univ." }, new[] { "병원", "病院", "Hospital" },
            new[] { "분기점", "JCT", "" }, new[] { "나들목", "IC", "" }, new[] { "휴게소", "SA", "" }, new[] { "역", "駅", "Sta." }, new[] { "선", "線", "Line" },
        };
        static readonly string[] marks = { "JCT.", "JCT", "IC", "SA", "PA" };
        static Dictionary<string, string[]> cities;

        static string[] City(string w)
        {
            if (cities == null)
            {
                var all = new Dictionary<string, string[]>();
                foreach (string one in Cities.Split(','))
                {
                    var p = one.Split(' ');
                    p[2] = p[2].Replace('_', ' ');
                    all[p[0]] = p;
                    all[p[1]] = p;
                }
                cities = all;
            }
            return cities.TryGetValue(w.Replace('쓰', '츠'), out var c) ? c : null;
        }

        /// <summary>낱말 하나의 일본어와 로마자(한자를 못 읽으면 null).</summary>
        static void Jp(string w, out string ja, out string en)
        {
            foreach (string m in marks)
                if (w.Length > m.Length && w.EndsWith(m))
                {
                    Jp(w.Substring(0, w.Length - m.Length), out ja, out en);
                    ja += m;
                    return;
                }
            var c = City(w);
            if (c != null)
            {
                ja = c[1];
                en = c[2];
                return;
            }
            foreach (var e in jpEnds)
                for (int i = 0; i < 2; i++)
                {
                    if (w == e[i])
                    {
                        ja = e[1];
                        en = e[2];
                        return;
                    }
                    if (w.EndsWith(e[i]) && w.Length > e[i].Length + (e[0].Length == 1 && i == 0 ? 1 : 0))
                    {
                        Jp(w.Substring(0, w.Length - e[i].Length), out ja, out en);
                        ja += e[1];
                        if (en != null) en = (en + " " + e[2]).Trim();
                        return;
                    }
                }
            ja = Korean(w) ? Kana(w) : w;
            en = Array.Exists(ja.ToCharArray(), k => k >= 0x3400 && k <= 0x9FFF) ? null : Big(Hepburn(ja));
        }

        // 행: a i u e o
        static readonly string[] V = { "ア", "イ", "ウ", "エ", "オ" }, K = { "カ", "キ", "ク", "ケ", "コ" }, G = { "ガ", "ギ", "グ", "ゲ", "ゴ" }, S = { "サ", "シ", "ス", "セ", "ソ" }, Z = { "ザ", "ジ", "ジュ", "ゼ", "ジョ" }, T = { "タ", "ティ", "トゥ", "テ", "ト" }, D = { "ダ", "ディ", "ドゥ", "デ", "ド" },
            N = { "ナ", "ニ", "ヌ", "ネ", "ノ" }, H = { "ハ", "ヒ", "フ", "ヘ", "ホ" }, M = { "マ", "ミ", "ム", "メ", "モ" }, R = { "ラ", "リ", "ル", "レ", "ロ" }, B = { "バ", "ビ", "ブ", "ベ", "ボ" }, P = { "パ", "ピ", "プ", "ペ", "ポ" }, C = { "チャ", "チ", "チュ", "チェ", "チョ" };
        /// <summary>첫소리 19개의 행. 낱말 첫머리의 ㄱ · ㄷ 은 カ · タ 행(가나자와 → カナザワ).</summary>
        static readonly string[][] rows = { G, K, N, D, T, R, M, B, P, S, S, V, Z, C, C, K, T, P, H };
        /// <summary>모음 21개 → 칸(5 = ㅡ) · 반모음(1 = y, 2 = w).</summary>
        static readonly int[] col = { 0, 3, 0, 3, 4, 3, 4, 3, 4, 0, 3, 3, 4, 2, 4, 3, 1, 2, 5, 1, 1 }, glide = { 0, 0, 1, 0, 0, 0, 1, 0, 0, 2, 2, 2, 1, 0, 2, 2, 2, 1, 0, 0, 0 };
        /// <summary>받침 28개 → ク · ン · ッ · ル · プ.</summary>
        const string Fin = " ククク" + "ンンンッルルルルルルルルンププッッンッックップ ";

        static string Kana(string w)
        {
            var o = new StringBuilder();
            bool first = true;
            for (int k = 0; k < w.Length; k++)
            {
                int h = Hangul(w, k);
                if (h < 0)
                {
                    if (w[k] < 0x3130 || w[k] > 0x318F) o.Append(w[k]);
                    first = true;
                    continue;
                }
                int i = h / 588, v = h % 588 / 28, x = col[v];
                var row = first && i == 0 ? K : first && i == 3 ? T : rows[i];
                if (x == 5) o.Append(row == S ? i == 10 ? "ツ" : "ス" : row == Z ? "ズ" : row == C ? "ツ" : row == T ? "ト" : row == D ? "ド" : row[2]);
                else if (glide[v] == 1) o.Append(row == V ? x == 0 ? "ヤ" : x == 2 ? "ユ" : "ヨ" : row[1].Substring(0, 1) + "ャ ュ ョ"[x]);
                else if (glide[v] == 2) o.Append(row == V ? x == 0 ? "ワ" : "ウ" + "ァィゥェォ"[x] : row[2].Substring(0, 1) + "ァィゥェォ"[x]);
                else o.Append(row[x]);
                char f = Fin[h % 28];
                if (f != ' ') o.Append(f == 'ッ' && Hangul(w, k + 1) < 0 ? 'ト' : f);
                first = false;
            }
            return o.ToString();
        }

        const string Table = "アaイiウuエeオoカkaキkiクkuケkeコkoガgaギgiグguゲgeゴgoサsaシshiスsuセseソsoザzaジjiズzuゼzeゾzoタtaチchiツtsuテteトtoダdaヂjiヅzuデdeドdoナnaニniヌnuネneノnoハhaヒhiフfuヘheホhoバbaビbiブbuベbeボboパpaピpiプpuペpeポpoマmaミmiムmuメmeモmoヤyaユyuヨyoラraリriルruレreロroワwaヲoンnヴvu";

        /// <summary>가나 → 헵번식 로마자. 표지처럼 긴 모음은 줄여 적음(오오사카 → Osaka).</summary>
        static string Hepburn(string kana)
        {
            var o = new StringBuilder();
            bool twice = false;
            foreach (char raw in kana)
            {
                char c = raw >= 'ぁ' && raw <= 'ゖ' ? (char)(raw + 0x60) : raw;
                if (c == 'ッ') { twice = true; continue; }
                if (c == 'ー') continue;
                int small = "ァィゥェォャュョ".IndexOf(c), at = small >= 0 ? -1 : Table.IndexOf(c);
                if (small >= 0 && o.Length > 0)
                {
                    string was = o.ToString();
                    char v = "aiueoauo"[small];
                    if (small >= 5) o.Length -= was.EndsWith("shi") || was.EndsWith("chi") || was.EndsWith("ji") ? 1 : 0;
                    if (small >= 5 && o.Length == was.Length) { o.Length--; o.Append('y'); }
                    if (small < 5)
                    {
                        o.Length--;
                        if (was.EndsWith("ku") || was.EndsWith("gu") || o.Length == 0 || was[was.Length - 1] == 'u' && "aeion".IndexOf(was[was.Length - 2]) >= 0) o.Append('w');
                    }
                    o.Append(v);
                    continue;
                }
                if (at < 0 || c < 'ァ' || c > 'ヺ')
                {
                    o.Append(raw);
                    twice = false;
                    continue;
                }
                int end = at + 1;
                while (end < Table.Length && Table[end] < 'ァ') end++;
                string s = Table.Substring(at + 1, end - at - 1);
                if (twice) o.Append(s[0] == 'c' ? 't' : s[0]);
                twice = false;
                o.Append(s);
            }
            return o.ToString().Replace("oo", "o").Replace("uu", "u");
        }

        // ---------------- 쓰는 곳

        internal static bool Korean(string t)
        {
            foreach (char c in t)
                if (c >= 0xAC00 && c <= 0xD7A3 || c >= 0x3130 && c <= 0x318F) return true;
            return false;
        }

        /// <summary>대중교통 모드에서 외부 연결에 직접 적은 로마자. 이름마다.</summary>
        static readonly Dictionary<string, string> given = new();

        /// <summary>전광판용 큰 글자(KANA CITY)는 표지처럼 첫 글자만 크게.</summary>
        internal static void Give(string name, string roman)
        {
            roman = roman.Trim();
            if (roman.Length > Max) roman = roman.Substring(0, Max);
            if (roman == roman.ToUpperInvariant()) roman = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(roman.ToLowerInvariant());
            if (roman.Length > 0) given[name.Trim()] = roman;
            else given.Remove(name.Trim());
        }

        internal static void Forget() => given.Clear();

        /// <summary>이름의 로마자. 한글이나 가나가 없거나 읽을 수 없는 한자가 있으면 빈 글.</summary>
        internal static string Roman(string name, bool korean)
        {
            if (given.TryGetValue(name.Trim(), out string own)) return own;
            var words = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool read = false;
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                if (korean)
                {
                    read |= Korean(w);
                    words[i] = Korean(w) ? Kr(w) : w;
                    continue;
                }
                Jp(w, out _, out string en);
                if (en == null) return "";
                read |= en != w;
                words[i] = en;
            }
            if (!read) return "";
            string all = string.Join(" ", words).Trim();
            return all.Length > Max ? all.Substring(0, Max) : all;
        }

        /// <summary>일본형 판에 그릴 이름. 한글이 없으면 그대로.</summary>
        internal static string Japanese(string name)
        {
            if (!Korean(name)) return name;
            var words = name.Split(' ');
            for (int i = 0; i < words.Length; i++)
                if (Korean(words[i])) Jp(words[i], out words[i], out _);
            return string.Join("", words);
        }

        /// <summary>한글 이름이 한자로 다 바뀌지 않고 가타카나가 섞여 나옴.</summary>
        internal static bool Kanaed(string name)
        {
            if (!Korean(name)) return false;
            foreach (char c in Japanese(name))
                if (c >= 'ァ' && c <= 'ヺ') return true;
            return false;
        }

        /// <summary>이름을 고쳤을 때의 로마자: 비었거나 저절로 채운 그대로면 새 이름을 따르고, 손으로 적은 것은 둠.</summary>
        internal static string Follow(string was, string now, string roman, bool korean) => now == was || roman.Length > 0 && roman != Roman(was, korean) ? roman : Roman(now, korean);

        /// <summary>판에 그릴 글들: 일본형의 한글 이름은 일본어로, 로마자 칸의 한글은 로마자로, 꺼 둔 칸은 비움(판마다 빈 칸의 자리를 메움). 적은 글은 바꾸지 않음.</summary>
        internal static string[] Shown(Sign s)
        {
            bool kor = Faces.Korean(s.Kind);
            var d = Faces.Defs(s.Kind);
            var all = s.Text;
            for (int i = 0; i < d.Length; i++)
            {
                if (s.Hides(i) && s.Text[i].Length > 0)
                {
                    if (all == s.Text) all = (string[])all.Clone();
                    all[i] = "";
                    continue;
                }
                if (i == s.Raw || !Korean(s.Text[i]) || (kor || d[i].Type != Field.Text) && d[i].Type != Field.Roman) continue;
                if (all == s.Text) all = (string[])all.Clone();
                all[i] = d[i].Type == Field.Text ? Japanese(all[i]) : Roman(all[i], kor);
            }
            return all;
        }

        /// <summary>자가 검사(문제 없으면 null).</summary>
        internal static string SelfCheck()
        {
            string[,] kr =
            {
                { "강변", "Gangbyeon" }, { "중앙역", "Jungang Stn." }, { "새솔신도시", "Saesol New Town" }, { "북항", "Bukhang" }, { "종로", "Jongno" }, { "세종대로", "Sejong-daero" }, { "신라", "Silla" }, { "별내", "Byeollae" }, { "왕십리", "Wangsimni" }, { "청량리", "Cheongnyangni" }, { "독립문", "Dongnimmun" }, { "낙원", "Nagwon" },
                { "압구정", "Apgujeong" }, { "백마", "Baengma" }, { "강남구", "Gangnam-gu" }, { "대구", "Daegu" }, { "강동", "Gangdong" }, { "역삼동", "Yeoksam-dong" }, { "인천 공항", "Incheon Airport" }, { "제2터널", "Je2 Tunnel" }, { "서울", "Seoul" }, { "울산", "Ulsan" }, { "요금내는곳", "Tollgate" }, { "IC", "" }, { "강ㅂ", "Gang" }, { "", "" }, { "한강진", "Hangangjin" }, { "월악산", "Woraksan" },
            };
            for (int i = 0; i < kr.GetLength(0); i++)
                if (Roman(kr[i, 0], true) != kr[i, 1]) return kr[i, 0] + " → " + Roman(kr[i, 0], true);
            string[,] jp =
            {
                { "오사카", "大阪", "Osaka" }, { "다카마쓰", "高松", "Takamatsu" }, { "츠루하마", "ツルハマ", "Tsuruhama" }, { "츠루하마역", "ツルハマ駅", "Tsuruhama Sta." }, { "오사카공항", "大阪空港", "Osaka Airport" }, { "미오자카", "ミオザカ", "Miozaka" }, { "신마치", "シンマチ", "Shinmachi" }, { "쇼와", "ショワ", "Showa" }, { "큐슈", "キュシュ", "Kyushu" }, { "잇초메", "イッチョメ", "Itchome" },
                { "중앙분기점", "中央JCT", "Chuo" }, { "미도리JCT.", "ミドリJCT.", "Midori" }, { "北港", "北港", "" }, { "大阪駅", "大阪駅", "Osaka Sta." }, { "みどり台", "みどり台", "" }, { "みどり", "みどり", "Midori" }, { "가나자와 역", "金沢駅", "Kanazawa Sta." }, { "", "", "" }, { "와이", "ワイ", "Wai" }, { "위즈", "ウィズ", "Wizu" }, { "고조", "コジョ", "Kojo" },
            };
            for (int i = 0; i < jp.GetLength(0); i++)
                if (Japanese(jp[i, 0]) != jp[i, 1] || Roman(jp[i, 0], false) != jp[i, 2]) return jp[i, 0] + " → " + Japanese(jp[i, 0]) + " · " + Roman(jp[i, 0], false);
            // 저절로 채운 것은 따라가고, 손으로 적은 것은 둠
            if (Follow("", "강", "", true) != "Gang" || Follow("강", "강변", "Gang", true) != "Gangbyeon" || Follow("강", "강변", "River", true) != "River" || Follow("강변", "", "Gangbyeon", true) != "") return "로마자 따라가기";
            var kept = new Dictionary<string, string>(given);
            Give("가나시", "KANA CITY");
            string big = Roman("가나시", false);
            Give("가나시", "");
            bool gone = Roman("가나시", false) != "Kana City";
            given.Clear();
            foreach (var g in kept) given.Add(g.Key, g.Value);
            if (big != "Kana City" || !gone) return "받은 로마자 " + big;
            var s = Sign.New(Kind.JpGuide);
            s.Text[0] = "도쿄";
            s.Text[1] = "신주쿠";
            var t = Shown(s);
            return t[0] == "東京" && t[1] == "Shinjuku" && s.Text[0] == "도쿄" ? null : "판에 그릴 글 " + t[0] + " " + t[1];
        }
    }
}
