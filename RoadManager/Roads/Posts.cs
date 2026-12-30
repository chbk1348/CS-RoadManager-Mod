using System.Collections.Generic;
using ColossalFramework;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>노선을 따라 1km마다 길가에 서는 거리 표지. 저장하지 않고 노선에서 만들어 냄.</summary>
    internal static class Posts
    {
        const float Every = 1000f, EdgeGap = 0.6f;

        internal static Sign[] All = new Sign[0];
        /// <summary>All 과 같은 차례로, 지도에 km 를 적을 노선 번호(거꾸로 가는 길의 것은 0).</summary>
        internal static int[] Owner = new int[0];

        internal static void Clear()
        {
            foreach (var s in All) World.Free(s);
            All = new Sign[0];
            Owner = new int[0];
        }

        internal static void Rebuild()
        {
            var old = new List<Sign>(All);
            var made = new List<Sign>();
            var owner = new List<int>();
            foreach (var l in Lines.All)
            {
                if (!l.Posts) continue;
                Walk(l, l.There, false, made);
                while (owner.Count < made.Count) owner.Add(l.Id);
                Walk(l, l.Back, true, made);
                while (owner.Count < made.Count) owner.Add(l.There.Steps.Length > 0 ? 0 : l.Id);
            }
            // 그대로인 것은 만들어 둔 모양을 이어 씀(다시 만드는 동안 깜빡이지 않게)
            foreach (var s in made)
            {
                int i = old.FindIndex(o => o.Kind == s.Kind && o.Text[0] == s.Text[0] && o.At == s.At && Mathf.Abs(o.Yaw - s.Yaw) < 0.1f);
                if (i < 0) continue;
                s.Model = old[i].Model;
                old.RemoveAt(i);
            }
            foreach (var o in old) World.Free(o);
            All = made.ToArray();
            Owner = owner.ToArray();
        }

        /// <summary>길을 따라가며 km 자리마다 세움. 거꾸로 가는 길은 노선 시작에서 잰 거리가 줄어듦.</summary>
        static void Walk(Line l, Path p, bool back, List<Sign> made)
        {
            float total = 0f;
            foreach (float d in p.Lengths) total += d;
            float done = 0f;
            for (int i = 0; i < p.Steps.Length; i++)
            {
                float len = p.Lengths[i], a = back ? total - done : done, b = back ? a - len : a + len, lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                for (int km = Mathf.Max(1, Mathf.CeilToInt(lo / Every)); km * Every < hi; km++)
                {
                    float t = Mathf.Abs(km * Every - a) / len;
                    var s = At(p.Steps[i], p.Curves[i].Position(t), p.Curves[i].Tangent(t));
                    if (s == null) continue;
                    s.Kind = l.Japan ? Kind.JpPost : Kind.KrPost;
                    s.Text = new[] { km.ToString() };
                    s.To = new Dest[0];
                    made.Add(s);
                }
                done += len;
            }
        }

        /// <summary>차가 다니는 쪽의 바깥 가장자리. 터널에는 안 세움.</summary>
        static Sign At(Step step, Vector3 mid, Vector3 go)
        {
            ref var seg = ref Singleton<NetManager>.instance.m_segments.m_buffer[step.Seg];
            var info = seg.Info;
            if (info == null || info.m_lanes == null || info.m_netAI.IsUnderground()) return null;
            go.y = 0f;
            go.Normalize();
            bool left = Singleton<SimulationManager>.instance.m_metaData.m_invertTraffic == SimulationMetaData.MetaBool.True;
            // 차로 자리는 구간 방향 기준이라 거꾸로 가면 옆도 뒤집힘
            bool along = step.ToEnd == ((seg.m_flags & NetSegment.Flags.Invert) == 0);
            float side = left == along ? -1f : 1f;
            if (!SignTool.Lanes(info, side, out _, out _, out _, out _, out _, out _)) return null;
            var right = new Vector3(go.z, 0f, -go.x);
            var rim = SignTool.End(step.Seg, mid, along ? go : -go, along ? right : -right, side, go);
            float x = (left ? -1f : 1f) * (rim.Edge + EdgeGap);
            // 고가에서는 허공에 뜨지 않게 난간 자리에
            if (Mathf.Abs(x) > rim.Half && SignTool.High(mid.y, mid + right * x)) x = Mathf.Sign(x) * (rim.Half - 0.15f);
            var at = mid + right * x;
            at.y = SignTool.Foot(mid, right, x, rim.Half);
            return new Sign { At = at, Yaw = Mathf.Atan2(go.x, go.z) * Mathf.Rad2Deg };
        }
    }
}
