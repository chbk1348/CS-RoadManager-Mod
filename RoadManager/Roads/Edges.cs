using System;
using System.Diagnostics;
using CSModernUX;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>
    /// 도로 옆 검은 테두리 지우기. 테두리는 높이가 한 칸에서 뚝 바뀌는 곳의 땅 방향이 도로 그림자로 번진 것이라,
    /// 게임이 땅 그림을 그린 뒤 그런 칸의 방향만 평평하게 고쳐 적음. 땅의 높이와 세이브는 건드리지 않음.
    /// </summary>
    internal sealed class Edges : ITerrainManager
    {
        const int Side = 9, Cells = 120, Edge = Side * Cells;

        /// <summary>한 프레임에 쓰는 시간(ms).</summary>
        const double Budget = 2.5;

        struct Area
        {
            public int MinX, MinZ, MaxX, MaxZ;
            public bool Any;

            public void Add(int minX, int minZ, int maxX, int maxZ)
            {
                MinX = Any ? Math.Min(MinX, minX) : minX;
                MinZ = Any ? Math.Min(MinZ, minZ) : minZ;
                MaxX = Any ? Math.Max(MaxX, maxX) : maxX;
                MaxZ = Any ? Math.Max(MaxZ, maxZ) : maxZ;
                Any = true;
            }
        }

        // 시뮬레이션 스레드가 넣고 메인 스레드가 꺼냄
        static readonly Area[] waiting = new Area[Side * Side];
        static readonly object gate = new();
        static volatile bool live;
        static bool hooked;

        // 지금 고치는 조각
        static int at = -1, x0, x1, z, z1;
        static bool detail, changed;
        static float[][] rows = { new float[520], new float[520], new float[520], new float[520] };
        static readonly Stopwatch clock = new();

        public static void Start()
        {
            if (!hooked) TerrainManager.RegisterTerrainManager(new Edges()); // 빼는 함수가 없어 한 번만 넣고 live 로 켜고 끔
            hooked = true;
            live = true;
            if (Setting.Current.CleanEdges) All();
        }

        public static void Clear()
        {
            live = false;
            at = -1;
            lock (gate) Array.Clear(waiting, 0, waiting.Length);
        }

        /// <summary>모든 땅을 다시 봄(도시를 열 때, 설정을 바꿀 때).</summary>
        public static void All()
        {
            if (!live) return;
            at = -1;
            lock (gate)
                for (int i = 0; i < waiting.Length; i++) waiting[i].Add(0, 0, Edge, Edge);
        }

        void ITerrainManager.TerrainUpdated(TerrainArea heightArea, TerrainArea surfaceArea, TerrainArea zoneArea) { }

        void ITerrainManager.AfterTerrainUpdate(TerrainArea heightArea, TerrainArea surfaceArea, TerrainArea zoneArea)
        {
            if (!live || !Setting.Current.CleanEdges) return;
            Queue(heightArea);
            Queue(surfaceArea);
        }

        static void Queue(TerrainArea a)
        {
            if (a.m_minX > a.m_maxX || a.m_minZ > a.m_maxZ) return;
            lock (gate)
                for (int pz = 0; pz < Side; pz++)
                    for (int px = 0; px < Side; px++)
                        if (Span(px, a.m_minX, a.m_maxX, true, out _, out _) && Span(pz, a.m_minZ, a.m_maxZ, true, out _, out _))
                            waiting[pz * Side + px].Add(a.m_minX, a.m_minZ, a.m_maxX, a.m_maxZ);
        }

        /// <summary>조각 그림에 들어가는 점의 처음과 끝. 옆 조각과 이어지게 가장자리를 조금 더 그리는 게임의 방식 그대로.</summary>
        internal static bool Span(int patch, int min, int max, bool fine, out int from, out int to)
        {
            int scale = fine ? 4 : 1, rim = fine ? 16 : 4;
            from = Math.Max(patch * Cells * scale - rim, Math.Max(min, 0) * scale);
            to = Math.Min((patch + 1) * Cells * scale + rim - 1, Math.Min(max, Edge) * scale);
            return from <= to;
        }

        /// <summary>그림에서의 점 번호.</summary>
        internal static int Dot(int patch, int i, bool fine) => fine ? i + 16 - patch * 480 : i + 4 - patch * 120;

        /// <summary>b 에서 c 로 내려가는 높이. 앞뒤 칸의 기울기와 0 사이를 벗어난 만큼은 뚝 떨어진 턱으로 보고 뺌.</summary>
        internal static float Drop(float a, float b, float c, float d)
        {
            float here = b - c, before = a - b, after = c - d;
            float low = Math.Min(0f, Math.Min(before, after)), high = Math.Max(0f, Math.Max(before, after));
            return here < low ? low : here > high ? high : here;
        }

        /// <summary>메인 스레드, 프레임마다. 정한 시간만큼만 함.</summary>
        public static void Step()
        {
            if (!live || !TerrainManager.exists) return;
            var terrain = TerrainManager.instance;
            clock.Reset();
            clock.Start();
            try
            {
                while (clock.Elapsed.TotalMilliseconds < Budget)
                {
                    if (at < 0 && !Next(terrain)) return;
                    var patch = terrain.m_patches[at];
                    if (patch.m_rndDetailIndex != 0 != detail)
                    {
                        // 고치는 사이에 그림 크기가 바뀜: 처음부터 다시
                        lock (gate) waiting[at].Add(0, 0, Edge, Edge);
                        at = -1;
                        continue;
                    }
                    Row(terrain, patch);
                    if (++z <= z1)
                    {
                        var first = rows[0];
                        rows[0] = rows[1];
                        rows[1] = rows[2];
                        rows[2] = rows[3];
                        rows[3] = first;
                        Read(terrain, first, z + 2);
                        continue;
                    }
                    if (changed) patch.m_surfaceMapA.Apply(false);
                    at = -1;
                }
            }
            catch (Exception e)
            {
                Clear();
                CSModernLog.Exception(e, "도로 옆 테두리 지우기 · 이 도시에서는 멈춤");
            }
        }

        /// <summary>카메라에서 가까운 조각부터. 게임이 아직 다시 그리지 않은 조각은 덮어써지므로 미룸.</summary>
        static bool Next(TerrainManager terrain)
        {
            var eye = RenderManager.instance.CurrentCameraInfo;
            var from = eye != null ? eye.m_position : Vector3.zero;
            float best = float.MaxValue;
            Area area;
            lock (gate)
            {
                for (int i = 0; i < waiting.Length; i++)
                {
                    if (!waiting[i].Any) continue;
                    var dirty = terrain.m_patches[i].m_surfaceModified;
                    if (dirty.m_minX <= dirty.m_maxX) continue;
                    float dx = (i % Side + 0.5f) * 1920f - 8640f - from.x, dz = (i / Side + 0.5f) * 1920f - 8640f - from.z;
                    if (dx * dx + dz * dz >= best) continue;
                    best = dx * dx + dz * dz;
                    at = i;
                }
                if (at < 0) return false;
                area = waiting[at];
                waiting[at] = default;
            }
            detail = terrain.m_patches[at].m_rndDetailIndex != 0;
            changed = false;
            if (!Span(at % Side, area.MinX, area.MaxX, detail, out x0, out x1) || !Span(at / Side, area.MinZ, area.MaxZ, detail, out z, out z1))
            {
                at = -1;
                return true;
            }
            for (int i = 0; i < 4; i++) Read(terrain, rows[i], z - 1 + i);
            return true;
        }

        /// <summary>한 줄의 높이. 점마다 옆 칸이 필요해 앞으로 하나, 뒤로 둘 더 읽음.</summary>
        static void Read(TerrainManager terrain, float[] to, int row)
        {
            int last = detail ? Edge * 4 : Edge;
            row = Math.Max(0, Math.Min(last, row));
            var raw = terrain.FinalHeights;
            for (int x = x0 - 1; x <= x1 + 2; x++)
            {
                int i = Math.Max(0, Math.Min(last, x));
                to[x - x0 + 1] = detail ? terrain.GetDetailHeight(i, row) : raw[row * (Edge + 1) + i];
            }
        }

        static void Row(TerrainManager terrain, TerrainPatch patch)
        {
            float[] a = rows[0], b = rows[1], c = rows[2], d = rows[3];
            bool on = Setting.Current.CleanEdges;
            float scale = detail ? 2f / 1024f : 2f / 4096f;
            int py = Dot(at / Side, z, detail), left = Dot(at % Side, x0, detail);
            for (int i = 1; i <= x1 - x0 + 1; i++)
            {
                float rawX = b[i] - b[i + 1] + (c[i] - c[i + 1]), rawZ = b[i] - c[i] + (b[i + 1] - c[i + 1]);
                if (rawX == 0f && rawZ == 0f) continue;
                float x = Drop(b[i - 1], b[i], b[i + 1], b[i + 2]) + Drop(c[i - 1], c[i], c[i + 1], c[i + 2]);
                float y = Drop(a[i], b[i], c[i], d[i]) + Drop(a[i + 1], b[i + 1], c[i + 1], d[i + 1]);
                if (x == rawX && y == rawZ) continue; // 게임이 그린 그대로 맞음
                // 껐을 때는 고쳤던 점만 게임의 값으로 되돌림
                var n = new Vector3((on ? x : rawX) * scale, 1f, (on ? y : rawZ) * scale).normalized;
                var color = patch.m_surfaceMapA.GetPixel(left + i - 1, py);
                color.b = n.x * (127f / 255f) + 127f / 255f;
                color.a = n.z * (127f / 255f) + 127f / 255f;
                patch.m_surfaceMapA.SetPixel(left + i - 1, py, color);
                changed = true;
            }
        }

        internal static string SelfCheck()
        {
            if (Drop(100, 100, 60, 60) != 0f || Drop(60, 60, 100, 100) != 0f) return "턱이 남음";
            if (Drop(30, 20, 10, 0) != 10f || Drop(0, 10, 20, 30) != -10f) return "비탈이 깎임";
            if (Drop(100, 90, 40, 30) != 10f || Drop(100, 100, 98, 90) != 2f) return "비탈 속의 턱";
            foreach (bool fine in new[] { false, true })
            {
                int size = fine ? 512 : 128;
                for (int p = 0; p < Side; p++)
                {
                    if (!Span(p, 0, Edge, fine, out int from, out int to)) return "빈 조각 " + p;
                    int first = Dot(p, from, fine), last = Dot(p, to, fine);
                    if (first < 0 || last >= size || p > 0 && first != 0 || p < Side - 1 && last != size - 1) return $"그림 자리 {p} {first} {last}";
                    if (to - from + 4 > rows[0].Length) return "줄이 모자람";
                }
            }
            return Span(0, 200, 210, true, out _, out _) || !Span(1, 200, 210, true, out int a, out int b) || a != 800 || b != 840 ? "고친 자리" : null;
        }
    }
}
