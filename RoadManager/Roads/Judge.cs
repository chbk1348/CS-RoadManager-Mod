using System;
using System.Collections.Generic;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>
    /// 고속도로 본선에서 갈라지는 연결로를 끝까지 따라가 무엇에 닿는지 봄: 다른 고속도로 · 일반도로 · 같은 본선.
    /// 게임 자료를 받아 읽기만 하므로 게임 밖에서도 검사할 수 있음. 메인 스레드 전용.
    /// </summary>
    internal sealed class Judge
    {
        [Flags] public enum Meets { None = 0, Highway = 1, Road = 2, Rest = 4 }

        /// <summary>연결로로 볼 가장 긴 길이(m, 넘으면 그 자체가 고속도로) · 휴게소 안길로 볼 가장 많은 구간 수 · 상행과 하행 사이(m).</summary>
        const float Ramp = 3000f, Abreast = 60f;
        const int Inside = 250, Most = 160;

        readonly Walk w;
        readonly Func<ushort, bool> road, served;

        /// <summary>곧은 쪽 본선(앞뒤로) · 연결로 구간 · 연결로가 끝난 교차로 · 안길.</summary>
        readonly HashSet<ushort> main = new(), inner = new();
        public readonly HashSet<ushort> Ramps = new();
        public readonly List<ushort> Ends = new();
        readonly Stack<KeyValuePair<ushort, ushort>> todo = new();
        readonly Dictionary<ushort, float> far = new();

        public Meets Found;
        /// <summary>곧은 쪽도 곧 다른 고속도로에 합쳐짐: 이 고속도로가 여기서 끝나 양쪽으로 나뉘는 분기점.</summary>
        bool joined;

        /// <param name="road">차가 다니는 도로.</param>
        /// <param name="served">이 구간에 건물이나 주차장이 붙어 있음.</param>
        public Judge(Walk w, Func<ushort, bool> road, Func<ushort, bool> served)
        {
            this.w = w;
            this.road = road;
            this.served = served;
        }

        /// <summary>본선이 갈라지는 교차로면 판정하고 true. 연결로 안에서 다시 갈라지는 곳은 false.</summary>
        public bool Look(ushort node)
        {
            ushort into = w.Fork(node, 0);
            if (into == 0 || !Trunk(node, into)) return false;
            ushort through = w.Next(node, into);
            Found = Meets.None;
            main.Clear();
            Ramps.Clear();
            Ends.Clear();
            far.Clear();
            Trace(node, into, through);
            for (int k = 0; k < 8; k++)
            {
                ushort s = w.At(node, k);
                if (s != 0 && s != into && s != through && !main.Contains(s) && w.Leaves(s, node)) Enter(s, w.Other(s, node), 0f);
            }
            for (int guard = 0; todo.Count > 0 && guard < Most; guard++)
            {
                var at = todo.Pop();
                Step(at.Key, at.Value, far[at.Key]);
            }
            todo.Clear();
            return true;
        }

        void Enter(ushort seg, ushort node, float before)
        {
            if (!Ramps.Add(seg)) return;
            far[seg] = before + w.Length(seg);
            todo.Push(new KeyValuePair<ushort, ushort>(seg, node));
        }

        /// <summary>연결로 cur 의 끝 교차로에서 무엇을 만나는지.</summary>
        void Step(ushort cur, ushort node, float done)
        {
            if (!w.Fast(cur) || Ordinary(node, cur))
            {
                Ends.Add(node);
                Found |= City(node) ? Meets.Road : Meets.Rest;
                return;
            }
            if (w.Merged(node, cur, out ushort trunk))
            {
                Ends.Add(node);
                if (main.Contains(trunk)) { if (Served()) Found |= Meets.Rest; }
                else if (joined || !Beside(trunk)) Found |= Meets.Highway;
                return;
            }
            if (done > Ramp)
            {
                Ends.Add(node);
                Found |= Meets.Highway;
                return;
            }
            for (int k = 0; k < 8; k++)
            {
                ushort s = w.At(node, k);
                if (s == 0 || s == cur || !w.Leaves(s, node)) continue;
                if (main.Contains(s)) { if (Served()) Found |= Meets.Rest; }
                else Enter(s, w.Other(s, node), done);
            }
        }

        bool Served()
        {
            foreach (ushort s in Ramps)
                if (served(s)) return true;
            return false;
        }

        bool Ordinary(ushort node, ushort cur)
        {
            for (int k = 0; k < 8; k++)
            {
                ushort s = w.At(node, k);
                if (s != 0 && s != cur && !w.Fast(s) && road(s)) return true;
            }
            return false;
        }

        /// <summary>이 교차로의 일반도로가 시내로 이어짐. 작게 닫혀 있고 같은 본선으로만 돌아가면 휴게소 안길이라 false.</summary>
        bool City(ushort node)
        {
            inner.Clear();
            var nodes = new Stack<ushort>();
            nodes.Push(node);
            bool back = false;
            while (nodes.Count > 0)
            {
                ushort n = nodes.Pop();
                for (int k = 0; k < 8; k++)
                {
                    ushort s = w.At(n, k);
                    if (s == 0 || inner.Contains(s) || !road(s)) continue;
                    if (w.Fast(s))
                    {
                        if (Ramps.Contains(s) || !w.Leaves(s, n)) continue;
                        if (!Returns(s, w.Other(s, n))) return true;
                        back = true;
                        continue;
                    }
                    inner.Add(s);
                    if (inner.Count > Inside) return true;
                    nodes.Push(w.Other(s, n));
                }
            }
            return !back;
        }

        /// <summary>이 길을 따라가면 같은 본선에 합쳐짐.</summary>
        bool Returns(ushort seg, ushort node)
        {
            float done = 0f;
            for (int i = 0; i < 64 && done < Ramp; i++)
            {
                if (main.Contains(seg)) return true;
                if (w.Merged(node, seg, out ushort trunk)) return main.Contains(trunk);
                done += w.Length(seg);
                seg = w.Next(node, seg);
                if (seg == 0) return false;
                node = w.Other(seg, node);
            }
            return false;
        }

        /// <summary>이 갈림목으로 들어오는 길이 본선인지: 거슬러 가다 갈라져 나온 길이나 일반도로에서 막 들어온 길이면 연결로.</summary>
        bool Trunk(ushort node, ushort seg)
        {
            float done = 0f;
            node = w.Other(seg, node);
            for (int i = 0; i < 64 && done < 2500f; i++)
            {
                done += w.Length(seg);
                ushort p = w.Before(node, seg);
                if (p == 0) return true; // 맵 끝에서 들어옴
                if (!w.Fast(p)) return done > 1200f;
                if (w.Exits(node, p) > 1 && w.Next(node, p) != seg) return false;
                seg = p;
                node = w.Other(p, node);
            }
            return true;
        }

        /// <summary>본선 구간들: 갈림목 앞 1.5km, 곧은 쪽으로 4km, 거기서 다시 거슬러 온 길(곧은 쪽이 다른 본선에 합쳐질 때).</summary>
        void Trace(ushort node, ushort into, ushort through)
        {
            Back(w.Other(into, node), into, 1500f);
            float done = 0f;
            joined = false;
            ushort seg = through, n = node;
            for (int i = 0; i < 96 && seg != 0 && done < 4000f; i++)
            {
                main.Add(seg);
                done += w.Length(seg);
                n = w.Other(seg, n);
                if (!joined && done < Ramp && w.Merged(n, seg, out ushort trunk) && !main.Contains(trunk) && !Beside(trunk)) joined = true;
                ushort next = w.Next(n, seg);
                if (next == 0 || done >= 4000f) { Back(w.Other(seg, n), seg, done + 1500f); break; }
                seg = next;
            }
        }

        void Back(ushort node, ushort seg, float reach)
        {
            for (int i = 0; i < 128 && seg != 0 && reach > 0f; i++)
            {
                main.Add(seg);
                reach -= w.Length(seg);
                seg = w.Before(node, seg);
                if (seg != 0) node = w.Other(seg, node);
            }
        }

        /// <summary>본선의 맞은편 길(나란하고 반대로 감): 되돌아가는 연결로라 다른 고속도로가 아님.</summary>
        bool Beside(ushort seg)
        {
            w.Ends(seg, out var a, out var b);
            Vector3 mid = (a + b) * 0.5f, go = Flat(b - a);
            foreach (ushort s in main)
            {
                w.Ends(s, out var c, out var d);
                var way = Flat(d - c);
                if (Vector3.Dot(way, go) > -0.7f) continue;
                float len = Flat2(d - c), t = Mathf.Clamp(Vector3.Dot(mid - c, way), 0f, len);
                if (Flat2(c + way * t - mid) < Abreast) return true;
            }
            return false;
        }

        static float Flat2(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            float m = v.magnitude;
            return m > 1e-4f ? v / m : Vector3.zero;
        }
    }
}
