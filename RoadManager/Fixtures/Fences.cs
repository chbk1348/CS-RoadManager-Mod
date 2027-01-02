using System;
using System.Collections.Generic;
using CSModernUX;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Fixtures
{
    /// <summary>시설물 한 덩어리(점 From ~ To, 64m 안팎). 가까운 모양과 먼 모양은 처음 보일 때 만들고 멀어지면 버림.</summary>
    internal sealed class Chunk
    {
        public Vector3[] Run;
        public int From, To;
        public Vector3 Mid;
        public Mesh Near, Far, NearGlass, FarGlass;

        /// <summary>멀어지면 자세한 모양만 버림.</summary>
        public void Coarse()
        {
            foreach (var m in new[] { Near, NearGlass })
                if (m != null) UnityEngine.Object.Destroy(m);
            Near = NearGlass = null;
        }

        public void Free()
        {
            foreach (var m in new[] { Near, Far, NearGlass, FarGlass })
                if (m != null) UnityEngine.Object.Destroy(m);
            Near = Far = NearGlass = FarGlass = null;
        }
    }

    /// <summary>놓은 시설물을 프레임마다 그림. 새 모양은 한 프레임에 몇 덩어리만 만듦. 메인 스레드 전용.</summary>
    internal static class Fences
    {
        /// <summary>자세히 그리는 거리 · 자세한 모양을 버리는 거리 · 그리는 거리 · 만든 모양을 버리는 거리(m) · 한 덩어리의 칸 수 · 프레임마다 만드는 수.</summary>
        const float NearAt = 160f, CoarseAt = 320f, FarAt = 1200f, DropAt = 1800f;
        internal const int Spans = 16;
        const int PerFrame = 4;

        static Material skin, glass;
        static Texture2D atlas;
        static bool failed;

        internal static Chunk[] Split(Fixture f)
        {
            var all = new List<Chunk>();
            foreach (var r in f.Runs)
                for (int i = 0; i < r.Length - 1; i += Spans)
                {
                    int to = Mathf.Min(i + Spans, r.Length - 1);
                    all.Add(new Chunk { Run = r, From = i, To = to, Mid = (r[i] + r[to]) * 0.5f });
                }
            return all.ToArray();
        }

        static bool Load()
        {
            if (skin != null) return true;
            var v = Sweep.Atlas(out int w, out int h);
            var c = new Color32[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                c[i].r = (byte)(v[i] >> 16);
                c[i].g = (byte)(v[i] >> 8);
                c[i].b = (byte)v[i];
                c[i].a = 255;
            }
            atlas = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "시설물 재질", wrapMode = TextureWrapMode.Clamp };
            atlas.SetPixels32(c);
            atlas.Apply(false, true);
            skin = SignModel.Skin(atlas);
            var see = Shader.Find("Sprites/Default");
            if (see != null) glass = new Material(see) { name = "투명 방음판" };
            return true;
        }

        internal static void Draw(Vector3 eye, int layer, MaterialPropertyBlock block)
        {
            var all = FixtureSave.All;
            if (failed || all.Length == 0) return;
            try
            {
                Load();
                Tint();
                int left = PerFrame;
                foreach (var f in all)
                {
                    if (f.Kind == FixKind.Asset) continue; // 게임이 그림
                    f.Chunks ??= Split(f);
                    foreach (var c in f.Chunks) One(f, c, (c.Mid - eye).magnitude, layer, block, ref left);
                }
            }
            catch (Exception e)
            {
                failed = true;
                CSModernLog.Exception(e, "시설물 그리기 · 이 도시에서는 그리지 않음(저장은 그대로)");
            }
        }

        static void One(Fixture f, Chunk c, float d, int layer, MaterialPropertyBlock block, ref int left)
        {
            if (d > FarAt)
            {
                if (d > DropAt && (c.Near != null || c.Far != null)) c.Free();
                return;
            }
            if (d > CoarseAt && c.Near != null) c.Coarse();
            // 가까운 모양이 아직 없으면 먼 모양으로 보이고 있다가 바꿈
            bool near = d < NearAt;
            if (near && c.Near == null && left > 0) { left--; Make(f, c, false); }
            near &= c.Near != null;
            if (!near && c.Far == null)
            {
                if (left <= 0) return;
                left--;
                Make(f, c, true);
            }
            var m = Matrix4x4.TRS(c.Run[c.From], Quaternion.identity, Vector3.one);
            Graphics.DrawMesh(near ? c.Near : c.Far, m, skin, layer, null, 0, block);
            var g = near ? c.NearGlass : c.FarGlass;
            if (g != null && glass != null) Graphics.DrawMesh(g, m, glass, layer, null, 0, null, false, false);
        }

        static void Make(Fixture f, Chunk c, bool rough)
        {
            var s = Sweep.Build(f, c.Run, c.From, c.To, rough, out var g);
            var m = ToMesh(s);
            var clear = g != null && g.T.Count > 0 ? ToMesh(g) : null;
            if (rough) { c.Far = m; c.FarGlass = clear; }
            else { c.Near = m; c.NearGlass = clear; }
        }

        static Mesh ToMesh(Sweep s)
        {
            var m = new Mesh { name = "시설물" };
            m.SetVertices(s.V);
            m.SetNormals(s.N);
            m.SetUVs(0, s.U);
            m.SetTriangles(s.T, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            m.UploadMeshData(true); // 그리기만 하므로 메모리 쪽 사본은 버림
            return m;
        }

        /// <summary>투명판은 빛을 안 받는 재질이라 밤에는 직접 어둡게.</summary>
        static void Tint()
        {
            if (glass == null) return;
            float day = Mathf.Lerp(0.12f, 1f, RenderManager.instance.lightSystem.DayLightIntensity);
            var c = Pal.MapEdge * day;
            c.r *= 0.72f;
            c.g *= 0.86f;
            c.b *= 0.90f;
            c.a = 0.34f;
            glass.color = c;
        }

        /// <summary>모양을 버림(고치거나 지울 때).</summary>
        internal static void Free(Fixture f)
        {
            if (f.Chunks == null) return;
            foreach (var c in f.Chunks) c.Free();
            f.Chunks = null;
        }

        internal static void Reset()
        {
            foreach (var f in FixtureSave.All) Free(f);
            foreach (var o in new UnityEngine.Object[] { skin, glass, atlas })
                if (o != null) UnityEngine.Object.Destroy(o);
            skin = glass = null;
            atlas = null;
            failed = false;
        }
    }
}
