using System.Collections.Generic;
using System.Diagnostics;
using ColossalFramework;
using ColossalFramework.Math;
using CSModernUX;
using UnityEngine;

namespace RoadManager.Traffic
{
    /// <summary>
    /// 상황판이 열린 동안 모든 도로에 입히는 소통 색. 도로마다 따로 그리면 멀리서 느려져 다 못 칠하므로, 960m 네모마다 메시 하나로 묶음(게임의 대중교통 선과 같은 방식).
    /// 보이는 네모만 프레임마다 정한 시간 안에서 다시 만듦. 메인 스레드 전용.
    /// </summary>
    internal static class Layer
    {
        /// <summary>네모 한 변(게임의 64m 칸 수) · 한 줄의 네모 수 · 게임 칸 수.</summary>
        const int Cells = 15, Side = 18, Grid = 270;
        /// <summary>프레임마다 메시를 만드는 시간(ms) · 자료가 빈 구간을 앞뒤로 살피는 길이(m).</summary>
        const float Budget = 2f, Gap = 150f;
        /// <summary>메시 하나의 꼭짓점 한도(Unity 5 는 65,535). shortcut: 960m 네모에 도로가 2천 개쯤 넘으면 남는 도로는 안 칠함, 그런 도시가 나오면 네모를 더 잘게.</summary>
        const int Full = 64000;

        sealed class Tile
        {
            public Mesh Top, Deep;
            public Bounds Box;
            public float Width;
            public int Stamp;
        }

        /// <summary>메시 하나를 만드는 재료. 차례대로 그려지므로 테두리 · 원활 · 서행 · 정체를 따로 모아 이음.</summary>
        sealed class Sheet
        {
            public readonly List<Vector3> At = new();
            public readonly List<Color> Ink = new();
            public readonly List<int>[] Tris = { new(), new(), new(), new() };

            public Mesh Pour(Mesh m)
            {
                if (At.Count == 0)
                {
                    if (m != null) Object.Destroy(m);
                    return null;
                }
                if (m == null)
                {
                    m = new Mesh { name = "소통 색" };
                    m.MarkDynamic();
                }
                else m.Clear();
                for (int i = 1; i < Tris.Length; i++) Tris[0].AddRange(Tris[i]);
                m.SetVertices(At);
                m.SetColors(Ink);
                m.SetTriangles(Tris[0], 0);
                Empty();
                return m;
            }

            public void Empty()
            {
                At.Clear();
                Ink.Clear();
                foreach (var t in Tris) t.Clear();
            }
        }

        static Tile[] tiles;
        static readonly Sheet top = new(), deep = new();
        static readonly Stopwatch clock = new();
        /// <summary>땅 위(가려진 곳은 안 보임) · 터널(땅 위로 비침).</summary>
        static Material open, buried;
        static readonly Color[] ink = new Color[4];

        internal static void Free()
        {
            if (tiles == null) return;
            foreach (var t in tiles)
            {
                if (t.Top != null) Object.Destroy(t.Top);
                if (t.Deep != null) Object.Destroy(t.Deep);
            }
            tiles = null;
        }

        /// <summary>도구의 RenderOverlay 안에서만.</summary>
        internal static void Draw(RenderManager.CameraInfo cam, Color good, Color slow, Color jam)
        {
            if (!Flows.Ready) return;
            if (open == null)
            {
                open = Paint(UnityEngine.Rendering.CompareFunction.LessEqual);
                buried = Paint(UnityEngine.Rendering.CompareFunction.Always);
            }
            // 덧그림은 선형 색으로 받음(게임 OverlayEffect 와 같음)
            ink[0] = MapStroke.Halo(good).linear;
            ink[1] = good.linear;
            ink[2] = slow.linear;
            ink[3] = jam.linear;
            if (tiles == null) Lay();
            float width = Step(MapStroke.Width(2f, 16f));
            clock.Reset();
            clock.Start();
            do
            {
                Tile next = null;
                int worst = 0, at = 0;
                for (int i = 0; i < tiles.Length; i++)
                {
                    var t = tiles[i];
                    int need = t.Stamp == 0 ? 3 : t.Width != width ? 2 : t.Stamp != Flows.Stamp ? 1 : 0;
                    if (need <= worst || !cam.Intersect(t.Box)) continue;
                    worst = need;
                    next = t;
                    at = i;
                }
                if (next == null) break;
                Build(next, at % Side, at / Side, width);
            }
            while (clock.Elapsed.TotalMilliseconds < Budget);
            // 멀수록 살짝 띄워 길바닥과 겹쳐 깜빡이지 않게
            var cc = ToolsModifierControl.cameraController;
            var lift = Matrix4x4.TRS(new Vector3(0f, Mathf.Max(0.5f, (cc != null ? cc.m_currentSize : 500f) * 0.004f), 0f), Quaternion.identity, Vector3.one);
            if (open.SetPass(0))
                foreach (var t in tiles)
                    if (t.Top != null && cam.Intersect(t.Box)) Graphics.DrawMeshNow(t.Top, lift);
            if (buried.SetPass(0))
                foreach (var t in tiles)
                    if (t.Deep != null && cam.Intersect(t.Box)) Graphics.DrawMeshNow(t.Deep, lift);
        }

        static Material Paint(UnityEngine.Rendering.CompareFunction test)
        {
            var m = new Material(Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave };
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            m.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            m.SetInt("_ZWrite", 0);
            m.SetInt("_ZTest", (int)test);
            return m;
        }

        static void Lay()
        {
            tiles = new Tile[Side * Side];
            const float size = Cells * 64f;
            for (int i = 0; i < tiles.Length; i++)
            {
                var mid = new Vector3((i % Side + 0.5f - Side * 0.5f) * size, 512f, (i / Side + 0.5f - Side * 0.5f) * size);
                // 도로는 가운데가 든 칸에 들어 있어 끝이 네모 밖으로 나옴
                tiles[i] = new Tile { Box = new Bounds(mid, new Vector3(size + 300f, 1400f, size + 300f)) };
            }
        }

        /// <summary>굵기를 몇 단계로 끊음: 조금 확대할 때마다 다시 만들지 않게.</summary>
        internal static float Step(float w) => 2f * Mathf.Pow(1.25f, Mathf.Round(Mathf.Log(Mathf.Max(2f, w) / 2f, 1.25f)));

        static void Build(Tile t, int tx, int tz, float width)
        {
            t.Stamp = Flows.Stamp;
            t.Width = width;
            // 앞 네모를 만들다 던졌으면 남아 있음
            top.Empty();
            deep.Empty();
            var net = Singleton<NetManager>.instance;
            var b = net.m_segments.m_buffer;
            bool left = Singleton<SimulationManager>.instance.m_metaData.m_invertTraffic == SimulationMetaData.MetaBool.True;
            for (int z = tz * Cells; z < (tz + 1) * Cells; z++)
                for (int x = tx * Cells; x < (tx + 1) * Cells; x++)
                {
                    int id = net.m_segmentGrid[z * Grid + x];
                    for (int guard = 0; id != 0 && guard < b.Length; guard++, id = b[id].m_nextGridSegment)
                    {
                        if (top.At.Count > Full || deep.At.Count > Full) break;
                        // 훑은 뒤에 지우거나 바꾼 도로는 넘김
                        if (!Flows.Road(ref b[id])) continue;
                        for (int k = 0; k < 2; k++)
                            if (Flows.Runs(id * 2 + k)) Strip(id * 2 + k, width, left);
                    }
                }
            t.Top = top.Pour(t.Top);
            t.Deep = deep.Pour(t.Deep);
        }

        // ---------------- 이어진 길

        static ushort Node(int slot, bool head)
        {
            ref var s = ref Singleton<NetManager>.instance.m_segments.m_buffer[slot >> 1];
            return (slot & 1) == 0 == head ? s.m_endNode : s.m_startNode;
        }

        /// <summary>칸의 앞 끝(head) · 뒤 끝에서 차가 가는 쪽(xz).</summary>
        static Vector3 Going(int slot, bool head)
        {
            ref var s = ref Singleton<NetManager>.instance.m_segments.m_buffer[slot >> 1];
            Vector3 d = (slot & 1) == 0 == head ? s.m_endDirection : s.m_startDirection;
            d.y = 0f;
            return head ? -d.normalized : d.normalized;
        }

        /// <summary>앞(head) · 뒤로 가장 곧게 이어지는 칸. 60° 넘게 꺾이면 없음(-1).</summary>
        static int Next(int slot, bool head)
        {
            var net = Singleton<NetManager>.instance;
            ushort node = Node(slot, head);
            var go = Going(slot, head);
            int best = -1;
            float most = 0.5f;
            for (int i = 0; i < 8; i++)
            {
                ushort s = net.m_nodes.m_buffer[node].GetSegment(i);
                if (s == 0 || s == slot >> 1) continue;
                int to = Speeds.Slot(s, net.m_segments.m_buffer[s].m_startNode == node == head);
                float dot = Vector3.Dot(go, Going(to, !head));
                if (dot <= most || !Flows.Runs(to)) continue;
                most = dot;
                best = to;
            }
            return best;
        }

        /// <summary>칠할 색: 차가 적어 모르는 구간은 원활. 앞뒤가 모두 막힌 길이면 그 사이도 막힌 것으로 이어 칠함.</summary>
        static Flow Shown(int slot)
        {
            var f = Flows.State(slot);
            if (f != Flow.None) return f;
            var ahead = Seen(slot, true);
            return ahead < Flow.Slow ? Flow.Good : Between(ahead, Seen(slot, false));
        }

        internal static Flow Between(Flow a, Flow b) => a < Flow.Slow || b < Flow.Slow ? Flow.Good : a < b ? a : b;

        static Flow Seen(int slot, bool head)
        {
            var b = Singleton<NetManager>.instance.m_segments.m_buffer;
            float far = 0f;
            for (int i = 0; i < 16 && far < Gap; i++)
            {
                slot = Next(slot, head);
                if (slot < 0) return Flow.None;
                var f = Flows.State(slot);
                if (f != Flow.None) return f;
                far += b[slot >> 1].m_averageLength;
            }
            return Flow.None;
        }

        // ---------------- 띠

        /// <summary>왕복 도로에서 방향마다 제 차로 쪽으로 비키는 거리(가는 쪽 오른쪽이 +). 멀리서 굵어져도 두 방향이 겹치지 않게.</summary>
        static float Shift(int slot, float width, bool left)
        {
            if (!Flows.Runs(slot ^ 1) || Singleton<NetManager>.instance.m_segments.m_buffer[slot >> 1].Info is not { } info) return 0f;
            float r = Mathf.Max(info.m_halfWidth * 0.35f, width * 0.55f);
            return left ? -r : r;
        }

        /// <summary>두 길이 만나는 자리의 오른쪽. 두 길에서 같은 값이 나와 끝이 꼭 맞음.</summary>
        internal static Vector3 Right(Vector3 into, Vector3 from)
        {
            var go = into + from;
            return new Vector3(go.z, 0f, -go.x).normalized;
        }

        /// <summary>곧은 토막 수: 굽은 만큼(m).</summary>
        internal static int Spans(Bezier3 c)
        {
            float bend = Mathf.Max((c.b - Vector3.Lerp(c.a, c.d, 1f / 3f)).magnitude, (c.c - Vector3.Lerp(c.a, c.d, 2f / 3f)).magnitude);
            return Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(bend * 3f)), 1, 12);
        }

        static void Strip(int slot, float width, bool left)
        {
            var net = Singleton<NetManager>.instance;
            ref var s = ref net.m_segments.m_buffer[slot >> 1];
            ref var from = ref net.m_nodes.m_buffer[s.m_startNode];
            ref var to = ref net.m_nodes.m_buffer[s.m_endNode];
            var c = new Bezier3 { a = from.m_position, d = to.m_position };
            NetSegment.CalculateMiddlePoints(c.a, s.m_startDirection, c.d, s.m_endDirection, (from.m_flags & NetNode.Flags.Middle) != 0, (to.m_flags & NetNode.Flags.Middle) != 0, out c.b, out c.c);
            if ((slot & 1) != 0) c = c.Invert();
            // 끝을 옆 구간과 함께 정해 꺾인 곳 · 폭이 바뀌는 곳에서도 끊기지 않게
            float own = Shift(slot, width, left);
            Vector3 a = End(slot, false, own, width, left, out float ra), d = End(slot, true, own, width, left, out float rd);
            c.a += a * ra;
            c.b += a * ra;
            c.c += d * rd;
            c.d += d * rd;
            int n = Spans(c);
            bool under = s.Info.m_netAI.IsUnderground();
            // 터널은 띠를 하나 걸러 빼 점선으로(양 끝은 칠해지게 홀수)
            if (under) n = Mathf.Max(n, Mathf.CeilToInt(s.m_averageLength / Mathf.Max(12f, width * 3f))) | 1;
            var sheet = under ? deep : top;
            int f = (int)Shown(slot);
            Band(sheet, c, a, d, n, under, width * 0.5f * MapStroke.HaloWidth(1f), 0);
            Band(sheet, c, a, d, n, under, width * 0.5f, f);
        }

        static Vector3 End(int slot, bool head, float own, float width, bool left, out float shift)
        {
            var go = Going(slot, head);
            int near = Next(slot, head);
            shift = near < 0 ? own : (own + Shift(near, width, left)) * 0.5f;
            return Right(go, near < 0 ? go : Going(near, !head));
        }

        static void Band(Sheet sheet, Bezier3 c, Vector3 first, Vector3 last, int n, bool dashed, float half, int color)
        {
            int at = sheet.At.Count;
            var tris = sheet.Tris[color];
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n;
                var side = first;
                if (i == n) side = last;
                else if (i > 0)
                {
                    var go = c.Tangent(t);
                    side = Right(go, go);
                }
                var p = c.Position(t);
                sheet.At.Add(p - side * half);
                sheet.At.Add(p + side * half);
                sheet.Ink.Add(ink[color]);
                sheet.Ink.Add(ink[color]);
                if (i == n || dashed && (i & 1) != 0) continue;
                int v = at + i * 2;
                tris.Add(v);
                tris.Add(v + 2);
                tris.Add(v + 1);
                tris.Add(v + 1);
                tris.Add(v + 2);
                tris.Add(v + 3);
            }
        }
    }
}
