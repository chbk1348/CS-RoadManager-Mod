using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Globalization;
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

        internal sealed class Asset { public NetInfo Info; public string Title; }

        static Asset[] all;

        /// <summary>놓을 수 있는 에셋(이름 차례).</summary>
        internal static Asset[] All
        {
            get
            {
                if (all != null) return all;
                var list = new List<Asset>();
                // 도로로 만든 울타리의 고가 · 다리 · 터널형은 본디 것 하나만
                var variants = new HashSet<NetInfo>();
                uint n = (uint)PrefabCollection<NetInfo>.LoadedCount();
                for (uint i = 0; i < n; i++)
                    if (PrefabCollection<NetInfo>.GetLoaded(i)?.m_netAI is RoadAI r)
                        foreach (var v in new[] { r.m_elevatedInfo, r.m_bridgeInfo, r.m_slopeInfo, r.m_tunnelInfo })
                            if (v != null) variants.Add(v);
                for (uint i = 0; i < n; i++)
                {
                    var p = PrefabCollection<NetInfo>.GetLoaded(i);
                    if (p != null && !variants.Contains(p) && Fits(p)) list.Add(new Asset { Info = p, Title = Title(p) });
                }
                list.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase));
                CSModernLog.Info($"울타리 네트워크 에셋 {list.Count}개");
                return all = list.ToArray();
            }
        }

        internal static void Clear() => all = null;

        /// <summary>벽 네트워크이거나, 차도 사람도 다니지 않게 만든 도로(도로로 만든 울타리 에셋).</summary>
        static bool Fits(NetInfo p)
        {
            if (p.m_netAI is DecorationWallAI) return true;
            // 교각이 딸린 것은 놓으면 길가에 교각 건물이 생김
            if (p.m_netAI is RoadBridgeAI b && (b.m_bridgePillarInfo != null || b.m_middlePillarInfo != null)) return false;
            if (p.m_netAI is not RoadBaseAI || p.m_netAI.IsUnderground() || p.m_segments == null || p.m_segments.Length == 0) return false;
            if (p.m_lanes != null)
                foreach (var l in p.m_lanes)
                    if (l.m_laneType != NetInfo.LaneType.None) return false;
            return true;
        }

        /// <summary>땅을 고르거나 파내는 에셋을 다리 위에 놓으면 다리 밑의 땅이 솟음. 놓을 수 없으면 까닭.</summary>
        internal static string Why(NetInfo p, Vector3[][] runs)
        {
            if (!p.m_flattenTerrain && !p.m_lowerTerrain && !p.m_clipTerrain && !p.m_netAI.RaiseTerrain()) return null;
            var land = Singleton<TerrainManager>.instance;
            foreach (var r in runs)
                foreach (var v in r)
                    if (v.y - land.SampleDetailHeight(v) > 4f) return "땅을 고르는 에셋이라 다리 위에는 놓을 수 없어요";
            return null;
        }

        static string Title(NetInfo p)
        {
            // 번역이 없을 때 게임이 주는 이름은 대문자마다 띄어 놓은 것이라 원래 이름을 씀
            string t = Locale.Exists("NET_TITLE", p.name) ? p.GetUncheckedLocalizedTitle() : p.name;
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
                var old = f.Segs;
                f.Segs = null; // 바꾸는 중에 화면이 '없어진 것'으로 보고 빼지 않게
                Release(old);
                var made = Create(f, asset, back);
                // 바꾸다 실패하면 있던 것을 되살리고, 새로 놓다 실패한 것은 목록에서 뺌
                bool failed = made.Length == 0;
                if (failed && was != null) made = Create(f, was, back);
                f.Segs = made;
                if (!failed) return;
                ThreadHelper.dispatcher.Dispatch(() =>
                {
                    if (was != null) f.Asset = was;
                    else FixtureSave.All = Array.FindAll(FixtureSave.All, o => o != f);
                    Toast.Show("에셋을 놓지 못했어요. 도로 수가 게임 한도에 찼거나 에셋이 없어요", ToastKind.Error);
                });
            });
        }

        internal static void Take(Fixture f) => Run(() =>
        {
            Release(f.Segs);
            f.Segs = none;
        });

        /// <summary>도시를 연 직후: 에셋 구독이 빠져 게임이 구간을 지운 것에 표시해 둠(구간 없음). 다시 구독하면 Prune 이 되살림.</summary>
        internal static void Mark()
        {
            foreach (var f in FixtureSave.All)
                if (f.Kind == FixKind.Asset && PrefabCollection<NetInfo>.FindLoaded(f.Asset) == null) f.Segs = none;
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

        static readonly Fixture.Piece[] none = new Fixture.Piece[0];

        static Fixture.Piece[] Create(Fixture f, string asset, bool back)
        {
            var info = PrefabCollection<NetInfo>.FindLoaded(asset);
            if (info == null) return none;
            var made = new List<Fixture.Piece>();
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
                        if (ok) made.Add(new Fixture.Piece { Id = seg, Built = sim.m_currentBuildIndex });
                        else net.ReleaseNode(node);
                        sim.m_currentBuildIndex++;
                    }
                    if (!ok)
                    {
                        // 반쯤 놓인 채로 두지 않음
                        if (from == 0 && last != 0 && net.m_nodes.m_buffer[last].CountSegments() == 0) net.ReleaseNode(last);
                        foreach (var s in made) net.ReleaseSegment(s.Id, false);
                        return none;
                    }
                    last = node;
                    from = i;
                }
            }
            return made.ToArray();
        }

        static void Release(Fixture.Piece[] segs)
        {
            var net = Singleton<NetManager>.instance;
            foreach (var s in segs ?? none)
                if (Ours(s)) net.ReleaseSegment(s.Id, false);
        }

        /// <summary>아직 우리가 놓은 그 구간인지.</summary>
        static bool Ours(Fixture.Piece p)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            return p.Id < b.Length && (b[p.Id].m_flags & (NetSegment.Flags.Created | NetSegment.Flags.Deleted)) == NetSegment.Flags.Created && b[p.Id].m_buildIndex == p.Built;
        }

        /// <summary>철거 도구 등으로 구간이 다 없어진 것을 목록에서 뺌. 에셋 구독이 빠져 게임이 지웠던 것은 남기고, 다시 구독했으면 도로 놓음.</summary>
        internal static void Prune()
        {
            var keep = new List<Fixture>();
            foreach (var f in FixtureSave.All)
            {
                var segs = f.Segs;
                bool alive = f.Kind != FixKind.Asset || segs == null || segs.Length == 0 || PrefabCollection<NetInfo>.FindLoaded(f.Asset) == null;
                if (f.Kind == FixKind.Asset && segs?.Length == 0 && PrefabCollection<NetInfo>.FindLoaded(f.Asset) != null) Put(f);
                if (!alive)
                    foreach (var s in segs)
                        if (alive = Ours(s)) break;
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
