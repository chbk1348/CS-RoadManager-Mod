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
        /// <summary>Old = 바꾸기 전에 직접 지은 이름(없었으면 빈 글), Now = 우리가 붙인 이름(게임이 지은 이름과 같아 직접 지은 이름이 지워졌으면 빈 글).</summary>
        internal struct Was { public string Old, Now; }

        internal static readonly Dictionary<ushort, Was> Kept = new();
        /// <summary>Kept 의 사본(메인 스레드가 읽음). 통째로 갈아 끼움.</summary>
        static Dictionary<ushort, Was> seen = new();
        /// <summary>Kept 구간마다 지은 차례(m_buildIndex). 업그레이드하거나 쪼개면 번호는 바뀌어도 이것은 물려받음. 시뮬레이션 스레드 것, 저장 안 함.</summary>
        static readonly Dictionary<ushort, uint> built = new();
        /// <summary>노선에 들지 않는데 이름이 노선 이름과 같은 구간(이름 → 구간들). 통째로 갈아 끼움.</summary>
        static volatile Dictionary<string, List<ushort>> outside = new();
        /// <summary>이 도시에서는 이름을 되돌려 둠(모드를 빼기 전에).</summary>
        internal static bool Off;
        /// <summary>길 이름이 실제로 바뀜: 도로명 안내판을 다시 채울 것(메인 스레드가 봄).</summary>
        internal static volatile bool Renamed;

        internal static void Clear()
        {
            Kept.Clear();
            seen = new Dictionary<ushort, Was>();
            built.Clear();
            outside = new Dictionary<string, List<ushort>>();
            Off = Renamed = false;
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
                    int n = Apply(Kept, want, off, Get, Set, Beside, built, Built, Named);
                    Publish();
                    Outside(want, off);
                    if (n > 0) Renamed = true;
                    if (n > 0) CSModernLog.Info($"도로 이름 {n}곳을 노선에 맞춤");
                }
                catch (Exception e)
                {
                    CSModernLog.Exception(e, "도로 이름 바꾸기");
                }
            });
        }

        /// <summary>길을 다시 찾기 전에 먼저 되돌림. 짝을 못 찾은(업그레이드한) 구간의 기록은 길을 찾은 뒤의 Sync 가 쓰게 남김.</summary>
        internal static void Undo() => Singleton<SimulationManager>.instance.AddAction(() =>
        {
            try
            {
                Undo(Kept, Get, Set);
                Publish();
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "도로 이름 먼저 되돌리기 · 길을 찾은 뒤 다시");
            }
        });

        internal static void Undo(Dictionary<ushort, Was> kept, Func<ushort, string> get, Action<ushort, string> set)
        {
            foreach (ushort id in new List<ushort>(kept.Keys))
            {
                var was = kept[id];
                if (was.Old == was.Now || get(id) != was.Now) continue;
                set(id, was.Old);
                kept[id] = new Was { Old = was.Old, Now = was.Old };
            }
        }

        internal static void Publish() => seen = new Dictionary<ushort, Was>(Kept);

        /// <summary>노선이 이름을 바꾸기 전의 길 이름. 바꾸지 않은 길이면 지금 이름.</summary>
        internal static string Before(ushort id)
        {
            var net = Singleton<NetManager>.instance;
            string now = net.GetSegmentName(id);
            if (!seen.TryGetValue(id, out var was)) return now;
            string own = net.GetDefaultSegmentName(id);
            if ((was.Now.Length > 0 ? was.Now : own) != now) return now;
            return was.Old.Length > 0 ? was.Old : own;
        }

        /// <summary>직접 지은 이름(없으면 빈 글, 구간이 없어졌으면 null).</summary>
        internal static string Get(ushort id)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            if (id >= b.Length) return null; // 한도 모드로 저장한 도시를 그 모드 없이 엶
            var f = b[id].m_flags;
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

        static uint Built(ushort id) => Singleton<NetManager>.instance.m_segments.m_buffer[id].m_buildIndex;

        /// <summary>직접 지은 이름이 이 가운데 하나인 구간들. 모든 구간을 훑으므로 노선을 맞출 때만 부름.</summary>
        static List<ushort> Named(HashSet<string> names)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            var all = new List<ushort>();
            for (int i = 1; i < b.Length; i++)
                if ((b[i].m_flags & NetSegment.Flags.CustomName) != 0 && Get((ushort)i) is { } name && names.Contains(name)) all.Add((ushort)i);
            return all;
        }

        static void Outside(Dictionary<ushort, string> want, bool off)
        {
            var all = new Dictionary<string, List<ushort>>();
            if (!off && want.Count > 0)
                foreach (ushort id in Named(new HashSet<string>(want.Values)))
                {
                    if (want.ContainsKey(id)) continue;
                    string name = Get(id);
                    if (!all.TryGetValue(name, out var list)) all[name] = list = new List<ushort>();
                    list.Add(id);
                }
            outside = all;
        }

        /// <summary>노선 밖에서 이 노선과 이름이 같은 구간 수. 예전에 남은 이름인지 손으로 지은 이름인지 가릴 수 없어 지울지는 사용자가 정함.</summary>
        internal static int Left(Line l) => outside.TryGetValue(l.Label, out var ids) ? ids.Count : 0;

        /// <summary>노선 밖의 같은 이름을 지워 게임이 지은 이름으로. 돌려주는 것 = 되돌리기.</summary>
        internal static Action Wipe(Line l)
        {
            string label = l.Label;
            if (!outside.TryGetValue(label, out var ids)) ids = new List<ushort>(); // 그 사이 도로가 바뀌어 다시 셈
            void Show(List<ushort> now) => outside = new Dictionary<string, List<ushort>>(outside) { [label] = now };
            Show(new List<ushort>());
            var wiped = new Dictionary<ushort, uint>();
            var sim = Singleton<SimulationManager>.instance;
            sim.AddAction(() =>
            {
                foreach (ushort id in ids)
                {
                    if (Kept.ContainsKey(id) || Get(id) != label) continue;
                    wiped[id] = Built(id);
                    Set(id, "");
                }
            });
            return () =>
            {
                Show(ids);
                sim.AddAction(() =>
                {
                    foreach (var w in wiped)
                        if (Get(w.Key) == "" && Built(w.Key) == w.Value) Set(w.Key, label);
                });
            };
        }

        static void Set(ushort id, string name) => Singleton<NetManager>.instance.SetSegmentNameImpl(id, name);

        /// <summary>바꾼 수를 돌려줌. off = 새로 붙이지 않고 모두 되돌림. beside = 맞닿은 구간들. made = kept 구간마다 적어 둔 지은 차례, index = 지금의 지은 차례, named = 이 이름들을 단 구간들.</summary>
        internal static int Apply(Dictionary<ushort, Was> kept, Dictionary<ushort, string> want, bool off, Func<ushort, string> get, Action<ushort, string> set, Func<ushort, List<ushort>> beside,
            Dictionary<ushort, uint> made, Func<ushort, uint> index, Func<HashSet<string>, List<ushort>> named)
        {
            int n = 0;
            // 업그레이드하거나 쪼갠 구간은 번호가 바뀌고 우리가 붙인 이름만 물려받음. 없어진 구간의 원래 이름을 이어 줌
            var lost = new List<Was>();
            // 지은 차례로 짝지은 것. 번호를 다른 구간이 다시 쓰는 것도 여기서 드러남
            var gone = new Dictionary<uint, Was>();
            var reused = new HashSet<ushort>();
            var ours = new HashSet<string>();
            foreach (var k in kept)
            {
                string now = get(k.Key);
                bool known = made.TryGetValue(k.Key, out uint old), other = known && now != null && index(k.Key) != old;
                if (now == k.Value.Now && !other) continue;
                lost.Add(k.Value);
                if (other) reused.Add(k.Key);
                if (!known || now != null && !other) continue; // 이름만 손으로 고친 것은 없어진 것이 아님
                gone[old] = k.Value;
                if (k.Value.Now.Length > 0 && k.Value.Old != k.Value.Now) ours.Add(k.Value.Now);
            }
            foreach (ushort id in reused) kept.Remove(id);
            // 방향을 뒤집어 노선에서 빠진 구간도 우리 이름을 물려받음: 지은 차례가 같은 것을 원래 이름으로
            if (ours.Count > 0)
                foreach (ushort id in named(ours))
                {
                    if (want.ContainsKey(id) || kept.ContainsKey(id) || !gone.TryGetValue(index(id), out var g) || get(id) != g.Now) continue;
                    set(id, g.Old);
                    n++;
                }
            var names = new Dictionary<ushort, string>(want.Count);
            foreach (var w in want)
            {
                string now = get(w.Key);
                if (now == null)
                {
                    kept.Remove(w.Key);
                    continue;
                }
                if (!kept.TryGetValue(w.Key, out var was) || was.Now != now) was.Old = gone.TryGetValue(index(w.Key), out var g) && g.Now == now ? g.Old : Before(now, w.Key, lost, kept, beside);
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
            made.Clear();
            foreach (ushort id in kept.Keys) made[id] = index(id);
            if (off) return n;
            foreach (var w in names)
            {
                if (w.Value == want[w.Key]) continue;
                set(w.Key, want[w.Key]);
                // 게임이 지은 이름과 같은 이름은 붙지 않고 직접 지은 이름만 지워짐: 그대로 적어야 나중에 되돌림
                string now = get(w.Key);
                if (now != null && now != want[w.Key]) kept[w.Key] = new Was { Old = kept[w.Key].Old, Now = now };
                if (now != w.Value) n++;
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
