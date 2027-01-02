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
        static Marking[] countedMarks;
        static float countedAt, armsAt;
        static string activeMarks, lostMarks;

        internal static bool OnMarking => Open && pane == Pane.Marking;

        static void LeaveMarking()
        {
            markPick = null;
            markHover = 0;
            markHoverArm = -1;
            markArms.Clear();
            countedMarks = null;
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
            var made = NewMarking(markHover);
            AddMarkings([made], "교차로에 노면 표시를 추가했어요");
            SelectMarking(made);
        }

        static Marking NewMarking(ushort node) => new()
        {
            Node = node,
            At = Singleton<NetManager>.instance.m_nodes.m_buffer[node].m_position,
            Crosswalk = markDraft.Crosswalk,
            StopLine = markDraft.StopLine,
            Japan = japan,
        };

        static void SelectMarking(Marking m)
        {
            markPick = m;
            markHoverArm = -1;
            armsAt = Time.realtimeSinceStartup;
            markArms = m != null ? Paint.Arms(m.Node) : new List<Arm>();
        }

        static bool MarkingBack()
        {
            if (!OnMarking || markPick == null) return false;
            SelectMarking(null);
            return true;
        }

        static void ApplyMarkings(Marking[] remove, Marking[] add)
        {
            MarkingSave.All = MarkingSave.Merge(MarkingSave.All, remove, add);
            foreach (var m in remove)
            {
                Paint.Free(m);
                if (markPick == m) SelectMarking(null);
            }
        }

        static void AddMarkings(Marking[] added, string message)
        {
            var replaced = MarkingSave.Replaced(MarkingSave.All, added);
            ApplyMarkings(replaced, added);
            Toast.Show(message, ToastKind.Success, "되돌리기", null, () => ApplyMarkings(added, replaced));
        }

        static void RemoveMarkings(Marking[] removed, string message)
        {
            if (removed.Length == 0) return;
            ApplyMarkings(removed, []);
            Toast.Show(message, ToastKind.Info, "되돌리기", null, () => ApplyMarkings([], removed));
        }

        static void MarkAllJunctions()
        {
            var have = new HashSet<ushort>();
            foreach (var m in MarkingSave.All)
                if (Paint.Alive(m)) have.Add(m.Node);
            var added = new List<Marking>();
            foreach (ushort n in Paint.AllCandidates())
                if (have.Add(n)) added.Add(NewMarking(n));
            if (added.Count == 0)
            {
                Toast.Show("새로 추가할 교차로가 없어요", ToastKind.Info);
                return;
            }
            AddMarkings(added.ToArray(), $"교차로 {added.Count}곳에 자동 마킹했어요");
        }

        static void CountMarkings()
        {
            countedMarks = MarkingSave.All;
            countedAt = Time.realtimeSinceStartup;
            int lost = 0;
            foreach (var m in countedMarks)
                if (!Paint.Alive(m)) lost++;
            activeMarks = (countedMarks.Length - lost) + "곳";
            lostMarks = lost > 0 ? lost + "곳" : null;
        }

        static void CleanMarkings()
        {
            var lost = new List<Marking>();
            foreach (var m in MarkingSave.All)
                if (!Paint.Alive(m)) lost.Add(m);
            RemoveMarkings(lost.ToArray(), $"교차로가 사라진 노면 표시 {lost.Count}곳을 정리했어요");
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
                if (Draw.Repaint && Time.realtimeSinceStartup - armsAt >= 1f) SelectMarking(m); // 고르는 사이 길이 바뀌었을 수 있음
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
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "이 교차로 지우기", Tone.Danger, default, default, IcDel))
                    RemoveMarkings([m], "교차로 노면 표시를 지웠어요");
                fy += Ux.BtnH;
                return;
            }
            if (countedMarks != MarkingSave.All || Time.realtimeSinceStartup - countedAt >= 1f) CountMarkings();
            Measured(w, "적용된 교차로", activeMarks);
            if (lostMarks != null)
            {
                Measured(w, "교차로가 사라진 노면 표시", lostMarks);
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "사라진 교차로 표시 정리", Tone.Danger, default, default, IcDel)) CleanMarkings();
                fy += Ux.BtnH + Ux.Step8;
            }
            if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "모든 교차로 자동 마킹", Tone.Primary, default, default)) MarkAllJunctions();
            fy += Ux.BtnH + Ux.Step8;
            if (MarkingSave.All.Length > 0)
            {
                if (Button.Paint(new Rect(Pad, fy, w, Ux.BtnH), "모두 지우기", Tone.Danger, default, default, IcDel))
                    RemoveMarkings(MarkingSave.All, $"노면 표시 {MarkingSave.All.Length}곳을 모두 지웠어요");
                fy += Ux.BtnH + Ux.Step8;
            }
            Small(w, "보도가 있는 3갈래 이상 일반 도로 교차로에 자동 적용해요. 이미 마킹된 교차로를 누르면 진입로별로 켜고 끌 수 있어요.");
        }
    }
}
