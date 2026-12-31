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
        /// <summary>Kept 의 사본(메인 스레드가 읽음). 통째로 갈아 끼움.</summary>
        static Dictionary<ushort, Was> seen = new();
        /// <summary>이 도시에서는 이름을 되돌려 둠(모드를 빼기 전에).</summary>
        internal static bool Off;

        internal static void Clear()
        {
            Kept.Clear();
            seen = new Dictionary<ushort, Was>();
            Off = false;
        }

        /// <summary>지금 노선들에 맞춤. 겹치는 구간은 고속도로 → 국도 → 지방도, 같으면 먼저 그은 노선.</summary>
        internal static void Sync()
        {
            var want = new Dictionary<ushort, string>();
            bool off = Off;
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
                    int n = Apply(Kept, want, off, Get, Set, Beside);
                    Publish();
                    if (n > 0) CSModernLog.Info($"도로 이름 {n}곳을 노선에 맞춤");
                }
                catch (Exception e)
                {
                    CSModernLog.Exception(e, "도로 이름 바꾸기");
                }
            });
        }

        internal static void Publish() => seen = new Dictionary<ushort, Was>(Kept);

        /// <summary>노선이 이름을 바꾸기 전의 길 이름. 바꾸지 않은 길이면 지금 이름.</summary>
        internal static string Before(ushort id)
        {
            var net = Singleton<NetManager>.instance;
            string now = net.GetSegmentName(id);
            if (!seen.TryGetValue(id, out var was) || was.Now != now) return now;
            return was.Old.Length > 0 ? was.Old : net.GetDefaultSegmentName(id);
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

        /// <summary>양 끝에서 맞닿은 구간들.</summary>
        static List<ushort> Beside(ushort id)
        {
            var net = Singleton<NetManager>.instance;
            var all = new List<ushort>();
            foreach (ushort node in new[] { net.m_segments.m_buffer[id].m_startNode, net.m_segments.m_buffer[id].m_endNode })
                for (int k = 0; k < 8; k++)
                {
                    ushort s = net.m_nodes.m_buffer[node].GetSegment(k);
                    if (s != 0 && s != id) all.Add(s);
                }
            return all;
        }

        static void Set(ushort id, string name) => Singleton<NetManager>.instance.SetSegmentNameImpl(id, name);

        /// <summary>바꾼 수를 돌려줌. off = 새로 붙이지 않고 모두 되돌림. beside = 맞닿은 구간들.</summary>
        internal static int Apply(Dictionary<ushort, Was> kept, Dictionary<ushort, string> want, bool off, Func<ushort, string> get, Action<ushort, string> set, Func<ushort, List<ushort>> beside)
        {
            int n = 0;
            // 업그레이드하거나 쪼갠 구간은 번호가 바뀌고 우리가 붙인 이름만 물려받음. 없어진 구간의 원래 이름을 이어 줌
            var lost = new List<Was>();
            foreach (var k in kept)
                if (get(k.Key) != k.Value.Now) lost.Add(k.Value);
            var names = new Dictionary<ushort, string>(want.Count);
            foreach (var w in want)
            {
                string now = get(w.Key);
                if (now == null)
                {
                    kept.Remove(w.Key);
                    continue;
                }
                bool ours = kept.TryGetValue(w.Key, out var was) && was.Now == now;
                if (!ours) was.Old = Before(now, w.Key, lost, kept, beside);
                was.Now = off ? now : w.Value;
                names[w.Key] = now;
                kept[w.Key] = was;
            }
            foreach (ushort id in new List<ushort>(kept.Keys))
            {
                if (!off && want.ContainsKey(id)) continue;
                // 그 사이 손으로 고친 이름은 그대로 둠
                if (kept[id].Old != kept[id].Now && get(id) == kept[id].Now)
                {
                    set(id, kept[id].Old);
                    n++;
                }
                kept.Remove(id);
            }
            if (off) return n;
            foreach (var w in names)
            {
                if (w.Value == want[w.Key]) continue;
                set(w.Key, want[w.Key]);
                n++;
            }
            return n;
        }

        /// <summary>처음 보는 구간의 원래 이름. 없어진 구간이 쓰던 우리 이름을 달고 있으면 그 구간의 원래 이름(여럿이면 옆 구간과 같은 것), 아니면 지금 이름.</summary>
        static string Before(string now, ushort id, List<Was> lost, Dictionary<ushort, Was> kept, Func<ushort, List<ushort>> beside)
        {
            string old = null;
            bool many = false;
            foreach (var l in lost)
            {
                if (l.Now != now || now.Length == 0) continue;
                many |= old != null && old != l.Old;
                old ??= l.Old;
            }
            if (many)
                foreach (ushort s in beside(id))
                    if (kept.TryGetValue(s, out var k) && k.Now == now && lost.Exists(l => l.Now == now && l.Old == k.Old)) return k.Old;
            return old ?? now;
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
