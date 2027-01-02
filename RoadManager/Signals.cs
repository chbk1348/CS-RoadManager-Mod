using System;
using System.Collections.Generic;
using System.IO;
using ColossalFramework;
using CSModernUX;
using UnityEngine;

namespace RoadManager
{
    /// <summary>
    /// 도로 차로 소품 가운데 게임 신호등을 우리 모델 둘(팔기둥 · 보행기둥)로 바꿈. 신호 상태는 게임이 소품 색으로 넘기고 게임 신호등 셰이더가 등을 켬(모델의 _ACIMap 이 등 종류를 정함).
    /// 게임이 고속도로에 세우는 유럽식 파란 표지도 숨김(사용자 결정: 안내판은 직접 세운 것만).
    /// 도로 정보만 바꾸므로 세이브에 남는 것이 없음. 모델: _design/Road-Signal/roadsignal.py. 메인 스레드 전용.
    /// </summary>
    internal static class Signals
    {
        internal enum Role { None, Arm, Ped, ArmTurned, Hide }

        struct Swap
        {
            public NetLaneProps.Prop Prop;
            public PropInfo Was, WasFinal;
            public float Angle, Offset;
            public Vector3 At;
        }

        /// <summary>기둥이 여럿인 쪽에서 뒤의 것이 정지선(구간 끝)에서 물러나도 되는 거리(m). 맨 앞의 것은 정지선 옆에 둠.</summary>
        const float Back = 4f;

        /// <summary>자세한 모델을 그리는 거리의 상한(m). 삼각형이 1만 개쯤이라 게임 기본(보이는 거리의 1/4)보다 멀어지지 않게.</summary>
        const float NearMax = 140f;

        static readonly List<Swap> swaps = new();
        static readonly List<UnityEngine.Object> made = new();
        static GameObject holder;
        static PropInfo arm, ped, source;

        /// <summary>
        /// 소품 이름 → 우리 모델. 어느 자리에 팔이 오는지는 게임 신호등의 놓임을 따름: 01 Mirror · 02 = 차도 위로 팔, 01 · 02 Mirror = 보행등만, 보행 신호등 자리는 반대로 돌려 팔(일방통행이면 보행등).
        /// 두 도로(Network Extensions 의 넓은 길)는 신호등이 겹쳐 한쪽을 숨김.
        /// </summary>
        internal static Role RoleOf(string prop, string road)
        {
            switch (prop)
            {
                case "Motorway Sign":
                case "Motorway Overroad Signs":
                case "Narrow Motorway Overroad Signs":
                    return Role.Hide;
                case "Traffic Light 01":
                case "Traffic Light European 01":
                case "Traffic Light 02 Mirror":
                case "Traffic Light European 02 Mirror":
                    return Role.Ped;
                case "Traffic Light 01 Mirror":
                case "Traffic Light European 01 Mirror":
                case "Traffic Light 02":
                case "Traffic Light European 02":
                    return road.Contains("WideAvenue") ? Role.Hide : Role.Arm;
                case "Traffic Light Pedestrian":
                case "Traffic Light Pedestrian European":
                    return road.Contains("FourDevidedLaneAvenue") ? Role.Hide : road.IndexOf("oneway", StringComparison.OrdinalIgnoreCase) >= 0 ? Role.Ped : Role.ArmTurned;
            }
            // 'Japanese Traffic Lights' 모드가 먼저 바꿔 둔 자리(각도는 그 모드가 이미 돌림)
            return prop.StartsWith("809633246.JPTLmain") ? Role.Ped : prop.StartsWith("809633246.JPTLsub") ? Role.Arm : Role.None;
        }

        public static void Apply()
        {
            source = PrefabCollection<PropInfo>.FindLoaded("Traffic Light 01") ?? PrefabCollection<PropInfo>.FindLoaded("Traffic Light European 01");
            if (source == null || source.m_material == null)
            {
                CSModernLog.Error("게임 신호등 소품을 찾지 못해 원래 신호등으로 둬요");
                return;
            }
            holder = new GameObject("RoadManager Props");
            holder.SetActive(false);
            arm = NewProp("도로 신호등 팔기둥");
            ped = NewProp("도로 신호등 보행기둥");
            Dress();
            int roads = 0, pulled = 0, signs = 0;
            float farthest = 0f;
            string farRoad = null;
            for (uint i = 0, n = (uint)PrefabCollection<NetInfo>.LoadedCount(); i < n; i++)
            {
                var info = PrefabCollection<NetInfo>.GetLoaded(i);
                if (info == null || info.m_lanes == null) continue;
                int before = swaps.Count;
                foreach (var lane in info.m_lanes)
                {
                    if (lane?.m_laneProps?.m_props == null) continue;
                    // 시작 쪽 · 끝 쪽에서 가장 앞에 선 신호등까지의 거리
                    float start = float.MaxValue, end = float.MaxValue;
                    foreach (var p in lane.m_laneProps.m_props)
                        if (p?.m_finalProp != null && RoleOf(p.m_finalProp.name, info.name) is not (Role.None or Role.Hide))
                        {
                            float back = From(p.m_segmentOffset, p.m_position.z);
                            if (p.m_segmentOffset < 0f) start = Mathf.Min(start, back);
                            else end = Mathf.Min(end, back);
                        }
                    foreach (var p in lane.m_laneProps.m_props)
                        if (p?.m_finalProp != null)
                        {
                            if (p.m_finalProp.name.Contains("Motorway")) signs++;
                            float was = Replace(p, RoleOf(p.m_finalProp.name, info.name), p.m_segmentOffset < 0f ? start : end);
                            if (was > 0f) pulled++;
                            if (was > farthest) { farthest = was; farRoad = info.name; }
                        }
                }
                if (swaps.Count > before) roads++;
            }
            string far = pulled == 0 ? "" : $" · 정지선에서 물러난 {pulled}곳을 당김(가장 먼 것 {farthest:0.#}m, {farRoad})";
            CSModernLog.Info($"{(Setting.Current.Korean ? "한국형" : "일본형")} 신호등: 도로 {roads}종의 소품 자리 {swaps.Count}곳을 바꾸거나 숨김(고속도로 기본 표지 {signs}곳)" + far);
        }

        /// <summary>first = 이쪽에서 가장 앞에 선 신호등의 거리. 돌려주는 값 = 당겼으면 원래 거리(m), 아니면 0.</summary>
        static float Replace(NetLaneProps.Prop p, Role role, float first)
        {
            if (role == Role.None) return 0f;
            swaps.Add(new Swap { Prop = p, Was = p.m_prop, WasFinal = p.m_finalProp, Angle = p.m_angle, Offset = p.m_segmentOffset, At = p.m_position });
            p.m_prop = p.m_finalProp = role == Role.Hide ? null : role == Role.Ped ? ped : arm;
            if (role == Role.Hide) return 0f;
            if (role == Role.ArmTurned) p.m_angle += 180f;
            return p.m_repeatDistance > 0f ? 0f : Pull(ref p.m_segmentOffset, ref p.m_position.z, first); // 되풀이해 놓는 것은 당기면 길 밖으로 나감
        }

        /// <summary>구간 끝에서 물러난 거리(m, 교차로 쪽으로 나갔으면 음수). offset = −1(시작) ~ 1(끝), z = 거기서 더 간 거리. 구간 가운데의 것은 교차로 신호등이 아니라 아주 큰 값.</summary>
        static float From(float offset, float z)
        {
            const float Usual = 60f; // 끝에 딱 맞추지 않은 자리는 구간 길이에 따라 달라져 흔한 길이로 봄
            return Mathf.Abs(offset) < 0.5f ? float.MaxValue : (1f - Mathf.Abs(offset)) * 0.5f * Usual - z * Mathf.Sign(offset);
        }

        /// <summary>맨 앞의 것(first)을 정지선 옆으로 당기고, 나머지는 겹치지 않게 그만큼씩만(Back 까지) 따라감. 교차로 쪽으로 나간 것은 둠.</summary>
        static float Pull(ref float offset, ref float z, float first)
        {
            float was = From(offset, z), to = Mathf.Min(was - Mathf.Max(0f, first), Back);
            if (was == float.MaxValue || was <= to) return 0f;
            float end = Mathf.Sign(offset);
            offset = end;
            z = -to * end;
            return was;
        }

        /// <summary>나라를 바꿈: 도로는 그대로 두고 두 소품의 모델만 갈아입힘.</summary>
        public static void Restyle()
        {
            if (arm == null) return;
            try
            {
                Dress();
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "신호등 모양 바꾸기 · 원래 신호등으로 둠");
                Restore();
            }
        }

        public static void Restore()
        {
            foreach (var s in swaps)
            {
                s.Prop.m_prop = s.Was;
                s.Prop.m_finalProp = s.WasFinal;
                s.Prop.m_angle = s.Angle;
                s.Prop.m_segmentOffset = s.Offset;
                s.Prop.m_position = s.At;
            }
            swaps.Clear();
            foreach (var p in new[] { arm, ped })
                if (p != null) UnityEngine.Object.Destroy(p.m_generatedInfo);
            arm = ped = source = null;
            Free();
            if (holder != null) UnityEngine.Object.Destroy(holder);
            holder = null;
        }

        /// <summary>게임은 목록에 오른 소품의 남은 묶음만 그려 줌 — 우리 소품은 목록에 없어(세이브 · 소품 찾기에 안 나오게) 직접 그림.</summary>
        public static void Flush()
        {
            if (arm == null) return;
            var cam = Singleton<RenderManager>.instance.CurrentCameraInfo;
            if (cam == null) return;
            if (arm.m_lodCount != 0) PropInstance.RenderLod(cam, arm);
            if (ped.m_lodCount != 0) PropInstance.RenderLod(cam, ped);
        }

        // ---- 소품 · 모델

        static PropInfo NewProp(string name)
        {
            var go = new GameObject(name) { layer = source.gameObject.layer };
            go.transform.parent = holder.transform;
            var p = go.AddComponent<PropInfo>();
            p.m_class = source.m_class;
            p.m_generatedInfo = ScriptableObject.CreateInstance<PropInfoGen>();
            p.m_generatedInfo.name = name;
            p.m_generatedInfo.m_size = new Vector3(4f, 7f, 4f);
            p.m_generatedInfo.m_triangleArea = source.m_generatedInfo != null ? source.m_generatedInfo.m_triangleArea : 0f;
            p.m_useColorVariations = false;
            p.m_color0 = p.m_color1 = p.m_color2 = p.m_color3 = Color.white;
            p.m_illuminationOffRange = source.m_illuminationOffRange;
            p.m_prefabDataLayer = source.m_prefabDataLayer;
            p.m_effectLayer = -1;
            p.m_hasRenderer = true;
            p.m_lodLocations = new Vector4[16];
            p.m_lodObjectIndices = new Vector4[16];
            p.m_lodColors = new Vector4[16];
            p.m_lodMin = Vector3.one * 100000f;
            p.m_lodMax = Vector3.one * -100000f;
            p.m_prefabInitialized = true;
            return p;
        }

        static void Dress()
        {
            string cc = Setting.Current.Korean ? "kr" : "jp", dir = Path.Combine(CSModernModBase.Folder() ?? throw new IOException("모드 폴더를 찾지 못함"), "Models");
            var parts = Parse(File.ReadAllBytes(Path.Combine(dir, cc + ".bin")));
            // 읽기에 실패하면 지금 모델이 남도록 새 것을 다 만든 뒤 옛것을 지움
            var old = made.ToArray();
            made.Clear();
            Texture2D rgb, xys, aci;
            Mesh[] m;
            Material look;
            try
            {
                rgb = Picture(Path.Combine(dir, cc + ".png"), false);
                xys = Picture(Path.Combine(dir, cc + "_xys.png"), true);
                aci = Picture(Path.Combine(dir, cc + "_aci.png"), true);
                look = Keep(new Material(source.m_material) { name = "도로 신호등 " + cc, color = Color.white, mainTexture = rgb });
                look.SetTexture("_XYSMap", xys);
                look.SetTexture("_ACIMap", aci);
                m = Array.ConvertAll(parts, Build);
            }
            catch
            {
                Free();
                made.AddRange(old);
                throw;
            }
            Wear(arm, m[0], m[2], look, rgb, xys, aci);
            Wear(ped, m[1], m[3], look, rgb, xys, aci);
            foreach (var o in old)
                if (o != null) UnityEngine.Object.Destroy(o);
        }

        static void Wear(PropInfo p, Mesh near, Mesh far, Material look, Texture2D rgb, Texture2D xys, Texture2D aci)
        {
            p.m_lodCount = 0;
            p.m_mesh = near;
            p.m_lodMesh = far;
            p.m_material = p.m_lodMaterial = look;
            p.m_lodMaterialCombined = null;
            p.m_lodMeshCombined1 = p.m_lodMeshCombined4 = p.m_lodMeshCombined8 = p.m_lodMeshCombined16 = null;
            p.InitMeshData(new Rect(0f, 0f, 1f, 1f), rgb, xys, aci);
            Keep(p.m_lodMaterialCombined);
            Keep(p.m_lodMeshCombined1);
            Keep(p.m_lodMeshCombined4);
            Keep(p.m_lodMeshCombined8);
            Keep(p.m_lodMeshCombined16);
            p.RefreshLevelOfDetail();
            p.m_lodRenderDistance = Mathf.Min(p.m_lodRenderDistance, NearMax);
            near.UploadMeshData(true);
        }

        static T Keep<T>(T o) where T : UnityEngine.Object
        {
            made.Add(o);
            return o;
        }

        static void Free()
        {
            foreach (var o in made)
                if (o != null) UnityEngine.Object.Destroy(o);
            made.Clear();
        }

        static Texture2D Picture(string file, bool linear)
        {
            var t = Keep(new Texture2D(2, 2, TextureFormat.RGB24, true, linear) { name = Path.GetFileName(file), wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 });
            if (!t.LoadImage(File.ReadAllBytes(file))) throw new IOException(file);
            t.Compress(true);
            t.Apply(true, true);
            return t;
        }

        internal struct Part
        {
            public Vector3[] At, Normal;
            public Vector2[] Uv;
            public int[] Tris;
        }

        /// <summary>모델 파일: 부분 넷(팔기둥 · 보행기둥 · 원거리 팔기둥 · 원거리 보행기둥).</summary>
        internal static Part[] Parse(byte[] data)
        {
            using var r = new BinaryReader(new MemoryStream(data));
            var parts = new Part[r.ReadInt32()];
            if (parts.Length != 4) throw new IOException("신호등 모델 부분 수 " + parts.Length);
            for (int k = 0; k < parts.Length; k++)
            {
                int nv = r.ReadInt32(), ni = r.ReadInt32();
                var p = new Part { At = new Vector3[nv], Normal = new Vector3[nv], Uv = new Vector2[nv], Tris = new int[ni] };
                for (int i = 0; i < nv; i++)
                {
                    p.At[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    p.Normal[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    p.Uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                }
                for (int i = 0; i < ni; i++) p.Tris[i] = r.ReadInt32();
                parts[k] = p;
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new IOException("신호등 모델 길이가 안 맞음");
            return parts;
        }

        static Mesh Build(Part p)
        {
            var m = Keep(new Mesh { name = "도로 신호등", vertices = p.At, normals = p.Normal, uv = p.Uv, triangles = p.Tris });
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>자가 검사(문제 없으면 null): 소품 자리 고르기 · 모델 파일(번호 · 크기 · 등이 보는 쪽과 차례).</summary>
        internal static string SelfCheck(string models)
        {
            if (RoleOf("Traffic Light 01", "Basic Road") != Role.Ped || RoleOf("Traffic Light 02", "Basic Road") != Role.Arm || RoleOf("Traffic Light 02", "WideAvenue") != Role.Hide) return "차량등 자리";
            if (RoleOf("Traffic Light Pedestrian", "Basic Road") != Role.ArmTurned || RoleOf("Traffic Light Pedestrian", "Oneway Road") != Role.Ped || RoleOf("Traffic Light Pedestrian European", "Large OneWay") != Role.Ped) return "보행등 자리";
            if (RoleOf("809633246.JPTLsubNormalL_Data", "Basic Road") != Role.Arm || RoleOf("Street Light", "Basic Road") != Role.None) return "다른 소품";
            if (RoleOf("Motorway Sign", "Highway") != Role.Hide || RoleOf("Narrow Motorway Overroad Signs", "Highway") != Role.Hide) return "고속도로 기본 표지";
            // 끝 · 시작 쪽 모두 맨 앞의 것이 정지선 옆에 오고, 교차로 쪽으로 나간 것과 가운데 것은 둠
            float Pulled(float offset, float z, float first)
            {
                Pull(ref offset, ref z, first);
                return offset * 1000f + z;
            }
            if (Pulled(1f, -10f, 10f) != 1000f || Pulled(-1f, 1.5f, 1.5f) != -1000f || Pulled(0.7f, 0f, From(0.7f, 0f)) != 1000f) return "신호등을 정지선 옆으로";
            if (Pulled(1f, -3f, 1f) != 998f || Pulled(-1f, 12f, 1f) != -996f || Pulled(1f, -6f, -1f) != 996f) return "같은 쪽의 뒤 신호등";
            if (Pulled(1f, 2f, -2f) != 1002f || Pulled(1f, -3f, -1f) != 997f || Pulled(0f, -20f, 1f) != -20f) return "그대로 둘 신호등";
            foreach (string cc in new[] { "jp", "kr" })
            {
                var parts = Parse(File.ReadAllBytes(Path.Combine(models, cc + ".bin")));
                for (int k = 0; k < 4; k++)
                {
                    var p = parts[k];
                    if (p.At.Length > 65000 || k > 1 && p.At.Length * 16 > 65000) return cc + " 꼭짓점 수";
                    foreach (int t in p.Tris)
                        if (t < 0 || t >= p.At.Length) return cc + " 삼각형 번호";
                    // 등(그림 맨 위 띠): 칸 0 녹 · 1 황 · 2 적 · 4 보행 적 · 5 보행 녹
                    var sum = new Vector3[8, 2];
                    var n = new int[8, 2];
                    for (int i = 0; i < p.At.Length; i++)
                    {
                        if (p.Uv[i].y < 0.876f) continue;
                        int cell = (int)(p.Uv[i].x * 8f), side = p.Normal[i].x > 0f ? 0 : 1;
                        if (cell == 7) continue;
                        if (cell >= 4) side = 0;
                        if (cell < 4 && Mathf.Abs(p.Normal[i].x) < 0.7f || (cell == 4 || cell == 5) && p.Normal[i].z * (k % 2 == 0 ? -1f : 1f) < 0.9f) return cc + " 등 방향 " + k;
                        sum[cell, side] += p.At[i];
                        n[cell, side]++;
                    }
                    if (n[4, 0] == 0 || n[5, 0] == 0 || sum[4, 0].y / n[4, 0] <= sum[5, 0].y / n[5, 0]) return cc + " 보행등은 적색이 위 " + k;
                    if (k % 2 == 1) continue;
                    // 운전자가 +X 에서 −X 를 볼 때 오른쪽 = +Z. 일본은 왼쪽부터 녹 · 황 · 적, 한국은 적 · 황 · 녹
                    for (int s = 0; s < 2; s++)
                    {
                        float right = (s == 0 ? 1f : -1f) * (cc == "jp" ? 1f : -1f);
                        float g = sum[0, s].z / n[0, s] * right, y = sum[1, s].z / n[1, s] * right, r = sum[2, s].z / n[2, s] * right;
                        if (!(g < y && y < r)) return cc + " 등 차례 " + k;
                    }
                }
            }
            return null;
        }
    }
}
