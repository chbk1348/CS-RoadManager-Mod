using System.Collections.Generic;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>노선 자가 검사(문제 없으면 null). 게임 밖에서도 돌아감.</summary>
    internal static class Check
    {
        internal static string Run() => Labels() ?? Save() ?? Points() ?? Choice() ?? Rename() ?? Link() ?? Ways() ?? Bundles();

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
            bool off = false;
            int Go(params ushort[] on)
            {
                var want = new Dictionary<ushort, string>();
                foreach (ushort id in on) want[id] = "국도 3호선";
                return Names.Apply(kept, want, off, id => names.TryGetValue(id, out string n) ? n : null, (id, n) => names[id] = n, id => new List<ushort> { (ushort)(id - 1), (ushort)(id + 1) });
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
            // 옛길 2 를 쪼개 5 · 6 이 되고(우리 이름만 물려받음) 이름 없던 3 을 업그레이드해 9 가 됨
            names[1] = names[3] = "";
            names[2] = names[4] = "옛길";
            Go(1, 2, 3, 4);
            names.Remove(2);
            names[5] = names[6] = "국도 3호선";
            Go(1, 5, 6, 3, 4);
            names.Remove(3);
            names[9] = "국도 3호선";
            // 되돌려 두기: 새 번호까지 모두 원래대로, 다시 불러도 그대로
            off = true;
            Go(1, 5, 6, 9, 4);
            if (names[1] != "" || names[4] != "옛길" || names[5] != "옛길" || names[6] != "옛길" || names[9] != "" || kept.Count != 0) return "쪼갠 길의 원래 이름 " + names[5] + " / " + names[9];
            return Go(1, 5, 6, 9, 4) == 0 && kept.Count == 0 ? null : "되돌려 둔 채로 또 바꿈";
        }

        /// <summary>
        /// 고속도로 1 → 2 → 3 → 4(동쪽으로, 3차로)의 3 에서 연결로(1차로)가 오른쪽으로 갈라지고, 2 에서는 옆 연결로가 합쳐짐.
        /// 일반도로 10 ↔ 11 ↔ 12(북쪽으로)의 12 에서 연결로 21 이 오른쪽으로 들어가 14 에서 둘로 갈라지고 하나가 2 로 합쳐짐.
        /// </summary>
        static string Ways()
        {
            var nodes = new NetNode[16];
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

        /// <summary>한 벌의 글이 판마다 제 칸에 들어가고, 노선 연결도 따라감.</summary>
        static string Bundles()
        {
            foreach (var set in new[] { Kind.KrExitSet, Kind.JpExitSet, Kind.KrGateSet, Kind.JpGateSet })
            {
                var form = Sign.New(set);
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
            var s = Sign.New(Kind.JpAhead);
            var l = new Line { Id = 5, Japan = true, Kind = LineKind.Highway, No = "E9", Name = "南道", Roman = "MINAMI EXP" };
            var d = Faces.Defs(s.Kind);
            if (Links.Slot(d, 2) != 3 || Links.Slot(d, 5) != 3 || Links.Slot(d, 0) != 0 || Links.Slot(Faces.Defs(Kind.KrGuide), 2) != 2 || Links.Slot(Faces.Defs(Kind.JpMiles), 0) != 0) return "노선 칸";
            Links.Tie(s, 5, l);
            var raw = new List<byte[]>();
            var got = SignSave.Unpack(SignSave.Pack(new[] { s }, raw), raw)[0];
            if (got.Link[5] != 5 || got.Text[6] != "南道" || got.Text[7] != "MINAMI EXP") return "노선 연결 저장";
            // 앞 판의 저장(거리 켜기 · 한 벌 · 연결이 없던 때)도 읽힘
            var ms = new System.IO.MemoryStream();
            s.Write(new System.IO.BinaryWriter(ms));
            foreach (int cut in new[] { 1, 20, 26 })
            {
                var old = Sign.Read(new System.IO.BinaryReader(new System.IO.MemoryStream(ms.ToArray(), 0, (int)ms.Length - cut)));
                if (old.Set != 0 || old.Goal.Set || old.Text[6] != "南道" || old.Link[5] != (cut < 26 ? 5 : 0)) return "앞 판 안내판 저장 " + cut;
            }
            Links.Untie(got, 8);
            if (got.Link[5] != 5) return "다른 칸이 연결을 끊음";
            Links.Untie(got, 7);
            return got.Link[5] == 0 ? null : "손으로 고친 뒤에도 이어짐";
        }
    }
}
