using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Threading;
using CSModernUX;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Fixtures
{
    /// <summary>
    /// 설치된 울타리 · 벽 네트워크 에셋(가드레일 · 방음벽 · 중앙분리대 · 철망 …)을 길을 따라 진짜 네트워크로 놓음.
    /// 그리기와 저장은 게임이 하므로 모드를 빼도 남고, 철거 도구나 다른 모드로도 고칠 수 있음.
    /// </summary>
    internal static class Walls
    {
        /// <summary>한 구간의 길이 범위(m) · 길 모양에서 벗어나도 되는 거리: 옆 · 위.</summary>
        const float Shortest = 8f, Longest = 64f, Side = 0.25f, Up = 0.5f;

        static NetInfo[] all;

        /// <summary>놓을 수 있는 에셋(이름 차례).</summary>
        internal static NetInfo[] All
        {
            get
            {
                if (all != null) return all;
                var list = new List<NetInfo>();
                for (uint i = 0, n = (uint)PrefabCollection<NetInfo>.LoadedCount(); i < n; i++)
                {
                    var p = PrefabCollection<NetInfo>.GetLoaded(i);
                    if (p != null && Fits(p)) list.Add(p);
                }
                list.Sort((a, b) => string.Compare(Title(a), Title(b), StringComparison.CurrentCultureIgnoreCase));
                CSModernLog.Info($"울타리 네트워크 에셋 {list.Count}개");
                return all = list.ToArray();
            }
        }

        internal static void Clear() => all = null;

        /// <summary>벽 네트워크이거나, 차도 사람도 다니지 않게 만든 도로(도로로 만든 울타리 에셋).</summary>
        static bool Fits(NetInfo p)
        {
            if (p.m_netAI is DecorationWallAI) return true;
            if (p.m_netAI is not RoadBaseAI || p.m_netAI.IsUnderground() || p.m_segments == null || p.m_segments.Length == 0) return false;
            if (p.m_lanes != null)
                foreach (var l in p.m_lanes)
                    if (l.m_laneType != NetInfo.LaneType.None) return false;
            return true;
        }

        internal static string Title(NetInfo p)
        {
            string t = p.GetUncheckedLocalizedTitle();
            if (string.IsNullOrEmpty(t)) t = p.name;
            // 창작마당 에셋은 '번호.이름_Data'
            int dot = t.IndexOf('.');
            if (dot > 0 && ulong.TryParse(t.Substring(0, dot), out _)) t = t.Substring(dot + 1);
            return t.EndsWith("_Data", StringComparison.Ordinal) ? t.Substring(0, t.Length - 5) : t;
        }

        // ---------------- 놓기 · 지우기(시뮬레이션 스레드에 넘김)

        internal static void Put(Fixture f) => Again(f, null);

        /// <summary>놓았던 것(에셋 이름 was, 없으면 null)을 지우고 지금 모양으로 다시 놓음.</summary>
        internal static void Again(Fixture f, string was)
        {
            string asset = f.Asset;
            // 길이 늘 왼쪽에 오게 이어 앞뒤가 다른 에셋도 어느 가장자리에서든 같은 쪽을 봄
            bool back = f.Right == f.Flip;
            Run(() =>
            {
                if (was != null) Release(f, was);
                f.Segs = Create(f, asset, back);
                if (f.Segs.Length == 0) ThreadHelper.dispatcher.Dispatch(() => Toast.Show("에셋을 놓지 못했어요. 도로 수가 게임 한도에 찼거나 에셋이 없어요", ToastKind.Error));
            });
        }

        internal static void Take(Fixture f)
        {
            string asset = f.Asset;
            Run(() => Release(f, asset));
        }

        static void Run(Action what) => Singleton<SimulationManager>.instance.AddAction(() =>
        {
            try
            {
                what();
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "울타리 에셋 놓기 · 지우기");
            }
        });

        static ushort[] Create(Fixture f, string asset, bool back)
        {
            var info = PrefabCollection<NetInfo>.FindLoaded(asset);
            var made = new List<ushort>();
            if (info == null) return made.ToArray();
            var net = Singleton<NetManager>.instance;
            var sim = Singleton<SimulationManager>.instance;
            foreach (var r in f.Runs)
            {
                var run = r;
                if (back)
                {
                    run = (Vector3[])r.Clone();
                    Array.Reverse(run);
                }
                ushort last = 0;
                int from = 0;
                foreach (int i in Cut(run, info.m_segmentLength))
                {
                    var p = run[i];
                    p.y += info.m_buildHeight;
                    ushort node = 0;
                    bool ok = net.CheckLimits() && net.CreateNode(out node, ref sim.m_randomizer, info, p, sim.m_currentBuildIndex);
                    if (ok)
                    {
                        net.m_nodes.m_buffer[node].m_flags |= NetNode.Flags.OnGround;
                        sim.m_currentBuildIndex++;
                    }
                    if (ok && last != 0)
                    {
                        ok = net.CreateSegment(out ushort seg, ref sim.m_randomizer, info, last, node, Go(run, from), -Go(run, i), sim.m_currentBuildIndex, sim.m_currentBuildIndex, false);
                        if (ok) made.Add(seg);
                        else net.ReleaseNode(node);
                        sim.m_currentBuildIndex++;
                    }
                    if (!ok)
                    {
                        // 반쯤 놓인 채로 두지 않음
                        if (from == 0 && last != 0 && net.m_nodes.m_buffer[last].CountSegments() == 0) net.ReleaseNode(last);
                        foreach (ushort s in made) net.ReleaseSegment(s, false);
                        return new ushort[0];
                    }
                    last = node;
                    from = i;
                }
            }
            return made.ToArray();
        }

        static void Release(Fixture f, string asset)
        {
            var net = Singleton<NetManager>.instance;
            foreach (ushort s in f.Segs ?? new ushort[0])
                if (Ours(f, s, asset)) net.ReleaseSegment(s, false);
            f.Segs = new ushort[0];
        }

        /// <summary>그 번호가 아직 우리가 놓은 구간인지. 철거한 뒤 다른 도로가 같은 번호를 쓸 수 있어 에셋과 자리를 함께 봄.</summary>
        static bool Ours(Fixture f, ushort id, string asset)
        {
            var net = Singleton<NetManager>.instance;
            ref var s = ref net.m_segments.m_buffer[id];
            if ((s.m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) != NetSegment.Flags.Created || s.Info == null || s.Info.name != asset) return false;
            var a = net.m_nodes.m_buffer[s.m_startNode].m_position;
            foreach (var r in f.Runs)
                foreach (var p in r)
                    if (SignTool.Flat(p, a) < 3f) return true;
            return false;
        }

        /// <summary>철거 도구 등으로 구간이 다 없어진 것을 목록에서 뺌.</summary>
        internal static void Prune()
        {
            var keep = new List<Fixture>();
            foreach (var f in FixtureSave.All)
            {
                bool alive = f.Kind != FixKind.Asset || f.Segs == null;
                if (!alive)
                    foreach (ushort s in f.Segs)
                        if (alive = Ours(f, s, f.Asset)) break;
                if (alive) keep.Add(f);
            }
            if (keep.Count != FixtureSave.All.Length) FixtureSave.All = keep.ToArray();
        }

        // ---------------- 구간 나누기

        /// <summary>교차점을 둘 점의 번호들(처음과 끝 포함). 에셋 그림은 한 구간에 한 번 늘여 그려지므로 원래 길이에 가깝게, 굽은 곳은 길에서 벗어나지 않을 만큼 더 나눔.</summary>
        internal static List<int> Cut(Vector3[] run, float length)
        {
            float total = 0f;
            for (int i = 1; i < run.Length; i++) total += Vector3.Distance(run[i - 1], run[i]);
            int last = run.Length - 1, n = Mathf.Clamp(Mathf.RoundToInt(total / Mathf.Clamp(length, Shortest, Longest)), 1, last);
            var all = new List<int> { 0 };
            for (int k = 1; k <= n; k++) Add(all, run, last * (k - 1) / n, last * k / n);
            return all;
        }

        static void Add(List<int> all, Vector3[] run, int a, int b)
        {
            if (b - a >= 4 && !Close(run, a, b))
            {
                Add(all, run, a, (a + b) / 2);
                Add(all, run, (a + b) / 2, b);
            }
            else all.Add(b);
        }

        static bool Close(Vector3[] run, int a, int b)
        {
            NetSegment.CalculateMiddlePoints(run[a], Go(run, a), run[b], -Go(run, b), true, true, out var m, out var n);
            var c = new ColossalFramework.Math.Bezier3(run[a], m, n, run[b]);
            for (int i = a + 1; i < b; i++)
            {
                // 곡선(열여섯 토막)에서 이 점에 가장 가까운 자리까지
                float min = float.MaxValue;
                var p = c.a;
                for (int k = 1; k <= 16; k++)
                {
                    Vector3 q = c.Position(k / 16f), d = q - p;
                    min = Mathf.Min(min, SignTool.Flat(run[i], p + d * Mathf.Clamp01(Vector3.Dot(run[i] - p, d) / Mathf.Max(1e-6f, d.sqrMagnitude))));
                    p = q;
                }
                if (min > Side || Mathf.Abs(Mathf.Lerp(run[a].y, run[b].y, (i - a) / (float)(b - a)) - run[i].y) > Up) return false;
            }
            return true;
        }

        static Vector3 Go(Vector3[] run, int i)
        {
            var d = run[Mathf.Min(i + 1, run.Length - 1)] - run[Mathf.Max(i - 1, 0)];
            d.y = 0f;
            return d.normalized;
        }
    }
}
