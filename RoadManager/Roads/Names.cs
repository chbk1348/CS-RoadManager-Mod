using System;
using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;

namespace RoadManager.Roads
{
    /// <summary>
    /// 노선이 지나는 구간의 도로 이름을 노선 이름으로 바꾸고, 바꾸기 전 이름을 적어 두었다가 노선에서 빠지면 되돌림.
    /// 이름은 시뮬레이션 스레드에서만 바꿈(Kept 도 그 스레드 것).
    /// </summary>
    internal static class Names
    {
        /// <summary>Old = 바꾸기 전에 직접 지은 이름(없었으면 빈 글), Now = 우리가 붙인 이름.</summary>
        internal struct Was { public string Old, Now; }

        internal static readonly Dictionary<ushort, Was> Kept = new();
        /// <summary>이 도시에서는 이름을 되돌려 둠(모드를 빼기 전에).</summary>
        internal static bool Off;

        internal static void Clear()
        {
            Kept.Clear();
            Off = false;
        }

        /// <summary>지금 노선들에 맞춤. 겹치는 구간은 고속도로 → 국도 → 지방도, 같으면 먼저 그은 노선.</summary>
        internal static void Sync()
        {
            var want = new Dictionary<ushort, string>();
            var labels = new HashSet<string>();
            foreach (var l in Lines.All) labels.Add(l.Label);
            if (!Off)
                for (var k = LineKind.Highway; k <= LineKind.Local; k++)
                    foreach (var l in Lines.All)
                    {
                        if (l.Kind != k || l.Label.Length == 0) continue;
                        foreach (var p in new[] { l.There, l.Back })
                            foreach (var s in p.Steps)
                                if (!want.ContainsKey(s.Seg)) want.Add(s.Seg, l.Label);
                    }
            Singleton<SimulationManager>.instance.AddAction(() =>
            {
                try
                {
                    int n = Apply(Kept, want, labels, Get, Set);
                    if (n > 0) CSModernLog.Info($"도로 이름 {n}곳을 노선에 맞춤");
                }
                catch (Exception e)
                {
                    CSModernLog.Exception(e, "도로 이름 바꾸기");
                }
            });
        }

        /// <summary>직접 지은 이름(없으면 빈 글, 구간이 없어졌으면 null).</summary>
        internal static string Get(ushort id)
        {
            var f = Singleton<NetManager>.instance.m_segments.m_buffer[id].m_flags;
            if ((f & NetSegment.Flags.Created) == 0) return null;
            if ((f & NetSegment.Flags.CustomName) == 0) return "";
            var who = InstanceID.Empty;
            who.NetSegment = id;
            return Singleton<InstanceManager>.instance.GetName(who) ?? "";
        }

        static void Set(ushort id, string name) => Singleton<NetManager>.instance.SetSegmentNameImpl(id, name);

        /// <summary>바꾼 수를 돌려줌. labels = 우리 노선들의 이름(도로를 업그레이드해 우리 이름만 물려받은 구간을 알아봄).</summary>
        internal static int Apply(Dictionary<ushort, Was> kept, Dictionary<ushort, string> want, HashSet<string> labels, Func<ushort, string> get, Action<ushort, string> set)
        {
            int n = 0;
            foreach (ushort id in new List<ushort>(kept.Keys))
            {
                if (want.ContainsKey(id)) continue;
                // 그 사이 손으로 고친 이름은 그대로 둠
                if (get(id) == kept[id].Now)
                {
                    set(id, kept[id].Old);
                    n++;
                }
                kept.Remove(id);
            }
            foreach (var w in want)
            {
                string now = get(w.Key);
                if (now == null)
                {
                    kept.Remove(w.Key);
                    continue;
                }
                bool ours = kept.TryGetValue(w.Key, out var was) && was.Now == now;
                if (!ours) was.Old = labels.Contains(now) ? "" : now;
                was.Now = w.Value;
                kept[w.Key] = was;
                if (now == w.Value) continue;
                set(w.Key, w.Value);
                n++;
            }
            return n;
        }

        /// <summary>이 노선으로 이름이 바뀌는 길의 수(all)와 그 가운데 직접 지은 이름의 수(own).</summary>
        internal static void Count(Line l, out int all, out int own)
        {
            var net = Singleton<NetManager>.instance;
            var names = new HashSet<string>();
            var custom = new HashSet<string>();
            var labels = new HashSet<string> { l.Label };
            foreach (var o in Lines.All) labels.Add(o.Label);
            foreach (var p in new[] { l.There, l.Back })
                foreach (var s in p.Steps)
                {
                    string name = net.GetSegmentName(s.Seg);
                    if (string.IsNullOrEmpty(name) || labels.Contains(name)) continue;
                    names.Add(name);
                    if ((net.m_segments.m_buffer[s.Seg].m_flags & NetSegment.Flags.CustomName) != 0) custom.Add(name);
                }
            all = names.Count;
            own = custom.Count;
        }
    }
}
