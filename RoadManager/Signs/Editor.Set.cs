using System.Collections.Generic;
using CSModernUX;
using RoadManager.Roads;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>한 벌 세우기 화면(같은 캔버스의 '분기점 한 벌' · '입구 한 벌'): 한 곳을 누르면 판마다 자리를 잡아 길 위에 미리 보이고, 한 번에 세움.</summary>
    internal static partial class Editor
    {
        const string IcSet = "M7 21V11M7 11V3M7 11C7 8 9 7 12 7h7M16 4l3 3-3 3M4 6l3-3 3 3";

        static readonly string[] SetKinds = { "분기점 · 나들목", "고속도로 입구" };
        static readonly Site[] noSites = new Site[0];

        /// <summary>한 벌에 넣을 글: 분기점(한국 · 일본) · 입구(한국 · 일본).</summary>
        static readonly Sign[] forms = new Sign[4];
        static readonly bool[,] off = new bool[4, 6];
        static bool gate, setAimed;
        static Site[] sites = noSites;
        static ushort setSeg;
        static Vector3 setAt, setSpot;
        static string setWhy;

        internal static bool OnSet => Open && pane == Pane.Set;

        static int FormAt => (gate ? 2 : 0) + (japan ? 1 : 0);

        static Sign SetForm => forms[FormAt] ??= Sign.New(gate ? japan ? Kind.JpGateSet : Kind.KrGateSet : japan ? Kind.JpExitSet : Kind.KrExitSet);

        /// <summary>길 위에 미리 보일 판들.</summary>
        internal static bool Ghost(int i, out Sign s)
        {
            s = OnSet && i < sites.Length && !off[FormAt, sites[i].No] ? sites[i].Sign : null;
            return OnSet && i < sites.Length;
        }

        static void LeaveSet()
        {
            foreach (var s in sites)
                if (s.Sign != null) World.Free(s.Sign);
            sites = noSites;
            setAimed = false;
        }

        /// <summary>도구에서 프레임마다: 커서 밑의 길.</summary>
        internal static void AimSet(ushort seg, Vector3 hit, bool click)
        {
            setAimed = seg != 0;
            setWhy = seg == 0 ? "길에서 멀어요" : Bundle.Find(gate, seg, hit, out setSpot);
            if (!click) return;
            if (setWhy != null)
            {
                Toast.Show(setWhy, ToastKind.Info);
                return;
            }
            setSeg = seg;
            setAt = hit;
            Arrange();
        }

        static void Arrange()
        {
            LeaveSet();
            Numbers.Fill(SetForm, gate, setSeg, setAt);
            sites = Bundle.Plan(gate, japan, SetForm, setSeg, setAt, tool);
        }

        /// <summary>글을 고친 뒤: 미리 보이는 판에 다시 적음.</summary>
        static void Rewrite()
        {
            foreach (var s in sites)
            {
                if (s.Sign == null) continue;
                Bundle.Write(s, SetForm);
                World.Free(s.Sign);
            }
        }

        static void StandAll()
        {
            var all = new List<Sign>(SignSave.All);
            int id = 1, n = 0;
            foreach (var s in all) id = Mathf.Max(id, s.Set + 1);
            foreach (var s in sites)
            {
                if (s.Sign == null) continue;
                if (off[FormAt, s.No]) { World.Free(s.Sign); continue; }
                // 글을 막 고쳤어도 마지막 글로
                Bundle.Write(s, SetForm);
                World.Free(s.Sign);
                s.Sign.Set = id;
                all.Add(s.Sign);
                Route.Again(s.Sign);
                n++;
            }
            sites = noSites;
            SignSave.All = all.ToArray();
            Toast.Show($"안내판 {n}개를 세웠어요", ToastKind.Success, "되돌리기", null, () => TakeSet(id));
        }

        /// <summary>한 벌을 모두 빼고, 뺀 것을 돌려줌.</summary>
        static List<Sign> TakeSet(int id)
        {
            var all = new List<Sign>(SignSave.All);
            var gone = all.FindAll(s => s.Set == id);
            all.RemoveAll(s => s.Set == id);
            SignSave.All = all.ToArray();
            foreach (var s in gone) World.Free(s);
            if (Picked != null && Picked.Set == id)
            {
                EndMove();
                Picked = null;
                tool.Row = -1;
            }
            return gone;
        }

        static void RemoveSet(int id)
        {
            var gone = TakeSet(id);
            Toast.Show($"안내판 {gone.Count}개를 지웠어요", ToastKind.Info, "되돌리기", null, () =>
            {
                var back = new List<Sign>(SignSave.All);
                back.AddRange(gone);
                SignSave.All = back.ToArray();
            });
        }

        static int SetCount(int id)
        {
            int n = 0;
            foreach (var s in SignSave.All)
                if (s.Set == id) n++;
            return n;
        }

        // ---------------- 지도

        internal static void SetOverlay(RenderManager.CameraInfo cam)
        {
            if (setAimed && setWhy == null) CSModernUX.Marks.Ring(cam, Pal.MapArea, setSpot, CSModernUX.Marks.Tier.L);
        }

        static void SetLabels()
        {
            var cam = Camera.main;
            if (!Draw.Repaint || cam == null) return;
            foreach (var s in sites)
            {
                if (s.Sign == null || off[FormAt, s.No]) continue;
                var p = cam.WorldToScreenPoint(s.Sign.At);
                if (p.z > 0f) Number(new Vector2(p.x, Screen.height - p.y) / Draw.S, Ux.Step12, s.No);
            }
        }

        // ---------------- 판

        static void SetBody(float w)
        {
            Note(w, gate ? "고속도로로 들어가는 길을 누르면 자리를 잡아요." : "갈라지는 곳을 누르면 적힌 거리만큼 앞에 서요.");
            Segmented.In(new Rect(Pad, fy, w, FieldH), Countries, japan ? 1 : 0, out int c, true);
            if (c >= 0 && c == 1 != japan) Switched(() => japan = c == 1);
            fy += FieldH + Ux.Step16;
            Segmented.In(new Rect(Pad, fy, w, FieldH), SetKinds, gate ? 1 : 0, out int g, true);
            if (g >= 0 && g == 1 != gate)
            {
                LeaveSet();
                gate = g == 1;
                GUIUtility.keyboardControl = 0;
            }
            fy += FieldH + Ux.Step16;
            Rows(SetForm, w);
            if (japan) Small(w, InJapanese);
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "자동 채우기", Tone.Neutral, default, default))
            {
                GUIUtility.keyboardControl = 0;
                Numbers.Again(SetForm);
                if (sites.Length > 0) Arrange();
                else Toast.Show("지도에서 자리를 누르면 채워져요", ToastKind.Info);
            }
            fy += Ux.BtnH + Gap;
            Line(w);
            Title(w, "세울 곳");
            int n = 0;
            if (sites.Length == 0) Small(w, gate ? "지도에서 일반도로와 고속도로를 잇는 연결로를 누르세요." : "지도에서 고속도로가 갈라지는 곳을 누르세요.");
            foreach (var s in sites)
            {
                var r = new Rect(Pad, fy, w, FieldH);
                fy += FieldH + Ux.Step4;
                bool can = s.Sign != null, on = can && !off[FormAt, s.No];
                if (on) n++;
                if (Draw.Repaint)
                {
                    Draw.TextFit(new Rect(r.x, r.y, w * 0.5f, r.height), s.No + " " + s.Name, Ux.FontBody, can ? Pal.InkTxt : Pal.InkSub);
                    Draw.TextFit(new Rect(r.x + w * 0.4f, r.y, w * 0.6f - Ux.SwitchW - Ux.Step12, r.height), can ? s.Where : s.Why, Ux.FontBody, Pal.InkSub, false, TextAnchor.MiddleRight);
                }
                if (Switch.In(Switch.At(r), on, can)) off[FormAt, s.No] = on;
            }
            fy += Gap;
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), n > 0 ? n + "곳에 세우기" : "세우기", Tone.Primary, default, default, enabled: n > 0)) StandAll();
            fy += Ux.BtnH;
        }

        /// <summary>나라를 바꾸면 같은 자리에 다시 잡음.</summary>
        static void Switched(System.Action change)
        {
            bool had = sites.Length > 0;
            LeaveSet();
            change();
            GUIUtility.keyboardControl = 0;
            if (had) Arrange();
        }
    }
}
