using System;
using ColossalFramework.Math;
using System.Collections.Generic;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>노선 자가 검사(문제 없으면 null). 게임 밖에서도 돌아감.</summary>
    internal static class Check
    {
        /// <summary>안내판 그림 크기 맞추기: 크기 고르기 · 같은 크기면 그대로 · 끝 점까지 씀 · 색 섞기.</summary>
        static string Pictures()
        {
            foreach (var q in new[] { new[] { 64, 64 }, new[] { 65, 64 }, new[] { 380, 512 }, new[] { 298, 256 }, new[] { 1024, 1024 }, new[] { 3, 4 } })
                if (Signs.SignModel.Pot(q[0]) != q[1]) return "그림 크기 " + q[0] + " → " + Signs.SignModel.Pot(q[0]);
            for (int i = 0; i < 64; i++)
                if (Signs.SignModel.Between(i, 64, 64, out int same) != i || same != 0) return "같은 크기인데 점이 옮겨짐 " + i;
            foreach (int to in new[] { 256, 512 })
                for (int i = 0; i < to; i++)
                {
                    int a = Signs.SignModel.Between(i, to, 298, out int next);
                    if (a < 0 || a > 297 || next < 0 || next > 255 || a == 297 && next != 0) return "그림 밖의 점 " + i;
                }
            return Signs.SignModel.Blend(0xFFFFFF, 0xFFFFFF, 77) == 0xFFFFFF && Signs.SignModel.Blend(0, 0x804020, 128) == 0x402010 ? Squeeze() ?? Waiting() : "색 섞기";
        }

        /// <summary>압축: 두 끝 색과 점 번호 · 거꾸로 움직이는 색 · 아래 줄부터 · 줄인 그림까지의 길이.</summary>
        static string Squeeze()
        {
            string Four(uint a, uint b, uint c, uint d)
            {
                var v = new uint[16];
                for (int i = 0; i < 16; i++) v[i] = (i % 4) switch { 0 => a, 1 => b, 2 => c, _ => d };
                var to = new byte[8];
                Baked.Pack(v, to, 0);
                return BitConverter.ToString(to);
            }
            if (Four(0, 0, 0xFFFFFF, 0xFFFFFF) != "FF-FF-00-00-05-05-05-05" || Four(0, 0x555555, 0xAAAAAA, 0xFFFFFF) != "FF-FF-00-00-2D-2D-2D-2D") return "압축 단계 " + Four(0, 0x555555, 0xAAAAAA, 0xFFFFFF);
            if (Four(0x0000FF, 0x0000FF, 0xFFFF00, 0xFFFF00) != "E0-FF-1F-00-05-05-05-05") return "압축 색 " + Four(0x0000FF, 0x0000FF, 0xFFFF00, 0xFFFF00);
            if (Four(0xFF0000, 0xFF0000, 0xFF0000, 0xFF0000) != "00-F8-00-00-00-00-00-00") return "한 색 압축";
            var px = new uint[32];
            for (int i = 0; i < 16; i++) px[i] = 0xFFFFFF;
            var b = new Baked(px, 4, 8);
            // 4×8 두 덩이(아래 검정 · 위 흰색), 2×4 · 1×2 · 1×1 한 덩이씩
            return b.Data.Length == 40 && b.Data[0] == 0 && b.Data[8] == 0xFF && Baked.Size(1024, 512) == 349544 && px[0] == 0x808080 ? null : "줄인 그림";
        }

        /// <summary>뒤에서 만들기: 다 되면 한 번만 내줌 · 찾는 이가 있는 동안은 다른 것이 밀어내지 않음 · 버려진 것은 밀어냄 · 실패는 찾을 때 알림.</summary>
        static string Waiting()
        {
            int made = 0;
            Baked Make() { made++; return new Baked(new uint[16], 4, 4); }
            Baked Wait(object key, ref int frame, Func<Baked> make)
            {
                for (int i = 0; i < 500; i++)
                {
                    var b = Oven.Take(key, frame++, make);
                    if (b != null) return b;
                    System.Threading.Thread.Sleep(2);
                }
                return null;
            }
            Oven.Clear();
            int at = 10;
            if (Oven.Take("가", at, Make) != null || Oven.Take("나", at, Make) != null || Wait("가", ref at, Make) == null || made != 1) return "뒤에서 만들기 " + made;
            if (Wait("나", ref at, Make) == null || made != 2) return "다음 그림 " + made;
            Oven.Take("다", at, Make);
            if (Wait("라", ref at, Make) == null) return "버려진 그림이 자리를 차지함";
            try { Wait("마", ref at, () => throw new FormatException()); return "실패를 삼킴"; }
            catch (InvalidOperationException) { }
            return Wait("바", ref at, Make) == null ? "실패한 뒤 멈춤" : null;
        }

        internal static string Run() => Pictures() ?? Edges.SelfCheck() ?? Labels() ?? Dice.SelfCheck() ?? Save() ?? Points() ?? Choice() ?? Rename() ?? Link() ?? Ways() ?? Judging() ?? Placing() ?? Bundles() ?? Streets.SelfCheck();

        static string Labels()
        {
            string Of(bool jp, LineKind k, string no, string name) => new Line { Japan = jp, Kind = k, No = no, Name = name }.Label;
            return Of(false, LineKind.National, "3", "중앙대로") == "국도 3호선 중앙대로" && Of(false, LineKind.Highway, "60", "") == "고속도로 60호선" && Of(false, LineKind.Highway, "60", "서울양양고속도로") == "서울양양고속도로"
                && Of(true, LineKind.Highway, "E4", "北部道") == "E4 北部道" && Of(true, LineKind.Local, "25", "") == "県道25号" && Of(false, LineKind.Local, " ", " ") == "" ? null : "노선 이름";
        }

        static string Save()
        {
            var l = new Line { Id = 7, Japan = true, Kind = LineKind.Highway, No = "E4", Name = "北部道", Roman = "HOKUBU EXP", Posts = false, Points = new[] { new Vector3(1f, 2f, 3f), new Vector3(-4f, 5f, 6.5f) } };
            var kept = new Dictionary<ushort, Names.Was> { { 9, new Names.Was { Old = "옛길", Now = "E4 北部道" } } };
            var back = new Dictionary<ushort, Names.Was>();
            var raw = LineSave.Pack(new[] { l }, kept, 8, true);
            var got = LineSave.Unpack(raw, back, out int next, out bool off);
            if (got.Length != 1 || next != 8 || !off || got[0].Id != 7 || got[0].Label != l.Label || got[0].Roman != l.Roman || got[0].Posts || got[0].Points.Length != 2 || got[0].Points[1] != l.Points[1] || back[9].Old != "옛길") return "노선 저장하고 읽기";
            // 판 1(번호 16비트)도 읽음: 이름 하나뿐이라 뒤 글 둘 앞의 번호만 줄이면 됨
            var old = new List<byte>(raw);
            int tail = 2 + System.Text.Encoding.UTF8.GetByteCount("옛길") + System.Text.Encoding.UTF8.GetByteCount("E4 北部道");
            old.RemoveRange(old.Count - tail - 2, 2);
            old[4] = 1;
            back.Clear();
            LineSave.Unpack(old.ToArray(), back, out next, out off);
            if (back.Count != 1 || back[9].Old != "옛길" || back[9].Now != "E4 北部道") return "판 1 노선 저장 읽기";
            try { LineSave.Unpack(new List<byte>(raw).GetRange(0, raw.Length - 3).ToArray(), back, out next, out off); }
            catch (System.IO.IOException) { return null; }
            return "잘린 노선 저장을 읽음";
        }

        static string Points()
        {
            Vector3 P(float x, float z = 0f) => new(x, 0f, z);
            var a = Lines.Insert(Lines.Insert(new Vector3[0], P(0f)), P(100f));
            if (a.Length != 2 || a[0] != P(0f)) return "둘째 점";
            if (Lines.Insert(a, P(150f))[2] != P(150f)) return "끝에 잇기";
            if (Lines.Insert(a, P(-30f))[0] != P(-30f)) return "앞에 잇기";
            return Lines.Insert(a, P(50f, 20f))[1] == P(50f, 20f) ? null : "사이에 끼우기";
        }

        /// <summary>둘째 점을 맞은편 길에 찍었어도 이어지는 쪽 후보를 고름.</summary>
        static string Choice()
        {
            const float X = 1e6f;
            var pick = Finder.Choose(new[] { new[,] { { X, 100f }, { X, X } }, new[,] { { 50f, X }, { X, 70f } } }, out float total);
            return total == 170f && pick[0] == 0 && pick[1] == 1 && pick[2] == 1 && Finder.Choose(new float[0][,], out _).Length == 1 ? null : "맞은편 길 고르기 " + total;
        }

        static string Rename()
        {
            var names = new Dictionary<ushort, string> { { 1, "" }, { 2, "옛길" }, { 3, "" } };
            var kept = new Dictionary<ushort, Names.Was>();
            var made = new Dictionary<ushort, uint>();
            var index = new Dictionary<ushort, uint>();
            bool off = false;
            ushort plain = 0;
            int Go(params ushort[] on)
            {
                var want = new Dictionary<ushort, string>();
                foreach (ushort id in on) want[id] = "국도 3호선";
                return Names.Apply(kept, want, off, id => names.TryGetValue(id, out string n) ? n : null, (id, n) => names[id] = id == plain && n == "국도 3호선" ? "" : n, id => new List<ushort> { (ushort)(id - 1), (ushort)(id + 1) },
                    made, id => index.TryGetValue(id, out uint at) ? at : id, all => new List<ushort>(names.Keys).FindAll(id => all.Contains(names[id])));
            }
            if (Go(1, 2, 3, 4) != 3 || names[2] != "국도 3호선" || kept.ContainsKey(4)) return "도로 이름 붙이기";
            if (Go(1, 2, 3) != 0) return "이미 붙인 이름을 또 바꿈";
            names[3] = "손으로 고침";
            if (Go() != 2 || names[1] != "" || names[2] != "옛길" || names[3] != "손으로 고침" || kept.Count != 0) return "도로 이름 되돌리기";
            // 노선과 같은 이름을 손으로 지어 둔 길은 그 이름이 원래 이름
            names[1] = "국도 3호선";
            Go(1);
            Go();
            if (names[1] != "국도 3호선") return "같은 이름을 지어 둔 길 " + names[1];
            // 게임이 지은 이름이 노선 이름과 같으면 직접 지은 이름만 지워짐: 두 번 맞춰도 원래 이름으로
            names[1] = "손으로";
            plain = 1;
            Go(1);
            if (names[1] != "" || Go(1) != 0) return "게임 이름과 같은 노선 " + names[1];
            Go();
            plain = 0;
            if (names[1] != "손으로") return "게임 이름과 같은 노선에서 빠진 길 " + names[1];
            // 옛길 2 를 쪼개 5 · 6 이 되고(우리 이름만 물려받음) 이름 없던 3 을 업그레이드해 9 가 됨
            names[1] = names[3] = "";
            names[2] = names[4] = "옛길";
            Go(1, 2, 3, 4);
            names.Remove(2);
            names[5] = names[6] = "국도 3호선";
            Go(1, 5, 6, 3, 4);
            names.Remove(3);
            names[9] = "국도 3호선";
            // 길을 다시 찾기 전에 먼저 되돌려도 업그레이드한 9 의 원래 이름 기록은 남음(지은 차례를 모르는, 막 연 도시)
            made.Clear();
            Names.Undo(kept, id => names.TryGetValue(id, out string n) ? n : null, (id, n) => names[id] = n);
            if (names[1] != "" || names[5] != "옛길" || names[9] != "국도 3호선" || !kept.ContainsKey(3)) return "먼저 되돌리기 " + names[5];
            // 되돌려 두기: 새 번호까지 모두 원래대로, 다시 불러도 그대로
            off = true;
            Go(1, 5, 6, 9, 4);
            if (names[1] != "" || names[4] != "옛길" || names[5] != "옛길" || names[6] != "옛길" || names[9] != "" || kept.Count != 0) return "쪼갠 길의 원래 이름 " + names[5] + " / " + names[9];
            if (Go(1, 5, 6, 9, 4) != 0 || kept.Count != 0) return "되돌려 둔 채로 또 바꿈";
            // 20 을 반대 방향으로 뒤집어 노선에서 빠지고(25) 22 의 번호는 21 을 업그레이드한 것이 다시 씀: 저마다 원래 이름으로, 손으로 지은 30 은 그대로
            foreach (bool back in new[] { false, true })
            {
                off = false;
                names.Clear();
                index.Clear();
                kept.Clear();
                made.Clear();
                names[20] = "가길";
                names[21] = "나길";
                names[22] = "";
                names[30] = "국도 3호선";
                Go(20, 21, 22);
                names.Remove(20);
                names.Remove(21);
                names[25] = names[22] = names[26] = "국도 3호선";
                index[25] = 20;
                index[22] = 21;
                index[26] = 22;
                off = back;
                Go(22, 26);
                if (names[25] != "가길" || names[30] != "국도 3호선") return "뒤집힌 길의 이름 " + names[25] + " / " + names[30];
                Go();
                if (names[22] != "나길" || names[26] != "" || kept.Count != 0) return "번호를 다시 쓴 길의 이름 " + names[22] + " / " + names[26];
            }
            return null;
        }

        /// <summary>
        /// 고속도로 1 → 2 → 3 → 4(동쪽으로, 3차로)의 3 에서 연결로(1차로)가 오른쪽으로 갈라지고, 2 에서는 옆 연결로가 합쳐짐.
        /// 일반도로 10 ↔ 11 ↔ 12(북쪽으로)의 12 에서 연결로 21 이 오른쪽으로 들어가 14 에서 둘로 갈라지고 하나가 2 로 합쳐짐.
        /// </summary>
        static string Ways()
        {
            var nodes = new NetNode[32];
            var segs = new NetSegment[32];
            var ways = new int[32];
            var lanes = new int[32];
            var fast = new bool[32];
            void At(int n, float x, float z) => nodes[n].m_position = new Vector3(x, 0f, z);
            void Seg(int id, int a, int b, int way, int cars, bool quick, float len)
            {
                var d = (nodes[b].m_position - nodes[a].m_position).normalized;
                segs[id].m_startNode = (ushort)a;
                segs[id].m_endNode = (ushort)b;
                segs[id].m_startDirection = d;
                segs[id].m_endDirection = -d;
                segs[id].m_averageLength = len;
                nodes[a].AddSegment((ushort)id);
                nodes[b].AddSegment((ushort)id);
                ways[id] = way;
                lanes[id] = cars;
                fast[id] = quick;
            }
            At(1, 0f, 0f); At(2, 600f, 0f); At(3, 1000f, 0f); At(4, 1400f, 0f); At(5, 1200f, -60f);
            At(10, 300f, -900f); At(11, 300f, -600f); At(12, 300f, -300f); At(13, 300f, 0f); At(14, 400f, -200f); At(15, 700f, -300f); At(6, 0f, -600f);
            Seg(1, 1, 2, 1, 3, true, 600f);
            Seg(2, 2, 3, 1, 3, true, 400f);
            Seg(3, 3, 4, 1, 3, true, 400f);
            Seg(4, 3, 5, 1, 1, true, 210f);
            Seg(10, 10, 11, 3, 2, false, 300f);
            Seg(11, 11, 12, 3, 2, false, 300f);
            Seg(12, 12, 13, 3, 2, false, 290f);
            Seg(13, 11, 6, 3, 2, false, 300f);
            Seg(21, 12, 14, 1, 1, true, 140f);
            Seg(22, 14, 2, 1, 1, true, 280f);
            Seg(23, 14, 15, 1, 1, true, 310f);
            var w = new Walk(nodes, segs, i => ways[i], i => lanes[i], i => fast[i]);
            if (w.HighwayEnd(2, true).x != 996f || w.HighwayEnd(2, false).x != 604f)
                return "고속도로 이름 구간의 합류점과 분기점";
            ways[22] = 0;
            if (w.HighwayEnd(1, true).x != 996f || w.HighwayEnd(2, false).x != 4f)
                return "고속도로 이름 구간의 분기점과 시작점";
            fast[2] = false;
            if (w.HighwayEnd(1, true).x != 596f) return "고속도로 이름이 일반도로까지 이어짐";
            fast[2] = true;
            ways[22] = 1;
            // 고속도로 연결로가 일반도로 교차로에서 끝나는 곳은 갈라지는 곳이 아님
            fast[21] = false;
            fast[13] = true;
            if (w.Fork(11, 0) != 0) return "일반도로 교차로를 갈라지는 곳으로 봄";
            fast[21] = true;
            fast[13] = false;
            if (w.Fork(3, 0) != 2 || w.Fork(2, 0) != 0) return "갈라지는 곳 " + w.Fork(3, 0) + " " + w.Fork(2, 0);
            ushort through = w.Next(3, 2);
            if (through != 3 || w.Next(3, 2, through) != 4 || !w.Right(3, 3, 4)) return "곧은 길과 나가는 길";
            if (!w.Back(3, 2, 150f, true, out var at) || at.Seg != 2 || at.Left != 150f) return "150m 앞";
            // 합쳐지는 곳을 지나도 본선을 따라감 · 길이 모자라면 없음
            if (!w.Back(3, 2, 900f, true, out at) || at.Seg != 1 || at.Node != 2 || at.Left != 500f || w.Back(3, 2, 1100f, true, out at)) return "거슬러 오르기 " + at.Seg;
            string why = w.Enter(22, out var g);
            if (why != null || g.Node != 12 || g.From != 11 || g.Ramp != 21 || g.ForkNode != 14 || g.ForkSeg != 21) return "입구(갈라진 뒤를 누름) " + why + " " + g.Node + " " + g.From + " " + g.ForkNode;
            if (w.Enter(21, out g) != null || g.Node != 12 || g.ForkNode != 14) return "입구(갈라지기 전을 누름)";
            if (w.Turn(12, 11, 21) < 30f || w.Turn(12, 12, 21) > -30f) return "꺾는 쪽 " + w.Turn(12, 11, 21);
            if (!w.Guide(g, out at, out int arm) || at.Seg != 10 || at.Left != 60f || arm != 0) return "방향 안내판 자리 " + at.Seg + " " + arm;
            // 마크: 20m 떨어진 나란한 길은 가운데, 100m 떨어진 길은 그대로
            Bezier3 Flat(float z) => new(new Vector3(300f, 0f, z), new Vector3(200f, 0f, z), new Vector3(100f, 0f, z), new Vector3(0f, 0f, z));
            var marks = new[] { new Vector3(150f, 0f, 0f) };
            Line.Centre(marks, new[] { Flat(100f), Flat(20f) });
            if ((marks[0] - new Vector3(150f, 0f, 10f)).magnitude > 0.5f) return "마크 가운데 " + marks[0];
            Line.Centre(marks, new[] { Flat(110f) });
            if ((marks[0] - new Vector3(150f, 0f, 10f)).magnitude > 0.5f) return "먼 길의 마크 " + marks[0];
            // 노선 칸: 본선 E1, 연결로 4 는 노선이 없고 그 끝에서 만나는 27 이 E2
            var main = new Line { Id = 1, Japan = true, Kind = LineKind.Highway, No = "E1", Name = "東道" };
            var other = new Line { Id = 2, Japan = true, Kind = LineKind.Highway, No = "E2", Name = "西道" };
            var road = new Line { Id = 3, Japan = true, Kind = LineKind.National, No = "7" };
            At(9, 1200f, -400f);
            Seg(27, 5, 9, 1, 3, true, 340f);
            Line On(ushort s) => s is 1 or 2 or 3 ? main : s == 27 ? other : s is 11 or 12 ? road : null;
            var got = Numbers.Fork(w, On, 2, 3);
            if (got.Through != main || got.Exit != other || got.Right != other || got.Left != main) return "갈림목의 노선";
            // 노선이 연결로로 빠져나가면 곧은 쪽은 비움
            got = Numbers.Fork(w, s => s is 1 or 2 or 4 ? main : null, 2, 3);
            if (got.Through != null || got.Exit != main) return "빠져나가는 노선";
            // 연결로 끝에서 들어오기만 하는 길의 노선은 안 봄
            ways[27] = 2;
            got = Numbers.Fork(w, On, 2, 3);
            ways[27] = 1;
            if (got.Exit != null) return "들어갈 수 없는 길의 노선";
            // 본선이 뒤에서 왼쪽으로 크게 굽어도 왼쪽으로 빠지는 길은 왼쪽
            At(24, 2000f, 0f); At(25, 2400f, 300f); At(26, 2100f, 20f);
            Seg(28, 24, 25, 1, 3, true, 540f);
            Seg(29, 24, 26, 1, 1, true, 102f);
            segs[28].m_startDirection = Vector3.right;
            segs[28].m_endDirection = Vector3.back;
            if (w.Right(24, 28, 29)) return "뒤에서 굽는 본선의 나가는 쪽";
            // 본선이 끝에서만 휘면 오른쪽으로 빠지는 길은 오른쪽
            At(27, 3000f, 0f); At(28, 3120f, 4f); At(29, 3060f, -8f);
            Seg(30, 27, 28, 1, 3, true, 120f);
            Seg(31, 27, 29, 1, 1, true, 60f);
            segs[30].m_startDirection = Vector3.right;
            segs[30].m_endDirection = new Vector3(-0.6f, 0f, -0.8f);
            if (!w.Right(27, 30, 31)) return "끝에서 휘는 본선의 나가는 쪽";
            got = Numbers.Cross(w, On, 11, 12);
            if (got.Through != road || got.Right != main || got.Fast != main || got.Left != null) return "교차로의 노선";
            // 손대지 않은 칸은 채우고, 손으로 적은 칸은 두고, 노선이 없는 길로 가면 비움
            var sign = Sign.New(Kind.JpGantry, true);
            var both = new Numbers.Found { Through = main, Exit = other };
            if (!Numbers.Put(sign, both, true, false) || sign.Text[0] != "E2" || sign.Text[7] != "E1" || sign.Text[1] != "西道" || sign.Link[7] != 1) return "노선 칸 채우기";
            if (Numbers.Put(sign, both, true, false)) return "같은 노선을 또 채움";
            Links.Untie(sign, 0);
            sign.Text[0] = "E9";
            if (!Numbers.Put(sign, default, true, false) || sign.Text[0] != "E9" || sign.Text[7] != "" || sign.Text[8] != "" || sign.Link[7] != 0) return "손으로 적은 칸 " + sign.Text[0] + sign.Text[7];
            if (!Numbers.Put(sign, both, false, true) || sign.Text[0] != "E2") return "단추로 채우기";
            if (Numbers.Put(sign, default, false, false) || sign.Text[0] != "E2") return "놓은 판을 비움";
            if (!Numbers.Put(sign, default, true, false) || Numbers.Put(sign, default, true, false) || !Numbers.Put(sign, both, true, false) || sign.Text[7] != "E1") return "비운 뒤 다시 채우기";
            var other2 = Sign.New(Kind.JpGantry);
            if (Numbers.Put(other2, new Numbers.Found { Through = road }, true, false) || string.Join("", other2.Text) != "") return "맞지 않는 노선을 넣음";
            // 앞길 정체: 1 의 가운데에서 보면 300m 뒤 2 가 막힘, 3 까지 이어지면 길이가 늘어남
            bool Jam2(ushort s, bool end) => s == 2 && end;
            if (!w.Queue(1, 2, 300f, 5000f, Jam2, out float far, out float long_, out ushort where) || far != 300f || long_ != 400f || where != 2) return "앞쪽 정체 " + far + " " + long_;
            if (!w.Queue(1, 2, 300f, 5000f, (s, end) => s >= 2, out far, out long_, out where) || long_ != 800f) return "이어진 정체 " + long_;
            if (w.Queue(1, 2, 300f, 200f, Jam2, out far, out long_, out where) || w.Queue(1, 2, 300f, 5000f, (s, end) => s == 4, out far, out long_, out where)) return "먼 정체 · 나가는 길의 정체";
            // 연결로 4 끝의 고리 길이 모두 막혀도 한 바퀴만 셈
            At(7, 1300f, -160f); At(8, 1100f, -160f);
            Seg(24, 5, 7, 1, 1, true, 100f);
            Seg(25, 7, 8, 1, 1, true, 100f);
            Seg(26, 8, 5, 1, 1, true, 100f);
            if (!w.Queue(4, 5, 210f, 5000f, (s, end) => true, out far, out long_, out where) || long_ != 510f) return "고리 길의 정체 " + long_;
            return w.Enter(13, out g) == null ? "일반도로를 입구로 봄" : null;
        }

        /// <summary>
        /// 고속도로 1 → … → 9(동쪽, 3차로)와 맞은편 11 → … → 19(서쪽). 갈림목: 2 = 일반도로로 나가고 맞은편으로 들어감(나들목),
        /// 4 = 작은 안길을 거쳐 본선 5 로(휴게소), 6 = 다른 고속도로 31 → 33 에 합쳐짐(분기점), 7 = 맞은편으로 되돌아감, 3 = 건물이 붙은 샛길.
        /// </summary>
        static string Judging()
        {
            var nodes = new NetNode[64];
            var segs = new NetSegment[64];
            var ways = new int[64];
            var lanes = new int[64];
            var fast = new bool[64];
            int next = 1;
            void At(int n, float x, float z) => nodes[n].m_position = new Vector3(x, 0f, z);
            ushort Seg(int a, int b, int way, int cars, bool quick)
            {
                int id = next++;
                var d = nodes[b].m_position - nodes[a].m_position;
                segs[id].m_startNode = (ushort)a;
                segs[id].m_endNode = (ushort)b;
                segs[id].m_startDirection = d.normalized;
                segs[id].m_endDirection = -d.normalized;
                segs[id].m_averageLength = d.magnitude;
                nodes[a].AddSegment((ushort)id);
                nodes[b].AddSegment((ushort)id);
                ways[id] = way;
                lanes[id] = cars;
                fast[id] = quick;
                return (ushort)id;
            }
            for (int i = 1; i <= 9; i++) { At(i, i * 500f, 0f); At(10 + i, 5500f - i * 500f, 40f); }
            for (int i = 1; i < 9; i++) { Seg(i, i + 1, 1, 3, true); Seg(10 + i, 11 + i, 1, 3, true); }
            // 나들목: 2 → 20 – 21(일반도로) → 맞은편 18 로
            At(20, 1300f, -80f); At(21, 1300f, 300f);
            Seg(2, 20, 1, 1, true); Seg(20, 21, 3, 2, false); Seg(21, 18, 1, 1, true);
            // 휴게소: 4 → 22 – 23 → 5
            At(22, 2150f, -60f); At(23, 2300f, -60f);
            Seg(4, 22, 1, 1, true); ushort yard = Seg(22, 23, 1, 2, false); Seg(23, 5, 1, 1, true);
            // 분기점: 6 → 24 → 다른 고속도로 31 → 32 → 33 의 32 로
            At(24, 3300f, -100f); At(31, 3500f, 400f); At(32, 3500f, -400f); At(33, 3500f, -1200f);
            Seg(31, 32, 1, 3, true); Seg(32, 33, 1, 3, true); Seg(6, 24, 1, 1, true); Seg(24, 32, 1, 1, true);
            // 되돌아가는 길: 7 → 25 → 맞은편 13
            At(25, 3900f, -60f); At(26, 4000f, -30f);
            Seg(7, 25, 1, 1, true); Seg(25, 26, 1, 1, true); Seg(26, 13, 1, 1, true);
            // 샛길: 3 → 27 → 4
            At(27, 1750f, -50f);
            ushort lane = Seg(3, 27, 1, 1, true); Seg(27, 4, 1, 1, true);
            bool full = false;
            var j = new Judge(new Walk(nodes, segs, i => ways[i], i => lanes[i], i => fast[i]), s => ways[s] != 0, s => full && s == lane);
            string Is(ushort node, Judge.Meets want) => !j.Look(node) ? node + " 를 본선 갈림목으로 안 봄" : j.Found != want ? node + " 의 판정 " + j.Found : null;
            string bad = Is(2, Judge.Meets.Road) ?? Is(4, Judge.Meets.Rest) ?? Is(6, Judge.Meets.Highway) ?? Is(7, Judge.Meets.None) ?? Is(3, Judge.Meets.None);
            if (bad != null) return "갈림목 " + bad;
            full = true;
            if ((bad = Is(3, Judge.Meets.Rest)) != null) return "건물이 붙은 샛길 " + bad;
            if (j.Look(5) || j.Look(20)) return "합쳐지는 곳을 갈림목으로 봄";
            // 앞쪽 지명: 나들목 2(가람) · 휴게소 4 · 분기점 6(나루), 다른 고속도로 33 에서 다시 갈라지는 나들목(다솜)
            At(34, 3500f, -2000f); At(35, 3700f, -2000f);
            ushort after = Seg(33, 34, 1, 3, true); Seg(33, 35, 1, 1, true);
            var walk = new Walk(nodes, segs, i => ways[i], i => lanes[i], i => fast[i]);
            Place P(int id, PlaceKind k, string name, int node) => new() { Id = id, Kind = k, Name = name, At = nodes[node].m_position };
            Place ic = P(1, PlaceKind.Ic, "가람", 2), pa = P(2, PlaceKind.Pa, "쉼터", 4), jct = P(3, PlaceKind.Jct, "나루", 6), far = P(4, PlaceKind.Ic, "다솜", 33);
            Place Of(ushort n) => n == 2 ? ic : n == 4 ? pa : n == 6 ? jct : n == 33 ? far : null;
            var ahead = Towns.Ahead(walk, Of, 1, 2, 3);
            if (ahead.Count != 2 || ahead[0].Place != ic || ahead[1].Place != jct || ahead[1].Node != 6) return "앞쪽 분기점 · 나들목 " + ahead.Count;
            // 차가 가는 곳: 본선에서 나루 분기점으로 갈아탐 · 연결로 위 · 다 갈아탄 뒤, 가람 나들목으로 나감 · 일반도로에 나온 뒤
            string Go(ushort[] way, int here)
            {
                Trip.Say(Trip.Look(walk, way, way.Length, here, 100f, n => Of(n)), out string one, out string two);
                return one + "/" + two;
            }
            ushort[] Road(params int[] ids)
            {
                var r = new ushort[ids.Length];
                for (int i = 0; i < r.Length; i++) r[i] = (ushort)ids[i];
                return r;
            }
            ushort[] over = Road(1, 3, 5, 7, 9, 25, 26, 24), leave = Road(1, 17, 18);
            foreach (var t in new[]
            {
                new[] { Go(over, 0), "나루 분기점에서 갈아탈 예정 · 2.1km 앞/다음은 가람 나들목 · 100m 앞" }, new[] { Go(over, 4), "나루 분기점에서 갈아타는 중 · 100m 앞/" },
                new[] { Go(over, 5), "나루 분기점에서 갈아타는 중/" }, new[] { Go(over, 7), "/" },
                new[] { Go(leave, 0), "가람 나들목으로 나가는 중 · 100m 앞/" }, new[] { Go(leave, 1), "가람 나들목으로 나가는 중/" }, new[] { Go(leave, 2), "/" },
            })
                if (t[0] != t[1]) return "차가 가는 곳 " + t[0] + " ≠ " + t[1];
            var got = default(Numbers.Found);
            Numbers.Name(ref got, walk, Of, 1, 2);
            if (got.Place != ic || got.ExitTo?.Name != "가람" || got.ThroughTo?.Name != "나루" || !got.RightExit || got.RightTo != got.ExitTo) return "나들목의 지명 " + got.ExitTo?.Name + " " + got.ThroughTo?.Name;
            var sign = Sign.New(Kind.KrGantry);
            if (!Numbers.Put(sign, got, true, false) || sign.Text[3] != "나루" || sign.Text[4] != "Naru" || sign.Text[6] != "가람" || sign.Text[9] != "가람" || Numbers.Put(sign, got, true, false)) return "판의 지명 " + string.Join("|", sign.Text);
            sign.Text[3] = "손글씨";
            Numbers.Untie(sign, 3);
            if (Numbers.Put(sign, got, false, false) || sign.Text[3] != "손글씨" || !Numbers.Put(sign, got, false, true) || sign.Text[3] != "나루") return "손으로 적은 지명";
            ushort into = segs[nodes[6].m_segment0].m_endNode == 6 ? nodes[6].m_segment0 : nodes[6].m_segment1;
            got = default;
            Numbers.Name(ref got, walk, Of, into, 6);
            if (got.ExitTo?.Name != "다솜" || got.ThroughTo != null) return "분기점의 지명 " + got.ExitTo?.Name + " " + got.ThroughTo?.Name;
            var fork = Sign.New(Kind.JpAhead);
            Numbers.Put(fork, got, true, false);
            if (fork.Text[8] != "" || fork.Text[10] != "다솜" || fork.Text[12] != "나루JCT.") return "일본 예고의 지명 " + string.Join("|", fork.Text);
            // 이정표: 줄마다 채우고, 손으로 고친 줄은 두고, 다시 채우면 그대로
            foreach (var kind in new[] { Kind.KrMiles, Kind.JpMiles })
            {
                var miles = Sign.New(kind);
                int name = Faces.NameAt(kind), size = kind == Kind.KrMiles ? 3 : 6;
                if (!Numbers.Rows(miles, ahead, walk.Pos, true, false) || miles.Text[name] != "가람" || !miles.Text[size + name].StartsWith("나루") || miles.To[2].Set || miles.To[1].At != nodes[6].m_position || Numbers.Rows(miles, ahead, walk.Pos, true, false)) return "이정표 채우기 " + string.Join("|", miles.Text);
                miles.Text[name] = "손글씨";
                Numbers.Untie(miles, name + 1);
                if (Numbers.Rows(miles, ahead, walk.Pos, false, false) || miles.Text[name] != "손글씨") return "손으로 고친 이정표 줄";
                if (!Numbers.Rows(miles, new List<Towns.Stop>(), walk.Pos, true, false) || miles.Text[name] != "손글씨" || miles.To[1].Set || miles.Text[size + name] != "") return "이정표 비우기";
            }
            // 번호: 기점부터 차례로, 손으로 적은 번호는 두고, 휴게소는 뺌
            Step S(int seg) => new() { Seg = (ushort)seg, ToEnd = true };
            var steps = new List<Step>();
            for (ushort n = 1, s; n < 9 && (s = walk.Next(n, 0)) != 0; n++) steps.Add(S(s));
            var road = new Line { Kind = LineKind.Highway, There = new Path { Steps = steps.ToArray() } };
            var other = Towns.Count(walk, Of, new[] { road });
            if (steps.Count < 6 || other.Count != 2 || ic.No != "1" || jct.No != "2" || pa.No != "" || Towns.Count(walk, Of, new[] { road }).Count != 0) return "번호 붙이기 " + steps.Count + " " + ic.No + " " + jct.No;
            ic.Edited = true; ic.No = "15"; jct.No = "";
            Towns.Count(walk, Of, new[] { road });
            if (ic.No != "15" || jct.No != "2") return "손으로 적은 번호 " + ic.No + " " + jct.No;
            // 구역: 지금 있는 구역이 아닌 다음 구역
            var map = new Atlas { Area = p => p.x < 1200f ? "가" : p.x < 2200f ? "" : p.x < 3200f ? "나" : "다", Edge = n => n == 9 ? "밖" : "", Toward = (a, b, here, but) => b.x > a.x ? "동" : "서" };
            var town = Towns.Beyond(walk, map, 1, 1, 9000f);
            if (town?.Name != "나" || after == 0) return "다음 구역 " + town?.Name;
            if (Towns.Beyond(walk, map, 1, 1, 9000f, "나")?.Name != "다" || Towns.Beyond(walk, map, 1, 1, 400f)?.Name != "동") return "구역이 안 나오는 길의 지명";
            // 앞에 이름 있는 분기점이 없는 본선 끝: 도시 밖 이름. 이름 있는 곳 다음은 둘째 지명
            var last = Towns.First(walk, Of, 7, walk.Next(7, nodes[7].m_segment0), null, map);
            var two = Towns.First(walk, Of, 1, 1, null, map);
            if (last?.Name != "밖" || two?.Name != "가람" || two.Then?.Name != "나루") return "본선 끝의 지명 " + last?.Name + " " + two?.Name + " " + two?.Then?.Name;
            // 이정표: 모자란 줄은 지나는 구역으로, 가까운 차례
            string Rows(int most, Func<ushort, Place> of) => string.Join(" ", Towns.Listed(walk, of, map, 1, 2, most).ConvertAll(o => o.Place.Name).ToArray());
            if (Rows(2, Of) != "가람 나루" || Rows(3, Of) != "가람 나 나루" || Rows(3, n => null) != "나 다 밖") return "이정표에 적을 곳 " + Rows(3, Of) + " / " + Rows(3, n => null);
            ways[1] = 3; fast[1] = fast[3] = fast[5] = false;
            if (Rows(3, n => null) != "나 다 밖") return "일반도로의 이정표 " + Rows(3, n => null);
            fast[1] = fast[3] = fast[5] = true; ways[1] = 1;
            // 저절로 채울 칸이 묶음끼리 겹치지 않음
            foreach (Kind k in Enum.GetValues(typeof(Kind)))
            {
                var blank = Sign.New(k);
                if (blank.Auto != Numbers.Empty(blank)) return "빈 칸 " + k + " " + blank.Auto + " " + Numbers.Empty(blank);
            }
            return null;
        }

        /// <summary>묶기 · 다시 찾아도 이름이 남기 · 저장 왕복 · 안내판에 넣기.</summary>
        static string Placing()
        {
            var was = Places.All;
            int next = Places.Next;
            try
            {
                Gore At(PlaceKind k, float x, params ushort[] ramps) => new() { Kind = k, At = new Vector3(x, 0f, 0f), Ramps = ramps };
                Places.All = new Place[0];
                // 상행 · 하행 나들목은 하나, 연결로를 함께 쓰는 갈림목은 멀어도 하나, 요금소는 나들목 곁이어도 따로
                Places.Match(Places.Group(new List<Gore> { At(PlaceKind.Ic, 0f), At(PlaceKind.Ic, 400f), At(PlaceKind.Jct, 3000f, 7), At(PlaceKind.Ic, 4000f, 7, 8), At(PlaceKind.Toll, 200f), At(PlaceKind.Pa, 6000f) }));
                var all = Places.All;
                if (all.Length != 4) return "묶은 수 " + all.Length;
                Place Kinds(PlaceKind k) => Array.Find(Places.All, p => p.Kind == k);
                Place ic = Kinds(PlaceKind.Ic), jct = Kinds(PlaceKind.Jct), pa = Kinds(PlaceKind.Pa);
                if (ic?.At.x != 200f || jct?.At.x != 3500f || pa == null || Kinds(PlaceKind.Toll) == null) return "묶은 자리";
                ic.No = "7"; ic.Name = "가람"; ic.Roman = "Garam"; ic.Edited = true;
                pa.Kind = PlaceKind.Sa; pa.Fixed = true;
                Places.Match(Places.Group(new List<Gore> { At(PlaceKind.Pa, 6100f), At(PlaceKind.Jct, 3500f) }));
                if (Places.All.Length != 3 || Array.IndexOf(Places.All, ic) < 0 || !ic.Lost || jct.Lost || pa.Kind != PlaceKind.Sa || pa.Judged != PlaceKind.Pa || pa.At.x != 6100f) return "다시 찾기";
                var back = PlaceSave.Unpack(PlaceSave.Pack(Places.All, 9), out int n);
                var same = Array.Find(back, p => p.Id == ic.Id);
                if (n != 9 || back.Length != 3 || same == null || same.No != "7" || same.Name != "가람" || same.Roman != "Garam" || !same.Edited || same.At != ic.At || Array.Find(back, p => p.Id == pa.Id) is not { Fixed: true, Kind: PlaceKind.Sa, Judged: PlaceKind.Pa }) return "분기점 저장 왕복";
                // 숨긴 요금소는 다시 열어도 그 요금소
                Places.All = PlaceSave.Unpack(PlaceSave.Pack(new[] { new Place { Id = 3, Kind = PlaceKind.Not, Judged = PlaceKind.Toll, Fixed = true } }, 9), out _);
                Places.Match(Places.Group(new List<Gore> { At(PlaceKind.Toll, 50f) }));
                if (Places.All.Length != 1 || Places.All[0].Id != 3 || Places.All[0].Kind != PlaceKind.Not || Places.All[0].Lost) return "숨긴 요금소";
                Places.All = new[] { ic };
                ic.Lost = false;
                var miles = Sign.New(Kind.KrMiles);
                Places.Row(miles, 0, ic);
                if (miles.Text[0] != "가람" || miles.Text[1] != "Garam") return "이정표 줄 " + miles.Text[0];
                miles.Text[1] = "Karam";
                var far = new Place { Kind = PlaceKind.Ic, Name = "나루", Roman = "Naru" };
                Places.Row(miles, 0, far);
                if (miles.Text[1] != "Karam") return "로마자를 고친 줄을 덮음";
                Places.Row(miles, 0, far, true);
                if (miles.Text[1] != "Naru") return "저절로 채우던 줄";
                ic.Lost = true;
                if (Places.Near(ic.At, 100f, PlaceKind.Ic) != null || Places.Near(ic.At, 100f, lost: true) != ic) return "없어진 나들목";
                jct.Name = "나루";
                if (jct.Called(true) != "나루분기점" || jct.Called(false) != "나루JCT." || ic.Called(true) != "가람") return "적는 이름";
                foreach (Kind k in Enum.GetValues(typeof(Kind)))
                {
                    Places.Slots(k, out int no, out int name, out int roman);
                    var d = Faces.Defs(k);
                    foreach (int i in new[] { no, name, roman })
                        if (i >= d.Length || i >= 0 && Links.Slot(d, i) > 0) return "번호 · 이름 칸 " + k + " " + i;
                }
                string Map(PlaceKind k, bool korean, string named, string no = "", string roman = "") => string.Join("|", new Place { Kind = k, Name = named, No = no, Roman = roman }.Label(korean));
                if (Map(PlaceKind.Jct, false, "오사카분기점") != "Osaka JCT|大阪JCT" || Map(PlaceKind.Ic, true, "가람", "7") != "Garam IC|가람IC" || Map(PlaceKind.Ic, true, "", "7") != "IC 7" || Map(PlaceKind.Jct, true, "") != "JCT" || Map(PlaceKind.Ic, false, "大内IC", "", "Ouchi IC") != "Ouchi IC|大内IC")
                    return "지도 이름표 " + Map(PlaceKind.Jct, false, "오사카분기점") + " " + Map(PlaceKind.Ic, false, "大内IC", "", "Ouchi IC");
                var stop = new Place { Kind = PlaceKind.Sa, Name = "오사카" };
                string Rest(bool korean, byte way) => string.Join("|", stop.Label(korean, way));
                if (Rest(false, Place.Up) != "오사카 휴게소(상행)|大阪 SA (上り)" || Rest(false, Place.Down) != "오사카 휴게소(하행)|大阪 SA (下り)" || Rest(false, 0) != "오사카 휴게소|大阪 SA" || !Rest(true, Place.Up).EndsWith(" SA|오사카 휴게소(상행)")) return "휴게소 이름표 " + Rest(false, Place.Up) + " " + Rest(true, Place.Up);
                stop.Name = "가람";
                if (Map(PlaceKind.Ic, false, "가람") != "Karan IC" || Rest(false, Place.Up) != "가람 휴게소(상행)" || Map(PlaceKind.Ic, false, "カラム") != "Karamu IC|カラムIC") return "가타카나 뺀 이름표 " + Map(PlaceKind.Ic, false, "가람") + " " + Rest(false, Place.Up);
                stop.Sides = new[] { new Place.Side { Way = Place.Up }, new Place.Side { Way = Place.Down }, new Place.Side { Way = Place.Up } };
                if (stop.Spots != 3 || !stop.Spot(1, out _, out byte second) || second != Place.Down || stop.Spot(2, out _, out _)) return "휴게소 방향마다 하나";
                stop.Kind = PlaceKind.Ic;
                if (stop.Spots != 1 || Rest(true, 0).Contains("휴게소")) return "종류를 바꾼 이름표";
                var called = new Place { Kind = PlaceKind.Jct, Name = "오사카분기점" };
                if (called.Called(true) != "오사카분기점" || Reading.Japanese(called.Called(false)) != "大阪JCT." || called.Read(false) != "Osaka") return "분기점의 일본어 이름 " + Reading.Japanese(called.Called(false));
                // 일본 요금소 예고에만 요금소 이름
                var booth = new Place { Id = 5, Kind = PlaceKind.Toll, Name = "오사카" };
                Sign toll = Sign.New(Kind.JpToll), plain = Sign.New(Kind.KrToll);
                if (!Places.Put(toll, booth, true, false) || Reading.Shown(toll)[0] != "大阪料金所" || toll.Text[1] != "Osaka TOLL GATE" || toll.Place != 5) return "일본 요금소 이름 " + Reading.Shown(toll)[0] + " " + toll.Text[1];
                booth.Name = "大内料金所";
                if (booth.Gate != "大内料金所") return "이미 붙은 料金所 " + booth.Gate;
                if (Places.Put(plain, booth, true, false) || plain.Text[0] != "") return "한국 요금소 글";
                var sign = Sign.New(Kind.KrGantry);
                if (!Places.Put(sign, ic, true, false) || sign.Text[5] != "7" || sign.Text[6] != "가람" || sign.Place != ic.Id || Places.Put(sign, ic, true, false)) return "판에 이름 넣기";
                if (Places.Put(sign, null, false, false) || !Places.Put(sign, null, true, false) || string.Join("", sign.Text) != "" || sign.Place != 0 || Places.Put(sign, null, true, false)) return "이름 비우기";
                sign.Text[6] = "손글씨";
                Places.Untie(sign, 6);
                if (Places.Put(sign, ic, true, false) || !Places.Put(sign, ic, false, true)) return "손으로 적은 이름";
                Places.Untie(sign, 6);
                return sign.Place != 0 || Places.Put(sign, jct, true, false) ? "고친 이름 끊기" : null;
            }
            finally
            {
                Places.All = was;
                Places.Next = next;
                Places.Forget();
            }
        }

        /// <summary>한 벌의 글이 판마다 제 칸에 들어가고, 노선 연결도 따라감.</summary>
        static string Bundles()
        {
            foreach (var set in new[] { Kind.KrExitSet, Kind.JpExitSet, Kind.KrGateSet, Kind.JpGateSet })
            {
                var form = Sign.New(set, true);
                var from = Faces.Defs(set);
                for (int i = 0; i < from.Length; i++)
                    if (Links.Slot(from, i) > 0) form.Link[i] = 100 + i;
                bool gate = set is Kind.KrGateSet or Kind.JpGateSet, kor = Faces.Korean(set);
                foreach (var kind in gate ? kor ? new[] { Kind.KrGuide, Kind.KrEntry, Kind.KrGantry } : new[] { Kind.JpGuide, Kind.JpEnter, Kind.JpGantry } : kor ? new[] { Kind.KrOut, Kind.KrAhead } : new[] { Kind.JpGantry, Kind.JpAhead, Kind.JpMiles })
                    for (int arm = -1; arm <= 1; arm++)
                    {
                        var site = new Site { Sign = Sign.New(kind), Arm = arm, Right = arm > 0 };
                        Bundle.Write(site, form);
                        var defs = Faces.Defs(kind);
                        if (site.Map.Length != defs.Length) return "한 벌 칸 수 " + kind;
                        bool any = false;
                        for (int i = 0; i < defs.Length; i++)
                        {
                            int k = site.Map[i];
                            if (k < 0) continue;
                            any = true;
                            if (defs[i].Type != from[k].Type) return $"한 벌 칸 {set} → {kind} {i}";
                            int slot = Links.Slot(defs, i);
                            if (slot > 0 && slot == Links.Slot(from, k) && site.Sign.Link[i] != 100 + k) return $"한 벌 노선 연결 {kind} {i}";
                        }
                        if (!any) return "빈 판 " + kind;
                    }
            }
            return null;
        }

        static string Link()
        {
            var s = Sign.New(Kind.JpAhead, true);
            var l = new Line { Id = 5, Japan = true, Kind = LineKind.Highway, No = "E9", Name = "南道", Roman = "MINAMI EXP" };
            var d = Faces.Defs(s.Kind);
            if (Links.Slot(d, 2) != 3 || Links.Slot(d, 5) != 3 || Links.Slot(d, 0) != 0 || Links.Slot(Faces.Defs(Kind.KrGuide), 2) != 2 || Links.Slot(Faces.Defs(Kind.JpMiles), 0) != 0) return "노선 칸";
            Links.Tie(s, 5, l);
            var raw = new List<byte[]>();
            var got = SignSave.Unpack(SignSave.Pack(new[] { s }, raw), raw)[0];
            if (got.Link[5] != 5 || got.Text[6] != "南道" || got.Text[7] != "MINAMI EXP") return "노선 연결 저장";
            // 앞 판의 저장(고가 받침 · 거리 켜기 · 한 벌 · 연결이 없던 때)도 읽힘
            var ms = new System.IO.MemoryStream();
            s.Write(new System.IO.BinaryWriter(ms));
            const int All = 1 | 1 << 2 | 1 << 8 | 1 << 10 | 1 << 12; // 지명 셋 · 곧은 도로 · 분기점 이름
            // 손댄 칸을 적지 않던 저장: 보기 글이 남은 칸만 저절로 채울 칸(노선에 이은 5번 칸은 아님)
            if (got.Auto != s.Auto || s.Auto != All) return "저절로 채울 칸 " + got.Auto;
            foreach (int cut in new[] { 0, 4, 12, 13, 32, 38 })
            {
                var old = Sign.Read(new System.IO.BinaryReader(new System.IO.MemoryStream(ms.ToArray(), 0, (int)ms.Length - 24 - cut)));
                if (cut < 38 && old.Auto != All) return "옛 저장의 저절로 채울 칸 " + old.Auto;
                if (cut == 0) continue;
                if (old.Set != 0 || old.Goal.Set || old.Text[6] != "南道" || old.Link[5] != (cut < 38 ? 5 : 0)) return "앞 판 안내판 저장 " + cut;
            }
            // 일본 이정표 한 줄이 번호 · 지명 · 로마자 · 목적지 넷이던 저장
            var miles = Sign.New(Kind.JpMiles);
            ms = new System.IO.MemoryStream();
            miles.Write(new System.IO.BinaryWriter(ms));
            var now = ms.ToArray();
            int head = 2;
            foreach (string t in miles.Text) head += 1 + System.Text.Encoding.UTF8.GetByteCount(t);
            var was = new System.IO.MemoryStream();
            var w = new System.IO.BinaryWriter(was);
            w.Write(now[0]);
            w.Write((byte)12);
            for (int i = 0; i < 12; i++) w.Write("t" + i);
            w.Write(now, head, now.Length - head - 8);
            w.Write(1 << 1 | 1 << 9);
            was.Position = 0;
            var read = Sign.Read(new System.IO.BinaryReader(was));
            if (read.Text[0] != "t0" || read.Text[1] + read.Text[13] + read.Text[14] != "" || read.Text[3] != "t1" || read.Text[10] != "t6" || read.Text[15] != "t9" || read.Auto != (1 << 3 | 1 << 15)) return "앞 판 일본 이정표 저장 " + string.Join(",", read.Text) + read.Auto;
            Links.Untie(got, 8);
            if (got.Link[5] != 5) return "다른 칸이 연결을 끊음";
            Links.Untie(got, 7);
            return got.Link[5] == 0 ? null : "손으로 고친 뒤에도 이어짐";
        }
    }
}
