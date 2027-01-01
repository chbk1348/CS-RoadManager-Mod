using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Markings;
using UnityEngine;
using Ux = CSModernUX.CSModernDesign;

namespace RoadManager.Signs
{
    /// <summary>노면 표시 화면: 교차로를 눌러 횡단보도 · 정지선을 바로 그리거나, 도시의 모든 적격 교차로에 한 번에 자동 마킹.</summary>
    internal static partial class Editor
    {
        const string IcMarking = "M4 6h16M4 10h2M9 10h2M14 10h2M19 10h1M4 14h2M9 14h2M14 14h2M19 14h1M4 18h16";

        static readonly Marking markDraft = new() { Japan = true };
        static Marking markPick;
        static ushort markHover;
        static int markHoverArm = -1;
        static List<Arm> markArms = new();

        internal static bool OnMarking => Open && pane == Pane.Marking;

        static void LeaveMarking()
        {
            markPick = null;
            markHover = 0;
            markHoverArm = -1;
            markArms.Clear();
        }

        internal static void AimMarking(Vector3 hit, bool click)
        {
            markHover = Paint.NearestNode(hit);
            if (!click) return;
            if (markHover == 0)
            {
                Toast.Show("보도가 있는 3갈래 이상 교차로를 누르세요", ToastKind.Info);
                return;
            }
            var existing = MarkingSave.Find(markHover);
            if (existing != null)
            {
                SelectMarking(existing);
                return;
            }
            var nd = Singleton<NetManager>.instance.m_nodes.m_buffer[markHover];
            var made = new Marking
            {
                Node = markHover,
                At = nd.m_position,
                Crosswalk = markDraft.Crosswalk,
                StopLine = markDraft.StopLine,
                Japan = japan,
                ArmMask = 0xFF,
            };
            MarkingSave.All = new List<Marking>(MarkingSave.All) { made }.ToArray();
            SelectMarking(made);
            Toast.Show("교차로에 노면 표시를 추가했어요", ToastKind.Success, "되돌리기", null, () => TakeMarking(made));
        }

        static void SelectMarking(Marking m)
        {
            markPick = m;
            markHoverArm = -1;
            markArms = m != null ? Paint.Arms(m.Node) : new List<Arm>();
        }

        static bool MarkingBack()
        {
            if (!OnMarking || markPick == null) return false;
            SelectMarking(null);
            return true;
        }

        static int TakeMarking(Marking m)
        {
            var all = new List<Marking>(MarkingSave.All);
            int at = all.IndexOf(m);
            all.Remove(m);
            MarkingSave.All = all.ToArray();
            Paint.Free(m);
            if (markPick == m) SelectMarking(null);
            return at;
        }

        static void RemoveMarking(Marking m)
        {
            int at = TakeMarking(m);
            Toast.Show("교차로 노면 표시를 지웠어요", ToastKind.Info, "되돌리기", null, () =>
            {
                var back = new List<Marking>(MarkingSave.All);
                back.Insert(Mathf.Clamp(at, 0, back.Count), m);
                MarkingSave.All = back.ToArray();
            });
        }

        static void MarkAllJunctions()
        {
            var before = MarkingSave.All;
            var have = new HashSet<ushort>();
            foreach (var m in before) have.Add(m.Node);
            var list = new List<Marking>(before);
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            int added = 0;
            foreach (ushort n in Paint.AllCandidates())
            {
                if (!have.Add(n)) continue;
                list.Add(new Marking
                {
                    Node = n,
                    At = nodes[n].m_position,
                    Crosswalk = markDraft.Crosswalk,
                    StopLine = markDraft.StopLine,
                    Japan = japan,
                    ArmMask = 0xFF,
                });
                added++;
            }
            if (added == 0)
            {
                Toast.Show("새로 추가할 교차로가 없어요", ToastKind.Info);
                return;
            }
            MarkingSave.All = list.ToArray();
            Toast.Show($"교차로 {added}곳에 자동 마킹했어요", ToastKind.Success, "되돌리기", null, () =>
            {
                for (int i = before.Length; i < list.Count; i++) Paint.Free(list[i]);
                MarkingSave.All = before;
                if (markPick != null && MarkingSave.Find(markPick.Node) == null) SelectMarking(null);
            });
        }

        static void ClearAllMarkings()
        {
            var before = MarkingSave.All;
            if (before.Length == 0) return;
            foreach (var m in before) Paint.Free(m);
            MarkingSave.All = new Marking[0];
            SelectMarking(null);
            Toast.Show($"노면 표시 {before.Length}곳을 모두 지웠어요", ToastKind.Info, "되돌리기", null, () => MarkingSave.All = before);
        }

        // ---------------- 지도

        internal static void MarkingOverlay(RenderManager.CameraInfo cam)
        {
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            if (markPick != null)
            {
                CSModernUX.Marks.Ring(cam, Pal.MapArea, markPick.At, CSModernUX.Marks.Tier.L);
                if (markHoverArm >= 0 && markHoverArm < markArms.Count)
                    CSModernUX.Marks.Disc(cam, Pal.MapHandle, markArms[markHoverArm].EdgeMid, CSModernUX.Marks.Tier.M);
            }
            if (markHover != 0 && (markPick == null || markHover != markPick.Node))
            {
                bool has = MarkingSave.Find(markHover) != null;
                CSModernUX.Marks.Ring(cam, has ? Pal.MapHandle : Pal.MapArea, nodes[markHover].m_position, CSModernUX.Marks.Tier.L);
            }
        }

        static void MarkingLabel()
        {
            if (!Draw.Repaint || markHover == 0) return;
            var pos = Singleton<NetManager>.instance.m_nodes.m_buffer[markHover].m_position;
            bool has = MarkingSave.Find(markHover) != null;
            MapLabel.Put(Camera.main, pos, has ? "마킹 고치기" : "횡단보도 · 정지선 추가", null, has ? MapLabel.State.Hot : MapLabel.State.Plain);
        }

        // ---------------- 판

        static void MarkingBody(float w)
        {
            var m = markPick ?? markDraft;
            bool picked = markPick != null, jp = picked ? m.Japan : japan;
            Note(w, picked ? "고치면 교차로의 횡단보도와 정지선이 바로 바뀌어요." : "보도가 있는 교차로를 누르면 횡단보도와 정지선을 그려요.");
            Segmented.In(new Rect(Pad, fy, w, FieldH), Countries, jp ? 1 : 0, out int c, true);
            if (c >= 0 && c == 1 != jp)
            {
                if (picked) { m.Japan = c == 1; Paint.Free(m); }
                else japan = c == 1;
            }
            fy += FieldH + Ux.Step12;
            if (SwitchRow(w, "횡단보도", m.Crosswalk))
            {
                m.Crosswalk = !m.Crosswalk;
                if (picked) Paint.Free(m);
            }
            if (SwitchRow(w, "정지선 (진입 차로)", m.StopLine))
            {
                m.StopLine = !m.StopLine;
                if (picked) Paint.Free(m);
            }
            Line(w);
            if (picked)
            {
                markHoverArm = -1;
                if (markArms.Count > 0)
                {
                    Small(w, "진입로별 마킹");
                    for (int i = 0; i < markArms.Count; i++)
                    {
                        var arm = markArms[i];
                        bool on = (m.ArmMask & (1 << arm.Slot)) != 0;
                        var row = new Rect(Pad, fy, w, Ux.BtnSmallH);
                        if (Draw.Hover(row)) markHoverArm = i;
                        if (SwitchRow(w, arm.Name, on))
                        {
                            m.ArmMask ^= (byte)(1 << arm.Slot);
                            Paint.Free(m);
                        }
                    }
                    Line(w);
                }
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "이 교차로 지우기", Tone.Danger, default, default, IcDel)) RemoveMarking(m);
                fy += Ux.BtnH;
                return;
            }
            Measured(w, "적용된 교차로", MarkingSave.All.Length + "곳");
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "모든 교차로 자동 마킹", Tone.Primary, default, default)) MarkAllJunctions();
            fy += Ux.BtnH + Ux.Step8;
            if (MarkingSave.All.Length > 0)
            {
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "모두 지우기", Tone.Danger, default, default, IcDel)) ClearAllMarkings();
                fy += Ux.BtnH + Ux.Step8;
            }
            Small(w, "보도가 있는 3갈래 이상 일반 도로 교차로에 자동 적용해요. 이미 마킹된 교차로를 누르면 진입로별로 켜고 끌 수 있어요.");
        }
    }
}
