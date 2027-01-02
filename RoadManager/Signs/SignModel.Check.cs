using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace RoadManager.Signs
{
    internal sealed partial class SignModel
    {
        /// <summary>
        /// 자가 검사(문제 없으면 null): 저장하고 다시 읽기 · 판이 기둥 안에 들고 서로 안 겹침 · 면이 바깥을 봄. 게임 밖에서도 돌아감.
        /// dump = 모양을 적을 폴더(눈으로 볼 때, 없으면 null).
        /// </summary>
        internal static string SelfCheck(byte[] file, string dump)
        {
            parts = Read(file);
            string marks = NoticeArt.SelfCheck();
            if (marks != null) return "표지 도안 " + marks;
            for (int k = 0; k <= (int)Faces.Last; k++)
                for (int lanes = 1; lanes <= 6; lanes++)
                    foreach (bool left in new[] { false, true })
                    {
                        string bad = !Faces.Placed((Kind)k) ? null : CheckOne((Kind)k, lanes, left, dump);
                        if (bad != null) return $"{(Kind)k} {lanes}차로 {(left ? "왼쪽" : "오른쪽")}: {bad}";
                    }
            for (int lanes = 7; lanes <= 14; lanes += 7)
                foreach (var k in new[] { Kind.KrGantry, Kind.JpGantry, Kind.KrLedGantry })
                {
                    string bad = CheckOne(k, lanes, false, null);
                    if (bad != null) return $"{k} {lanes}차로: {bad}";
                }
            // 옆 도로 차로 앞에서 멈춤 · 멀면 끝선 자리 그대로 · 겹치는 갈림길과 좁은 가운데 선은 무시
            if (SignTool.Between(6f, 8f, 8.9f, 0f) != 7f || SignTool.Between(6f, 20f, 8.9f, 0f) != 8.9f || SignTool.Between(6f, 5f, 8.9f, 0f) != 8.9f || SignTool.Between(-0.2f, 0.2f, 8.9f, 1f) != 8.9f) return "문형 기둥 자리";
            // 인도가 있으면 연석까지, 없으면 갓길 끝까지(길 폭이 아주 넓게 잡힌 에셋은 차로에서 3.5m 까지)
            if (SignTool.Edge(8f, 2f, 5f, false) != 6f || SignTool.Edge(8f, 2f, 6f, true) != 8f || SignTool.Edge(20f, 2f, 6f, true) != 18f || SignTool.Edge(30f, 25f, 6f, true) != 9.5f || SignTool.Edge(8f, 3f, 7f, false) != 7f) return "길 끝선";
            // 맞닿은 합류 차로까지 한 길 · 떨어진 길 · 안쪽에 겹친 길 · 너무 먼 끝은 뺌
            if (!SignTool.Joins(8f, 8.5f, 12f) || !SignTool.Joins(8f, 2f, 11f) || SignTool.Joins(8f, 9.5f, 13f) || SignTool.Joins(8f, -8f, 8f) || SignTool.Joins(8f, 8f, 24f)) return "맞닿은 길";
            // 앞으로 갈수록 벌어지는 옆선, 어느 끝에서 시작하든 같음 · 못 미치면 가까운 끝
            var wing = new ColossalFramework.Math.Bezier3(new Vector3(8f, 0f, 0f), new Vector3(9f, 0f, 10f), new Vector3(10f, 0f, 20f), new Vector3(11f, 0f, 30f));
            foreach (var c in new[] { wing, wing.Invert() })
                if (Mathf.Abs(SignTool.Cross(c, Vector3.forward * 15f, Vector3.forward, Vector3.right) - 9.5f) > 0.02f || Mathf.Abs(SignTool.Cross(c, Vector3.back * 5f, Vector3.forward, Vector3.right) - 8f) > 0.02f) return "길 옆선";
            // 회전판: 남쪽을 잡고 서쪽으로 = 오른쪽으로 90도 · 한 바퀴를 넘으면 반대쪽으로 · 옮긴 자리는 Sign.Spot 의 거꾸로, 멀면 60m 까지
            if (Editor.Turned(0f, Vector3.back, Vector3.left) != 90f || Editor.Turned(170f, Vector3.back, Vector3.left) != -100f || Editor.Turned(-3f, Vector3.right, Vector3.right * 9f) != -3f) return "회전판 " + Editor.Turned(0f, Vector3.back, Vector3.left);
            var drag = new Sign { At = new Vector3(100f, 5f, -40f), Yaw = 30f, Shift = new Vector3(-2.5f, 0.7f, 6.1f) };
            if ((Editor.Moved(drag.At, drag.Yaw, drag.Spot, 0.7f) - drag.Shift).magnitude > 0.001f || Editor.Moved(drag.At, 0f, drag.At + Vector3.right * 90f, 0f).x != 60f) return "끌어 옮긴 자리";
            string way = CheckRoute();
            if (way != null) return "거리: " + way;
            var arrow = Sign.New(Kind.KrAhead, true);
            arrow.Link[0] = 9;
            Sign fork = arrow.Reshaped(), back = fork.Reshaped();
            if (!Faces.Korean(fork.Kind) || fork.Text[8] != "새솔" || fork.Text[11] != "새솔분기점" || fork.Text[3] != "" || fork.Link[6] != 9 || back.Kind != Kind.KrAhead || back.Link[0] != 9 || back.Text[3] != "Saesol" || back.Text[6] != "7" || back.Text.Length != arrow.Text.Length) return "출구 예고 모양 바꾸기";
            var stand = Sign.New(Kind.KrGantry, true);
            string was = string.Join("|", stand.Text);
            stand.Ahead = true;
            stand.Restand(Kind.KrTwin);
            if (stand.Text.Length != Faces.Defs(Kind.KrTwin).Length || stand.Link.Length != stand.Text.Length || stand.Ahead || !string.Join("|", stand.Text).StartsWith(was)) return "기둥 바꾸기";
            // 기둥 양쪽에만 있는 글은 문형으로 바꿔 저장해도 남음
            stand.Text[13] = "강변";
            stand.Restand(Kind.KrGantry);
            var kept = SignSave.Unpack(SignSave.Pack(new[] { stand }, new List<byte[]>()), new List<byte[]>())[0];
            if (kept.Kind != Kind.KrGantry || string.Join("|", kept.Text) != string.Join("|", stand.Text) || kept.Link.Length != kept.Text.Length) return "안 보이는 칸의 저장";
            for (int i = 0; i < Faces.Defs(Kind.KrGantry).Length; i++)
                if (Faces.Defs(Kind.KrGantry)[i].Type != Faces.Defs(Kind.KrTwin)[i].Type) return "기둥 양쪽의 칸 " + i;
            // 모두 자동 채우기 되돌리기: 글은 채우기 전으로, 그 사이 바꾼 모양은 그대로 · 글을 고쳤으면 두기
            Sign blank = Sign.New(Kind.KrGuide), taken = blank.Copy();
            taken.Text[0] = "새솔";
            var filled = taken.Copy();
            taken.Blue = true;
            if (!taken.Unfill(blank, filled) || taken.Text[0] != "" || !taken.Blue) return "자동 채우기 되돌리기";
            taken = blank.Copy();
            taken.Text[0] = "손으로";
            if (taken.Unfill(blank, filled) || taken.Text[0] != "손으로") return "고친 글을 되돌림";
            // 글은 그대로인데 목적지를 새로 찍은 것도 둠 · 거리만 달라진 것은 되돌림
            Sign bare = Sign.New(Kind.KrMiles), done = bare.Copy();
            done.To[0] = new Dest { Set = true, At = Vector3.one };
            filled = done.Copy();
            taken = done.Copy();
            taken.To[0].At = Vector3.up;
            if (taken.Unfill(bare, filled) || !taken.To[0].Set) return "새로 찍은 목적지를 되돌림";
            done.To[0].Distance = 900;
            if (!done.Unfill(bare, filled) || done.To[0].Set) return "거리를 잰 뒤 되돌리기";
            // 일본 거리표에 번호만 적어 둔 줄은 빈 줄이 아님
            var row = Sign.New(Kind.JpMiles);
            row.Auto = 0;
            row.Text[0] = "E6";
            if ((Roads.Numbers.Empty(row) >> 3 & 1) != 0 || (Roads.Numbers.Empty(row) >> 9 & 1) == 0) return "번호만 적은 줄";
            // 한국 문형은 번호만 적어도 그 판이 보임
            var number = Sign.New(Kind.KrGantry);
            number.Lanes = 2;
            number.LaneL = number.PostL = -3.6f;
            number.LaneR = number.PostR = 3.6f;
            int none = Arrange(number).Length;
            number.Text[1] = number.Text[7] = "e";
            number.Text[2] = "60";
            number.Text[8] = "15";
            if (none != 1 || Arrange(number).Length != 2) return "번호만 적은 한국 문형 " + none + " " + Arrange(number).Length;
            string cut = CheckOff();
            if (cut != null) return "켜고 끄기: " + cut;
            string sub = CheckSub();
            if (sub != null) return "보조판: " + sub;
            string list = CheckList();
            if (list != null) return "목록: " + list;
            // 문형에서 길게 적은 일본 전광판 문구를 기둥으로 옮겨도 글 칸이 자르지 않음
            var led = Sign.New(Kind.JpLedGantry);
            led.Text[0] = "この先工事中速度落とせ注意";
            if (Leds.Cut(led) || Leds.Limit(led.Kind, "") != 14) return "문형 전광판 문구";
            led.Kind = Kind.JpLedPost;
            if (!Leds.Cut(led) || Leds.Limit(led.Kind, led.Text[0]) != led.Text[0].Length || Leds.Limit(led.Kind, "") != 7) return "기둥 전광판 문구";
            string read = Reading.SelfCheck();
            if (read != null) return "이름 바꾸기: " + read;
            for (var k = Kind.KrGuide; k <= Faces.Last; k++)
            {
                if (!Faces.Placed(k)) continue;
                // 새로 놓는 판은 빈 칸으로 시작해도 모양이 있음
                var empty = Sign.New(k);
                empty.Lanes = 2;
                empty.LaneL = -3.6f;
                empty.LaneR = 3.6f;
                empty.PostL = -5f;
                empty.PostR = 5f;
                empty.Room = 6f;
                for (int i = 0; i < empty.Text.Length; i++)
                    if (empty.Text[i].Length > 0 && Faces.Defs(k)[i].Type is not (Field.Turn or Field.Shop or Field.Mark)) return "처음부터 글이 있음 " + k;
                foreach (var p in Arrange(empty))
                    if (!(p.Width >= 0.5f && p.Plate.Tall(p.Width) > 0.2f)) return "빈 판 " + k;
                // 판에 바로 적기: 적을 수 있는 칸마다 글자 끝 자리가 글자 수 + 1 개, 왼쪽부터
                string plain = Editor.PlateCheck(empty);
                if (plain != null) return "판에 바로 적기 " + k + " " + plain;
                if (Arrange(empty).Length == 0 || !Faces.Gantry(k) && !Faces.Led(k) && Mast(empty, float.MaxValue).Length == 0) return "빈 판이 없음 " + k;
            }
            string line = Roads.Check.Run();
            if (line != null) return "노선: " + line;
            string flow = Traffic.Check.Run();
            if (flow != null) return "교통: " + flow;
            string fix = Fixtures.Check.Run(dump);
            if (fix != null) return "시설물: " + fix;
            string mark = Markings.Check.Run();
            if (mark != null) return "노면 표시: " + mark;
            var post = new Sign { Kind = Kind.JpPost, Text = new[] { "12" } };
            foreach (bool rough in new[] { false, true })
                if (Frame(post, Arrange(post), rough).T.Count == 0) return "거리 표지";
            // 반쯤 비치는 흰 점 · 꽉 찬 색 · 빈 자리
            Color32 half = Seen(0x808080, 0xFFFFFF), full = Seen(0x0A47A3, 0x0A47A3);
            if (half.a != 128 || half.r != 255 || full.a != 255 || full.b != 0xA3 || Seen(0, 0xFFFFFF).a != 0) return "비치는 그림";
            return SignTool.Round(44f) == 40 && SignTool.Round(310f) == 300 && SignTool.Round(1240f) == 1200 && SignTool.Round(2f) == 10 ? null : "거리 어림";
        }

        /// <summary>끈 것만 판에서 빠지고 글은 남음 · 저장하고 읽어도 그대로 · 예전 저장은 모두 켬 · 모두 꺼도 판이 있음.</summary>
        static string CheckOff()
        {
            for (var k = Kind.KrGuide; k <= Faces.Last; k++)
            {
                if (!Faces.Placed(k)) continue;
                var s = Sign.New(k, true);
                s.Lanes = 2;
                s.LaneL = -3.6f;
                s.LaneR = 3.6f;
                s.PostL = -5f;
                s.PostR = 5f;
                s.Room = 6f;
                s.Distance = 300;
                string was = string.Join("|", s.Text);
                var parts = Faces.Parts(k);
                for (int i = 0; i <= 8; i++)
                {
                    s.Off = i == 8 ? parts : (Piece)(1 << i) & parts;
                    if (i < 8 && s.Off == 0) continue;
                    var t = Reading.Shown(s);
                    for (int n = 0; n < t.Length; n++)
                        if (s.Hides(n) ? t[n].Length > 0 : s.Text[n].Length > 0 && t[n].Length == 0) return k + " " + s.Off + " 칸 " + n;
                    if (string.Join("|", s.Text) != was) return k + " 글이 바뀜";
                    if ((s.Off & Piece.Far) != 0 != (s.Shown.Length == 0)) return k + " 거리";
                    foreach (var p in Arrange(s))
                    {
                        if (!(p.Width >= 0.5f && p.Plate.Tall(p.Width) > 0.2f)) return k + " 판 크기";
                        // 실제로 그린 판에도 끈 칸이 없음
                        var a = Paint(p.Plate, Faces.Korean(k), 64);
                        foreach (int n in a.Spots.Keys)
                            if (s.Hides(n)) return k + " " + s.Off + " 끈 칸을 그림 " + n;
                        a.Done();
                    }
                    using var ms = new MemoryStream();
                    s.Write(new BinaryWriter(ms));
                    var data = ms.ToArray();
                    if (Sign.Read(new BinaryReader(new MemoryStream(data))).Off != s.Off) return k + " 저장";
                    System.Array.Resize(ref data, data.Length - 2);
                    if (Sign.Read(new BinaryReader(new MemoryStream(data))).Off != 0) return k + " 예전 저장";
                }
            }
            // 노선 표시를 끄면 그 위의 방위도 빠지고, 로마자를 끄면 노선 이름의 로마자도 빠짐
            var gate = Sign.New(Kind.KrGantry, true);
            gate.Off = Piece.Route;
            if (!gate.Hides(0) || !gate.Hides(8) || !gate.Hides(11) || gate.Hides(3)) return "한국 노선 표시";
            var gore = Sign.New(Kind.JpGantry, true);
            gore.Off = Piece.Roman;
            if (gore.Hides(0) || gore.Hides(1) || !gore.Hides(2) || !gore.Hides(14)) return "일본 로마자";
            // 세트에서 끈 것은 판마다 그 판에 있는 것만 받음
            var sets = new[] { Kind.JpExitSet, Kind.KrExitSet, Kind.JpGateSet, Kind.KrGateSet };
            var stands = new[]
            {
                new[] { Kind.JpGantry, Kind.JpAhead, Kind.JpMiles, Kind.JpExitPole }, new[] { Kind.KrOut, Kind.KrAhead },
                new[] { Kind.JpGuide, Kind.JpEnter, Kind.JpGantry }, new[] { Kind.KrGuide, Kind.KrEntry, Kind.KrGantry },
            };
            for (int n = 0; n < sets.Length; n++)
                for (int off = 0; off < 256; off++)
                {
                    var form = Sign.New(sets[n], true);
                    form.Off = (Piece)off & Faces.Parts(sets[n]);
                    if ((int)form.Off != off) continue;
                    foreach (var kind in stands[n])
                        for (int arm = -1; arm <= 1; arm++)
                            foreach (bool right in new[] { false, true })
                            {
                                var site = new Site { Sign = Sign.New(kind), Right = right, Arm = arm };
                                Bundle.Write(site, form);
                                var t = Reading.Shown(site.Sign);
                                for (int i = 0; i < t.Length; i++)
                                    if (site.Map[i] >= 0 && form.Text[site.Map[i]].Length > 0 && form.Hides(site.Map[i]) != (t[i].Length == 0)) return $"세트 {sets[n]} {form.Off} → {kind} 칸 {i}";
                            }
                }
            return null;
        }

        /// <summary>글 · 표지 바로 아래에 달리고 아래 높이는 그대로 · 저장 · 거리.</summary>
        static string CheckSub()
        {
            if (Faces.SubText(true, false, "100m") != "100m 앞부터" || Faces.SubText(true, true, "500m") != "여기부터 500m" || Faces.SubText(false, false, "100m") != "この先100m" || Faces.SubText(false, true, "50m") != "ここから50m") return "글";
            foreach (var m in NoticeArt.All)
            {
                var s = Sign.New(m.Japan ? Kind.JpNotice : Kind.KrNotice);
                s.Text[0] = m.Code;
                s.Distance = 300;
                var bare = Arrange(s);
                if (bare.Length != 1) return "없음인데 판이 둘";
                for (byte n = 1; n <= 2; n++)
                {
                    s.Sub = n;
                    s.Distance = 1200;
                    var all = Arrange(s);
                    if (all.Length != 2 || all[1].Y != bare[0].Y || Mathf.Abs(all[0].Y - all[1].Y - all[1].Plate.Tall(all[1].Width) - SubGap) > 0.001f || Mathf.Abs(all[1].Width - 0.6f) > 0.001f) return "자리 " + m.Code;
                    using var ms = new MemoryStream();
                    s.Goal = new Dest { Set = true, At = Vector3.one };
                    s.Write(new BinaryWriter(ms));
                    var data = ms.ToArray();
                    var back = Sign.Read(new BinaryReader(new MemoryStream(data)));
                    if (back.Sub != n || back.Distance != 1200 || !back.Goal.Set) return "저장";
                    System.Array.Resize(ref data, data.Length - 1);
                    back = Sign.Read(new BinaryReader(new MemoryStream(data)));
                    if (back.Sub != 0 || Arrange(back).Length != 1) return "예전 저장";
                    s.Distance = 0;
                    if (Arrange(s).Length != 1) return "거리를 모르는 판";
                    if (Editor.Ail(s, Editor.Ails(s, false)) != "찍은 자리까지 길이 끊겼어요" || Editor.Ails(s, true) != 0) return "끊긴 길";
                }
            }
            // 가까워도 적음 · 앞으로 옮기면 그만큼 줄어듦 · 지나쳐도 가장 작은 값 · 끊기면 0. 출구 예고의 100m 안은 전처럼 안 적음
            var at = Sign.New(Kind.KrNotice);
            at.Sub = 1;
            if (Route.Told(at, 52f) != 50 || Route.Told(at, 0f) != 0) return "찍은 곳까지";
            if (Route.Told(at, 82f, 30f) != 50 || Route.Told(at, 82f, -40f) != 100 || Route.Told(at, 12f, 30f) != 10 || Route.Told(Sign.New(Kind.KrAhead), 82f) != 0) return "옮긴 표지";
            at.Distance = 70;
            if (SignTool.Ahead(at, 0, Vector3.zero, true) != 70) return "손으로 정한 거리";
            foreach (int m in new[] { 10, 90, 100, 950, 1000, 4900 })
            {
                int up = m + Editor.Rung(m);
                if (up - Editor.Rung(up - 1) != m || SignTool.Round(up) != up) return "거리 한 칸 " + m;
            }
            return null;
        }

        /// <summary>찾기 · 종류 · 확인 필요의 까닭 · 모양만 가져오기.</summary>
        static string CheckList()
        {
            // 적은 글과 판에 보이는 글(일본어 · 로마자)에서 찾고, 고르는 칸의 열쇠 글은 안 찾음
            var jp = Sign.New(Kind.JpGuide);
            jp.Text[0] = "남산";
            jp.Text[3] = "E6";
            string hay = Editor.Hay(jp);
            if (!Editor.Hit(hay, "남산") || !Editor.Hit(hay, "e6") || !Editor.Hit(hay, Reading.Japanese("남산")) || Editor.Hit(hay, "북항")) return "찾을 글";
            jp.Text[2] = "qq";
            if (Editor.Hit(Editor.Hay(jp), "qq")) return "고르는 칸을 찾음";
            var mark = Sign.New(Kind.KrNotice);
            if (!Editor.Hit(Editor.Hay(mark), mark.Title) || Editor.Hit(Editor.Hay(mark), mark.Text[0])) return "주의 표지의 이름";
            var mile = Sign.New(Kind.KrMiles);
            if (Editor.Group(mile) != 1 || Editor.Group(mark) != 3 || Editor.Group(Sign.New(Kind.JpLedPost)) != 4 || Editor.Group(Sign.New(Kind.KrGantry)) != 2 || Editor.Group(Sign.New(Kind.JpEnter)) != 1 || Editor.Group(Sign.New(Kind.KrRoads)) != 1) return "종류";
            mile.Fast = true;
            if (Editor.Group(mile) != 2) return "고속도로 이정표";
            // 까닭: 못 찾은 길이 먼저 · 끊긴 줄은 다 잰 뒤에만 · 빈 칸은 저절로 채울 칸이면서 켜 둔 것만
            mile = Sign.New(Kind.KrMiles, true);
            for (int i = 0; i < mile.To.Length; i++) mile.To[i] = new Dest { Set = true, Distance = i == 1 ? 0 : 500 };
            if (Editor.Ail(mile, Editor.Ails(mile, false)) != "남산까지 길이 끊겼어요" || Editor.Ails(mile, true) != 0) return "끊긴 길 " + Editor.Ails(mile, false);
            mile.Text[3] = "";
            mile.Auto = 0;
            if (Editor.Ail(mile, Editor.Ails(mile, false)) != "목적지 2까지 길이 끊겼어요") return "이름 없는 목적지";
            mile.Astray = true;
            if (Editor.Ail(mile, Editor.Ails(mile, false)) != "서 있던 길을 못 찾아요") return "없어진 길";
            var guide = Sign.New(Kind.KrGuide);
            if (Editor.Ail(guide, Editor.Ails(guide, false)) != "노선 번호가 비어 있어요") return "빈 번호";
            guide.Off = Piece.Route;
            if (Editor.Ail(guide, Editor.Ails(guide, false)) != "지명이 비어 있어요") return "꺼 둔 번호";
            // 세 갈래 교차로: 없는 방향은 비어 있는 것이 맞음
            guide.Text[0] = "강변";
            if (Editor.Ails(guide, false) != 0) return "없는 방향";
            var ahead = Sign.New(Kind.JpAhead, true);
            ahead.Auto = Roads.Numbers.Slots(Kind.JpAhead);
            ahead.Text[8] = ahead.Text[9] = "";
            if (Editor.Ails(ahead, false) != 0) return "일본 분기점 예고의 없는 쪽 " + Editor.Ails(ahead, false);
            guide.Text[0] = "";
            guide.Auto = 0;
            if (Editor.Ails(guide, false) != 0) return "손으로 비운 칸";
            var road = Sign.New(Kind.JpStreet);
            if (Editor.Ail(road, Editor.Ails(road, false)) != "도로 이름이 비어 있어요") return "빈 도로 이름";
            // 모양만 가져오기: 글 · 이어진 노선 · 거리 · 자리 · 세트는 안 따라오고, 새 판을 고쳐도 원본은 그대로
            for (var k = Kind.KrGuide; k <= Faces.Last; k++)
            {
                if (!Faces.Placed(k)) continue;
                var s = Sign.New(k, true);
                var d = Faces.Defs(k);
                s.Blue = s.Etc = s.Ahead = true;
                s.Off = Faces.Parts(k);
                s.Show = 5;
                s.Period = 9;
                s.Set = s.Place = 3;
                if (Faces.Notice(k)) s.Sub = 2;
                s.Distance = 700;
                s.Auto = 0;
                s.Turn = 20f;
                s.At = s.Shift = Vector3.one;
                s.Goal = new Dest { Set = true };
                s.Link[0] = 4;
                for (int i = 0; i < s.To.Length; i++) s.To[i] = new Dest { Set = true, Distance = 900 };
                for (int i = 0; i < d.Length; i++)
                    if (d[i].Type is Field.Turn or Field.Shop or Field.Mark) s.Text[i] = "고름";
                string was = string.Join("|", s.Text), shot = Editor.ShotCheck(s) ?? Editor.ShotCheck(Sign.New(k, true)) ?? Editor.ShotCheck(Sign.New(k));
                if (shot != null) return k + " " + shot;
                var made = s.Alike();
                if (made.Kind != k || !made.Blue || !made.Etc || !made.Ahead || made.Off != s.Off || made.Show != 5 || made.Period != 9) return "모양이 다름 " + k;
                if (made.Set != 0 || made.Place != 0 || made.Distance != (s.Sub != 0 ? Sign.SubFirst : 0) || made.Sub != s.Sub || made.Goal.Set || made.Turn != 0f || made.Shift != Vector3.zero || made.At != Vector3.zero || made.Auto != Roads.Numbers.Slots(k) || made.Link[0] != 0) return "모양 말고도 따라옴 " + k;
                foreach (var t in made.To)
                    if (t.Set || t.Distance != 0) return "목적지가 따라옴 " + k;
                for (int i = 0; i < d.Length; i++)
                {
                    if (made.Text[i] != (d[i].Type is Field.Turn or Field.Shop or Field.Mark ? "고름" : "")) return "글이 따라옴 " + k + " " + i;
                    made.Text[i] = "새로";
                }
                if (string.Join("|", s.Text) != was) return "원본이 바뀜 " + k;
            }
            return null;
        }

        /// <summary>1 → 2 → 3 → 4 는 일방통행(100m 씩), 4 → 1 은 돌아오는 긴 길(500m), 2 ↔ 5 는 왕복(50m). 목적지는 3 → 4 의 가운데.</summary>
        static string CheckRoute()
        {
            var nodes = new NetNode[7];
            var segs = new NetSegment[7];
            var ways = new[] { 0, 1, 1, 1, 1, 3, 3 };
            void Seg(ushort id, ushort a, ushort b, float len)
            {
                segs[id].m_startNode = a;
                segs[id].m_endNode = b;
                segs[id].m_averageLength = len;
                nodes[a].AddSegment(id);
                nodes[b].AddSegment(id);
            }
            Seg(1, 1, 2, 100f);
            Seg(2, 2, 3, 100f);
            Seg(3, 3, 4, 100f);
            Seg(4, 4, 1, 500f);
            Seg(5, 2, 5, 50f);
            var r = new Route(nodes, segs, i => ways[i], 3, 0.5f);
            if (r.From(1, 0.5f, true) != -1f) return "덜 쟀는데 값이 나옴";
            for (int i = 0; i < 99 && !r.Done; i++) r.Step(1);
            if (r.From(1, 0.5f, true) != 200f) return "곧은 길 " + r.From(1, 0.5f, true);
            if (r.From(3, 0.25f, true) != 25f) return "같은 구간 앞 " + r.From(3, 0.25f, true);
            if (r.From(3, 0.75f, true) != 775f) return "지나친 뒤 한 바퀴 " + r.From(3, 0.75f, true);
            string Way(ushort seg, float at, bool toEnd) => string.Join(" ", r.Path(seg, at, toEnd).ConvertAll(s => s.Seg + (s.ToEnd ? "+" : "-")).ToArray());
            if (Way(3, 0.75f, true) != "3+ 4+ 1+ 2+ 3+" || Way(3, 0.25f, true) != "3+" || Way(5, 0.5f, false) != "5- 2+ 3+") return "지나는 구간 " + Way(3, 0.75f, true);
            string Cut(bool on, float from, float to)
            {
                Route.Part(on, from, to, out float a, out float b);
                return a + "~" + b;
            }
            if (Cut(true, 0.25f, -1f) != "0.25~1" || Cut(false, 0.25f, -1f) != "0~0.25" || Cut(true, -1f, 0.5f) != "0~0.5" || Cut(false, -1f, 0.5f) != "0.5~1" || Cut(true, 0.25f, 0.5f) != "0.25~0.5" || Cut(false, 0.75f, 0.5f) != "0.5~0.75") return "지나는 길 자르기";
            if (r.Best(5, 0.5f, 3, out bool end) != 175f || end || r.Best(3, 0.25f, 1, out end) != 25f || !end) return "가까운 쪽";
            if (r.From(5, 0.5f, false) != 175f) return "옆길에서 " + r.From(5, 0.5f, false);
            // 가까운 값은 다 재기 전에도 굳음 · 목적지를 바꿔 다시 재기
            float dead = r.From(5, 0.5f, true);
            r.Restart(2, 0.5f);
            r.Step(1);
            if (r.Done || r.From(1, 0.5f, true) != 100f) return "다시 재기 " + r.From(1, 0.5f, true);
            return dead == 0f ? null : "막다른 길 " + dead;
        }

        static string CheckOne(Kind k, int lanes, bool left, string dump)
        {
            float w = lanes * 3.6f, edge = w * 0.5f + 1f;
            var s = Sign.New(k, true);
            s.Turn = -25f;
            s.Shift = new Vector3(0.3f, 0.5f, -1.5f);
            s.Left = left;
            s.ExitLeft = left;
            s.Etc = Faces.Etc(k) && !Faces.Pole(k);
            s.Lanes = lanes;
            s.LaneL = -w * 0.5f;
            s.LaneR = w * 0.5f;
            s.PostL = -edge - 0.9f;
            s.PostR = edge + 0.9f;
            s.Room = Mathf.Max(1.8f, Mathf.Min(2, lanes) * 3.6f * 0.92f);
            s.Distance = left ? 0 : 300;
            for (int i = 0; i < s.To.Length; i++) s.To[i] = new Dest { Set = i != 1, At = new Vector3(i, 2f, -3f), Distance = 4200 * i };
            s.Yaw = 30f;
            s.Set = 4;
            s.Show = 5;
            s.Period = 7;
            s.Ahead = Faces.Gore(k);
            // 고가 받침: 문형은 양쪽, 양쪽 판은 두 다리에 걸침, 나머지는 길 쪽으로
            s.ShelfL = Faces.Gantry(k) || Faces.Twin(k) || !left ? 0.9f : 0f;
            s.ShelfR = Faces.Gantry(k) || Faces.Twin(k) || left ? 0.9f : 0f;
            s.Goal = new Dest { Set = true, At = new Vector3(7f, 8f, 9f) };
            var raw = new List<byte[]>();
            var back = SignSave.Unpack(SignSave.Pack(new[] { s, s }, raw), raw);
            if (raw.Count > 0 || back.Count != 2 || string.Join("|", back[1].Text) != string.Join("|", s.Text) || back[1].PostR != s.PostR || back[1].Left != left || back[1].ExitLeft != left || back[1].Etc != s.Etc || back[1].Lanes != lanes || back[1].Yaw != 30f || back[1].Set != 4 || back[1].Show != 5 || back[1].Period != 7 || back[1].Ahead != s.Ahead || back[1].ShelfL != s.ShelfL || back[1].ShelfR != s.ShelfR || back[1].Turn != s.Turn || back[1].Shift != s.Shift || back[1].Auto != s.Auto || !back[1].Goal.Equals(s.Goal) || back[1].To.Length != s.To.Length || s.To.Length > 0 && !back[1].To[2].Equals(s.To[2]) || Miles(back[1]) != Miles(s)) return "저장하고 읽은 것이 다름";
            s = back[0];
            var all = Arrange(s);
            if (all.Length == 0) return "판 없음";
            if (s.Etc && (all.Length != 2 || Mathf.Sign(all[1].X) == Mathf.Sign(all[0].X))) return "ETC 전용 판";
            if ((Faces.Pole(k) || k == Kind.KrFork) && (all.Length != 2 || all[1].Y < all[0].Y + all[0].Plate.Tall(all[0].Width) || all[1].Width > all[0].Width + 0.01f || Mathf.Sign(all[0].X) != (left ? 1f : -1f))) return "출구점 판과 이름판";
            if (Faces.Twin(k) && (all.Length != 3 || Mathf.Sign(all[0].X) != (left ? -1f : 1f) || Mathf.Sign(all[1].X) != Mathf.Sign(all[0].X) || Mathf.Sign(all[2].X) == Mathf.Sign(all[0].X) || all[2].Y != all[0].Y)) return "기둥 양쪽의 판";
            if (!Faces.Gantry(k) && !Faces.Led(k) && Mast(s, float.MaxValue).Length == 0) return "미리보기 판 없음";
            for (int i = 0; i < all.Length; i++)
            {
                var a = all[i];
                if (Faces.Gantry(k) && !Faces.Led(k) && lanes == 1 && all.Length < 3) return "한 차로에서 판이 빠짐";
                if (a.Width < (Faces.Small(k) ? 0.5f : 1f) || a.Width > 24f) return "판 폭 " + a.Width;
                if (Faces.Gantry(k) && (a.X - a.Width * 0.5f < s.PostL || a.X + a.Width * 0.5f > s.PostR)) return "판이 기둥 밖 " + i;
                if (!Faces.Gantry(k) && k != Kind.KrOut && !Faces.Small(k) && Mathf.Abs(a.X) < a.Width * 0.5f + 0.15f) return "판이 기둥에 닿음";
                for (int j = 0; j < i && !a.Plate.Glow; j++)
                {
                    var b = all[j];
                    if (Mathf.Abs(a.X - b.X) < (a.Width + b.Width) * 0.5f - 0.01f && a.Y < b.Y + b.Plate.Tall(b.Width) && b.Y < a.Y + a.Plate.Tall(a.Width)) return $"판 {j} · {i} 겹침";
                }
            }
            if (!Faces.Gantry(k))
            {
                // 길이 발치보다 1.2m 높으면 판도 그만큼 높이
                s.FootL = 1.2f;
                if (Mathf.Abs(Arrange(s)[0].Y - all[0].Y - 1.2f) > 0.001f) return "낮은 땅에서 판 높이";
                s.FootL = 0f;
            }
            // 판 가운데 · 기둥 발치를 보면 잡히고, 옆을 보면 안 잡힘
            s.Model = new SignModel { Panels = all };
            s.At = new Vector3(40f, 3f, -70f);
            // 옆 · 앞은 길 기준, 돌리기는 옮긴 자리에서
            var foot = s.At + new Vector3(0.3f * 0.8660254f - 1.5f * 0.5f, 0.5f, -1.5f * 0.8660254f - 0.3f * 0.5f);
            if ((s.Spot - foot).magnitude > 0.001f || s.Face != 5f) return "옮긴 자리 " + s.Spot;
            if (s.ShelfL > 0f && Mathf.Abs(s.Reach(false) - (Faces.Gantry(k) ? 0.6f : 1.2f)) > 0.001f || s.ShelfR > 0f && Mathf.Abs(s.Reach(true) - (Faces.Gantry(k) ? 1.2f : 0.6f)) > 0.001f) return "옮긴 뒤의 고가 받침";
            float co = Mathf.Cos(s.Face * Mathf.Deg2Rad), si = Mathf.Sin(s.Face * Mathf.Deg2Rad);
            Vector3 World(float x, float y, float z) => foot + new Vector3(x * co + z * si, y, z * co - x * si);
            var eye = World(3f, 25f, -40f);
            bool Sees(Vector3 at) => SignTool.Hit(s, eye, (at - eye).normalized) < 1000f;
            foreach (var p in all)
                if (!Sees(World(p.X, p.Y + p.Plate.Tall(p.Width) * 0.5f, p.Z))) return "판을 눌러도 안 잡힘";
            if (!Sees(World(Faces.Gantry(k) ? s.PostR : 0f, 0f, 0f)) || Sees(World(60f, 0f, 0f))) return "기둥 잡기";
            s.Model = null;
            for (int lod = 0; lod < 2; lod++)
            {
                var m = Frame(s, all, lod == 1);
                if (m.V.Count > 65000) return "꼭짓점 " + m.V.Count;
                for (int i = 0; i < m.T.Count; i += 3)
                {
                    Vector3 a = m.V[m.T[i]], n = Vector3.Cross(m.V[m.T[i + 1]] - a, m.V[m.T[i + 2]] - a);
                    if (n.magnitude > 1e-6f && Vector3.Dot(n, m.N[m.T[i]] + m.N[m.T[i + 1]] + m.N[m.T[i + 2]]) < 0f) return "뒤집힌 면 " + i;
                }
                if (dump == null) continue;
                var o = new StringBuilder();
                for (int i = 0; i < m.V.Count; i++) o.Append($"v {m.V[i].x} {m.V[i].y} {m.V[i].z} {m.U[i].x} {m.U[i].y}\n");
                for (int i = 0; i < m.T.Count; i += 3) o.Append("f ").Append(m.T[i]).Append(' ').Append(m.T[i + 1]).Append(' ').Append(m.T[i + 2]).Append('\n');
                foreach (var p in all) o.Append($"p {p.X} {p.Y} {p.Z} {p.Width} {p.Plate.Tall(p.Width)}\n");
                File.WriteAllText(Path.Combine(dump, $"{(int)k}-{lanes}-{(left ? "L" : "R")}-{lod}.txt"), o.ToString());
            }
            return null;
        }
    }
}
