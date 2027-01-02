using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using CSModernUX;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Markings
{
    /// <summary>교차로 진입로 하나(도구 UI 목록 · 지도 강조 · 메시 생성에 공통 사용).</summary>
    internal struct Arm
    {
        public int Slot;
        public ushort Segment;
        public Vector3 EdgeMid;
        public string Name;
    }

    /// <summary>가로 구간 [A, B] (도로 중심 기준 m_position 단위).</summary>
    internal struct Band
    {
        public float A, B;
        public Band(float a, float b) { A = a; B = b; }
    }

    /// <summary>
    /// 교차로 노면 표시(횡단보도 · 진입 차로 정지선) 기하학 계산과 3D 메시 렌더링.
    /// 교차로마다 메시 1개로 합쳐 아스팔트 표면(m_surfaceLevel) 위 3.5cm에 그림. 메인 스레드 전용.
    /// </summary>
    internal static class Paint
    {
        /// <summary>그리는 거리 · 메시를 버리는 거리(m) · 프레임마다 새로 만드는 교차로 수.</summary>
        const float DrawAt = 700f, DropAt = 1100f;
        const int PerFrame = 8;

        /// <summary>아스팔트 위 띄움(m, Z-fighting 방지) · 횡단보도 줄 너비 · 줄 간격 · 정지선 두께(m).</summary>
        const float Lift = 0.035f, StripeW = 0.45f, StripeGap = 0.45f, StopThick = 0.45f;
        /// <summary>횡단보도 깊이(일본 · 한국) · 횡단보도와 정지선 사이. 정지선은 구간 끝에 두고 횡단보도를 그만큼 교차로 쪽으로 냄(게임의 차선이 구간 끝에서 시작해, 더 물리면 차선이 정지선을 넘어 나옴).</summary>
        const float DepthJp = 3.2f, DepthKr = 3.6f, StopGap = 1f;
        /// <summary>보도 연석 안쪽 여유 · 정지선 양 끝 여유 · 중앙분리대 분리 기준(m).</summary>
        const float CurbMargin = 0.35f, StopMargin = 0.15f, MedianSplit = 2.5f, StopSplit = 0.8f;

        static Material skin;
        static Texture2D tex;
        static bool failed;

        // ---------------- 후보 판정

        /// <summary>보도가 있는 일반 도로 교차로인지(3갈래 이상, 고속도로 · 터널 · 단순 연결 제외).</summary>
        internal static bool Candidate(ushort node)
        {
            var net = Singleton<NetManager>.instance;
            ref var nd = ref net.m_nodes.m_buffer[node];
            if ((nd.m_flags & (NetNode.Flags.Created | NetNode.Flags.Deleted | NetNode.Flags.Underground)) != NetNode.Flags.Created) return false;
            int roads = 0, walkArms = 0;
            for (int k = 0; k < 8; k++)
            {
                ushort segId = nd.GetSegment(k);
                if (segId == 0) continue;
                ref var seg = ref net.m_segments.m_buffer[segId];
                var info = seg.Info;
                if (info == null || info.m_netAI is not RoadBaseAI ai || info.m_lanes == null) continue;
                roads++;
                if (WalkRoad(info, ai)) walkArms++;
            }
            return roads >= 3 && walkArms >= 1;
        }

        /// <summary>차로와 보도가 모두 있는 지상/고가 일반 도로인지(고속도로 · 터널 · 보도 없는 길 제외).</summary>
        internal static bool WalkRoad(NetInfo info, RoadBaseAI ai)
        {
            if (ai.m_highwayRules || info.m_netAI.IsUnderground()) return false;
            if (SignTool.Bare(info, 1f) && SignTool.Bare(info, -1f)) return false;
            foreach (var l in info.m_lanes)
                if (SignTool.Car(l)) return true;
            return false;
        }

        /// <summary>교차로에 붙은 마킹 대상 진입로 목록(시계 방향 각도 순).</summary>
        internal static List<Arm> Arms(ushort node)
        {
            var list = new List<Arm>();
            var net = Singleton<NetManager>.instance;
            ref var nd = ref net.m_nodes.m_buffer[node];
            if ((nd.m_flags & (NetNode.Flags.Created | NetNode.Flags.Deleted)) != NetNode.Flags.Created) return list;
            var center = nd.m_position;
            for (int k = 0; k < 8; k++)
            {
                ushort segId = nd.GetSegment(k);
                if (segId == 0) continue;
                ref var seg = ref net.m_segments.m_buffer[segId];
                var info = seg.Info;
                if (info == null || info.m_netAI is not RoadBaseAI ai || info.m_lanes == null || !WalkRoad(info, ai)) continue;
                bool start = seg.m_startNode == node;
                seg.CalculateCorner(segId, true, start, true, out var cA, out _, out _);
                seg.CalculateCorner(segId, true, start, false, out var cB, out _, out _);
                var mid = (cA + cB) * 0.5f;
                string name = net.GetSegmentName(segId);
                list.Add(new Arm { Slot = k, Segment = segId, EdgeMid = mid, Name = string.IsNullOrEmpty(name) ? $"{list.Count + 1}번 길" : name });
            }
            list.Sort((a, b) => Mathf.Atan2(a.EdgeMid.z - center.z, a.EdgeMid.x - center.x).CompareTo(Mathf.Atan2(b.EdgeMid.z - center.z, b.EdgeMid.x - center.x)));
            return list;
        }

        /// <summary>도시의 모든 적격 교차로 노드 번호.</summary>
        internal static List<ushort> AllCandidates()
        {
            var res = new List<ushort>();
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            for (int i = 1; i < nodes.Length; i++)
                if ((nodes[i].m_flags & (NetNode.Flags.Created | NetNode.Flags.Deleted | NetNode.Flags.Underground)) == NetNode.Flags.Created && Candidate((ushort)i)) res.Add((ushort)i);
            return res;
        }

        /// <summary>마우스 자리 근처의 가장 가까운 적격 교차로. 없으면 0.</summary>
        internal static ushort NearestNode(Vector3 p, float reach = 28f)
        {
            var net = Singleton<NetManager>.instance;
            var segs = net.m_segments.m_buffer;
            var nodes = net.m_nodes.m_buffer;
            ushort best = 0;
            float min = reach;
            SignTool.Around(p);
            foreach (ushort id in SignTool.around)
            {
                for (int end = 0; end < 2; end++)
                {
                    ushort n = end == 0 ? segs[id].m_startNode : segs[id].m_endNode;
                    if (n == 0) continue;
                    var np = nodes[n].m_position;
                    float d = SignTool.Flat(np, p);
                    if (d >= min || Mathf.Abs(np.y - p.y) > 10f) continue;
                    if (!Candidate(n)) continue;
                    min = d;
                    best = n;
                }
            }
            return best;
        }

        // ---------------- 순수 기하학(자가 검사 공유)

        /// <summary>겹치거나 gap 이하로 가까운 구간을 하나로 합침.</summary>
        internal static List<Band> MergeBands(List<Band> raw, float gap)
        {
            var res = new List<Band>();
            if (raw.Count == 0) return res;
            raw.Sort((x, y) => x.A.CompareTo(y.A));
            var cur = raw[0];
            for (int i = 1; i < raw.Count; i++)
            {
                if (raw[i].A <= cur.B + gap) cur.B = Mathf.Max(cur.B, raw[i].B);
                else
                {
                    res.Add(cur);
                    cur = raw[i];
                }
            }
            res.Add(cur);
            return res;
        }

        /// <summary>구간 [a, b] 안에 줄 너비 w · 간격 gap 인 횡단보도 줄무늬를 좌우 대칭으로 배치.</summary>
        internal static List<Band> Stripes(float a, float b, float w = StripeW, float gap = StripeGap)
        {
            var res = new List<Band>();
            float span = b - a;
            if (span < w) return res;
            int count = Mathf.Max(1, Mathf.FloorToInt((span + gap) / (w + gap)));
            float used = count * w + (count - 1) * gap;
            float x = a + (span - used) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                res.Add(new Band(x, x + w));
                x += w + gap;
            }
            return res;
        }

        /// <summary>횡단보도의 끝선 기준 위치 [front, back] (음수 = 노드 쪽, 양수 = 세그먼트 안쪽). 좁은 교차로에서는 중심이나 가로지르는 길의 차도(cross = 그 반 폭)와 겹치지 않게 안쪽으로 밀음.</summary>
        internal static void CrosswalkSpan(float edgeDist, float depth, float cross, out float front, out float back)
        {
            back = -StopGap;
            front = back - depth;
            float limit = Mathf.Max(0.5f, edgeDist - Mathf.Max(1.5f, cross));
            if (-front > limit)
            {
                float shift = -front - limit;
                front += shift;
                back += shift;
            }
        }

        /// <summary>이 진입로(out1)를 따라 잰, 가로지르는 길(out2)의 차도 반 폭. 거의 나란한 길은 가로지르지 않음.</summary>
        internal static float Crossing(Vector3 out1, Vector3 out2, float half)
        {
            float sin = Mathf.Abs(out1.x * out2.z - out1.z * out2.x);
            return sin < 0.35f ? 0f : half / Mathf.Max(0.7f, sin);
        }

        static bool Paved(NetInfo.Lane l) => SignTool.Car(l) || l.m_laneType == NetInfo.LaneType.Parking || (l.m_vehicleType & VehicleInfo.VehicleType.Bicycle) != 0;

        /// <summary>교차로에서 구간 안쪽으로 가는 방향(평면).</summary>
        static Vector3 Away(ref NetSegment seg, ushort node)
        {
            var d = seg.m_startNode == node ? seg.m_startDirection : seg.m_endDirection;
            d.y = 0f;
            return d.normalized;
        }

        // ---------------- 메시 빌드

        /// <summary>도로 구성 지문: 세그먼트 번호 · 에셋 · 방향 · 마킹 설정 · 노드 위치가 바뀌면 메시를 다시 만듦.</summary>
        static ulong Signature(Marking m)
        {
            var net = Singleton<NetManager>.instance;
            ref var nd = ref net.m_nodes.m_buffer[m.Node];
            ulong h = 14695981039346656037UL;
            void Mix(ulong v) { h ^= v; h *= 1099511628211UL; }
            void All(Vector3 v) { Mix((ulong)(int)v.x); Mix((ulong)(int)v.y); Mix((ulong)(int)v.z); }
            Mix(m.Crosswalk ? 1UL : 0UL);
            Mix(m.StopLine ? 2UL : 0UL);
            Mix(m.Japan ? 4UL : 0UL);
            Mix(m.ArmMask);
            Mix((ulong)(int)(nd.m_position.x * 10f));
            Mix((ulong)(int)(nd.m_position.y * 10f));
            Mix((ulong)(int)(nd.m_position.z * 10f));
            for (int k = 0; k < 8; k++)
            {
                ushort segId = nd.GetSegment(k);
                Mix(segId);
                if (segId == 0) continue;
                ref var seg = ref net.m_segments.m_buffer[segId];
                Mix((ulong)(seg.Info?.m_prefabDataIndex ?? 0));
                Mix((ulong)(seg.m_flags & (NetSegment.Flags.Invert | NetSegment.Flags.StopAll)));
                Mix((ulong)(int)(seg.m_averageLength * 4f));
                // 끝선은 두 끝의 방향과 건너편 자리로 정해짐(길이가 그대로인 채 옮긴 길)
                var far = net.m_nodes.m_buffer[seg.m_startNode == m.Node ? seg.m_endNode : seg.m_startNode].m_position;
                All(far * 10f);
                All(seg.m_startDirection * 100f);
                All(seg.m_endDirection * 100f);
            }
            return h;
        }

        internal static bool Alive(Marking m)
        {
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            if (m.Node == 0 || m.Node >= nodes.Length) return false;
            ref var nd = ref nodes[m.Node];
            if ((nd.m_flags & (NetNode.Flags.Created | NetNode.Flags.Deleted)) != NetNode.Flags.Created) return false;
            return SignTool.Flat(nd.m_position, m.At) < 6f && Candidate(m.Node);
        }

        static void Build(Marking m)
        {
            var net = Singleton<NetManager>.instance;
            ref var nd = ref net.m_nodes.m_buffer[m.Node];
            var origin = nd.m_position;
            m.At = origin;
            var verts = new List<Vector3>(256);
            var norms = new List<Vector3>(256);
            var uvs = new List<Vector2>(256);
            var tris = new List<int>(384);
            var rawRoad = new List<Band>();
            var rawStop = new List<Band>();

            float depth = m.Japan ? DepthJp : DepthKr;
            float nodeBaseY = origin.y + nd.m_heightOffset * (1f / 64f);

            for (int k = 0; k < 8; k++)
            {
                if ((m.ArmMask & (1 << k)) == 0) continue;
                ushort segId = nd.GetSegment(k);
                if (segId == 0) continue;
                ref var seg = ref net.m_segments.m_buffer[segId];
                var info = seg.Info;
                if (info == null || info.m_netAI is not RoadBaseAI ai || info.m_lanes == null || !WalkRoad(info, ai)) continue;
                if (info.m_halfWidth < 1f) continue;

                bool start = seg.m_startNode == m.Node;
                bool inverted = (seg.m_flags & NetSegment.Flags.Invert) != 0;
                seg.CalculateCorner(segId, true, start, true, out var cA, out var dA, out bool sA);
                seg.CalculateCorner(segId, true, start, false, out var cB, out var dB, out bool sB);
                seg.CalculateCorner(segId, true, !start, true, out var farA, out var fdA, out bool fsA);
                seg.CalculateCorner(segId, true, !start, false, out var farB, out var fdB, out bool fsB);

                // 아스팔트 표면 높이(m_surfaceLevel) 보정
                float surf = info.m_surfaceLevel;
                cA.y += surf;
                cB.y += surf;
                farA.y += surf;
                farB.y += surf;

                NetSegment.CalculateMiddlePoints(cA, dA, farB, fdB, sA, fsB, out var mA1, out var mA2);
                NetSegment.CalculateMiddlePoints(cB, dB, farA, fdA, sB, fsA, out var mB1, out var mB2);
                var edgeA = new Bezier3(cA, mA1, mA2, farB);
                var edgeB = new Bezier3(cB, mB1, mB2, farA);

                var edgeMid = (cA + cB) * 0.5f;
                var away = (dA + dB) * 0.5f;
                if (Vector3.Dot(away, seg.m_middlePosition - edgeMid) < 0f) away = -away;
                var logicFwd = start ? away : -away;
                if (inverted) logicFwd = -logicFwd;
                var right = new Vector3(logicFwd.z, 0f, -logicFwd.x);
                bool flip = Vector3.Dot(cB - cA, right) < 0f;

                var negBz = flip ? edgeB : edgeA;
                var posBz = flip ? edgeA : edgeB;
                var negDir = flip ? dB : dA;
                var posDir = flip ? dA : dB;
                if (Vector3.Dot(negDir, seg.m_middlePosition - negBz.a) < 0f) negDir = -negDir;
                if (Vector3.Dot(posDir, seg.m_middlePosition - posBz.a) < 0f) posDir = -posDir;

                float segLen = Mathf.Max(1f, (Vector3.Distance(negBz.a, negBz.d) + Vector3.Distance(posBz.a, posBz.d)) * 0.5f);
                float edgeDist = SignTool.Flat(edgeMid, origin);
                float nodeSurfY = nodeBaseY + surf;
                float fullW = info.m_halfWidth * 2f;

                Vector3 Sample(float x, float along)
                {
                    float u = Mathf.Clamp01((x + info.m_halfWidth) / fullW);
                    Vector3 p;
                    if (along >= 0f)
                    {
                        // 곡선의 t 는 거리에 고르지 않아(끝 가까이는 절반쯤) 거리로 나아감
                        p = Vector3.Lerp(negBz.Position(negBz.Travel(0f, along)), posBz.Position(posBz.Travel(0f, along)), u);
                    }
                    else
                    {
                        var e = Vector3.Lerp(negBz.a, posBz.a, u);
                        var flat = Vector3.Lerp(negDir, posDir, u);
                        flat.y = 0f;
                        if (flat.sqrMagnitude > 1e-6f) flat.Normalize();
                        p = e + flat * along;
                        p.y = Mathf.Lerp(e.y, nodeSurfY, Mathf.Clamp01(-along / Mathf.Max(1f, edgeDist)));
                    }
                    p.y += Lift;
                    return p - origin;
                }

                float cross = 0f;
                for (int o = 0; o < 8; o++)
                {
                    ushort other = o == k ? (ushort)0 : nd.GetSegment(o);
                    if (other == 0) continue;
                    ref var side = ref net.m_segments.m_buffer[other];
                    if (side.Info?.m_lanes == null || side.Info.m_netAI is not RoadBaseAI) continue;
                    float half = 0f;
                    foreach (var l in side.Info.m_lanes)
                        if (Paved(l)) half = Mathf.Max(half, Mathf.Abs(l.m_position) + l.m_width * 0.5f);
                    cross = Mathf.Max(cross, Crossing(Away(ref seg, m.Node), Away(ref side, m.Node), half));
                }
                CrosswalkSpan(edgeDist, depth, cross, out float crossFront, out float crossBack);

                // 1) 횡단보도
                if (m.Crosswalk)
                {
                    rawRoad.Clear();
                    foreach (var l in info.m_lanes)
                    {
                        if (!Paved(l)) continue;
                        rawRoad.Add(new Band(l.m_position - l.m_width * 0.5f, l.m_position + l.m_width * 0.5f));
                    }
                    foreach (var b in MergeBands(rawRoad, MedianSplit))
                    {
                        float a = b.A + CurbMargin, z = b.B - CurbMargin;
                        if (z - a < StripeW) continue;
                        foreach (var st in Stripes(a, z))
                            Quad(verts, norms, uvs, tris, Sample(st.A, crossFront), Sample(st.B, crossFront), Sample(st.B, crossBack), Sample(st.A, crossBack));
                    }
                }

                // 2) 진입 차로 정지선
                if (m.StopLine)
                {
                    // 이 노드로 들어오는 방향: endNode == node 이면 논리 Forward(Invert 면 Backward)
                    var need = (!start != inverted) ? NetInfo.Direction.Forward : NetInfo.Direction.Backward;
                    rawStop.Clear();
                    foreach (var l in info.m_lanes)
                    {
                        if (!SignTool.Car(l) || (l.m_finalDirection & need) == 0) continue;
                        rawStop.Add(new Band(l.m_position - l.m_width * 0.5f, l.m_position + l.m_width * 0.5f));
                    }
                    float stopNear = m.Crosswalk ? Mathf.Max(0f, crossBack + StopGap) : 0f;
                    float stopFar = stopNear + StopThick;
                    if (stopFar < segLen * 0.5f) // 반대편 교차로의 횡단보도에 닿지 않게
                    {
                        foreach (var b in MergeBands(rawStop, StopSplit))
                        {
                            float a = b.A + StopMargin, z = b.B - StopMargin;
                            if (z - a < 0.6f) continue;
                            Quad(verts, norms, uvs, tris, Sample(a, stopNear), Sample(z, stopNear), Sample(z, stopFar), Sample(a, stopFar));
                        }
                    }
                }
            }

            if (tris.Count == 0) return;
            var mesh = m.Mesh = new Mesh();
            mesh.name = "노면 표시";
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
        }

        /// <summary>항상 위(+Y)를 보도록 감기 방향을 맞춰 사각형 1개를 추가.</summary>
        internal static void Quad(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            var n = Vector3.Cross(p1 - p0, p2 - p0);
            bool flip = n.y < 0f;
            if (flip) n = -n;
            n = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;
            int i = verts.Count;
            verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
            norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
            if (!flip)
            {
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            else
            {
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }
        }

        // ---------------- 그리기

        static bool Load()
        {
            if (skin != null) return true;
            // 현실 아스팔트 위 노면 페인트(살짝 톤을 낮춘 흰색, DesignCheck 준수)
            var c = new Color32[16];
            for (int i = 0; i < c.Length; i++)
            {
                c[i].r = 236;
                c[i].g = 236;
                c[i].b = 232;
                c[i].a = 255;
            }
            tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "노면 표시 페인트", wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(c);
            tex.Apply(false, true);
            skin = SignModel.Skin(tex);
            return true;
        }

        internal static void Draw(Vector3 eye, int layer, MaterialPropertyBlock block)
        {
            var all = MarkingSave.All;
            if (failed || all.Length == 0) return;
            try
            {
                Load();
            }
            catch (Exception e)
            {
                failed = true;
                CSModernLog.Exception(e, "노면 표시 재질 읽기 · 이 도시에서는 그리지 않음(저장은 그대로)");
                return;
            }

            int left = PerFrame;
            var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
            for (int i = 0; i < all.Length; i++)
            {
                var m = all[i];
                float d = (m.At - eye).magnitude;
                if (d > DrawAt && m.Mesh == null) continue;
                ulong sig = 0;
                try
                {
                    // 다 만든 것은 열여섯 프레임에 한 번만 길을 살핌(교차로가 많은 도시)
                    bool look = !m.Built || (Time.frameCount + i) % 16 == 0 || (nodes[m.Node].m_position - m.At).sqrMagnitude > 0.01f; // 끌려 가는 교차로는 놓치지 않게 바로
                    if (d > DropAt || look && !Alive(m))
                    {
                        if (m.Mesh != null) Free(m);
                        continue;
                    }
                    if (d > DrawAt) continue;
                    sig = look ? Signature(m) : m.Sig;
                    if ((!m.Built || m.Sig != sig) && left > 0)
                    {
                        left--;
                        Free(m);
                        Build(m);
                        m.Sig = sig;
                        m.Built = true;
                    }
                    if (m.Mesh != null) Graphics.DrawMesh(m.Mesh, Matrix4x4.TRS(m.At, Quaternion.identity, Vector3.one), skin, layer, null, 0, block, false, true);
                }
                catch (Exception e)
                {
                    // 실패한 지문도 기억해 도로가 바뀌거나 편집할 때까지 재시도하지 않음.
                    if (m.Built && m.Sig == sig && m.Mesh == null) continue;
                    Free(m);
                    m.Sig = sig;
                    m.Built = true;
                    CSModernLog.Exception(e, $"교차로 {m.Node} 노면 표시 그리기");
                }
            }
        }

        internal static void Free(Marking m)
        {
            if (m.Mesh != null) UnityEngine.Object.Destroy(m.Mesh);
            m.Mesh = null;
            m.Built = false;
        }

        internal static void Reset()
        {
            foreach (var m in MarkingSave.All) Free(m);
            foreach (var o in new UnityEngine.Object[] { skin, tex })
                if (o != null) UnityEngine.Object.Destroy(o);
            skin = null;
            tex = null;
            failed = false;
        }
    }
}
