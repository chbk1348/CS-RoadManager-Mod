using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Plugins;
using CSModernUX;
using RoadManager.Signs;
using UnityEngine;

namespace RoadManager.Traffic
{
    /// <summary>
    /// 교통 재기: 달리는 차를 프레임마다 조금씩 훑어 구간 · 방향마다 지금 속도를, 막힘이 없을 때 그 차가 낼 속도(제한속도 · 굽이 · 차종)와 견줌.
    /// 한 번 훑은 값을 시간으로 고르게 섞어 신호에 잠깐 선 차가 정체로 보이지 않게 함. 읽기만 함. 메인 스레드 전용.
    /// </summary>
    internal static class Speeds
    {
        /// <summary>한 바퀴를 도는 프레임 수(차 칸이 늘어도 같게) · 프레임마다 적어도 훑는 칸 수 · 값을 섞는 시간(초, 게임 속도 1 기준) · 게임 속도 값 → km/h(차로 속도 1 = 8 = 50km/h).</summary>
        const int Round = 64, Least = 1024;
        const float Mix = 40f;
        internal const float Kmh = 6.25f;
        /// <summary>흐름 기록: 몇 초마다 · 많아야 몇 점(30분).</summary>
        internal const float Every = 15f;
        internal const int Most = 121;

        const Vehicle.Flags On = Vehicle.Flags.Created | Vehicle.Flags.Spawned;
        const Vehicle.Flags Skip = Vehicle.Flags.Deleted | Vehicle.Flags.WaitingPath | Vehicle.Flags.Parking | Vehicle.Flags.Emergency2 | Vehicle.Flags.Stopped | Vehicle.Flags.InsideBuilding | Vehicle.Flags.WaitingSpace;

        /// <summary>칸 번호 = 구간 × 2 (+ 1 이면 끝 → 시작 쪽). cars = 그 칸에 늘 있는 차 수, ratio · speed 는 차 수를 곱해 둔 값.</summary>
        static float[] cars, ratio, speed, nowCars, nowRatio, nowSpeed;
        /// <summary>칸마다 잰 도로의 지은 차례: 없앤 도로의 번호를 새 도로가 다시 쓰면 달라짐.</summary>
        static uint[] built;
        /// <summary>값이 있는 칸 번호(cars 나 nowCars 가 0 이 아닌 것만). 칸이 수십만이라 섞을 때 이것만 봄.</summary>
        static readonly List<int> used = new();
        static int at;
        static uint since;
        /// <summary>warm = 지금까지 섞인 몫(0 → 1). 막 재기 시작했을 때 차 수가 적게 나오는 것을 바로잡음.</summary>
        static float cityCars, citySpeed, sumCars, sumSpeed, wait, warm;

        /// <summary>도시 평균 속도(km/h) 기록, 뒤가 새것.</summary>
        internal static readonly List<float> History = new();

        /// <summary>빨간불에 선 줄을 정체로 보지 않을 만큼 섞임(게임 시간 28초쯤).</summary>
        internal static bool Known => warm > 0.5f && fails < Give;

        internal static bool Ready => Known && cityCars > 0.5f;

        internal static float CitySpeed => citySpeed / Mathf.Max(0.01f, cityCars);

        internal static int Slot(ushort seg, bool toEnd) => seg * 2 + (toEnd ? 0 : 1);

        /// <summary>이 칸에 늘 있는 차 수와, 제 속도에 견준 값 · km/h.</summary>
        internal static float Read(int slot, out float share, out float kmh)
        {
            float n = cars == null ? 0f : cars[slot];
            share = n > 1e-4f ? ratio[slot] / n : 1f;
            kmh = n > 1e-4f ? speed[slot] / n : 0f;
            return n / Mathf.Max(0.01f, warm);
        }

        internal static void Clear()
        {
            cars = ratio = speed = nowCars = nowRatio = nowSpeed = null;
            built = null;
            used.Clear();
            at = 0;
            since = 0;
            cityCars = citySpeed = sumCars = sumSpeed = wait = warm = 0f;
            History.Clear();
            limit = null;
            asked = false;
            fails = 0;
            missed = false;
        }

        /// <summary>거듭 실패한 횟수(탈 없이 한 바퀴를 돌면 0). 도로를 고치는 순간과 겹친 한 번은 넘기고, 거듭되면 그만 잼.</summary>
        static int fails;
        /// <summary>이번 바퀴에서 실패함.</summary>
        static bool missed;
        const int Give = 5;

        internal static void Tick()
        {
            if (fails >= Give) return;
            try
            {
                var sim = Singleton<SimulationManager>.instance;
                if (sim.SimulationPaused) return;
                if (cars == null)
                {
                    Room((int)Singleton<NetManager>.instance.m_segments.m_size * 2);
                    since = sim.m_currentFrameIndex;
                }
                var all = Singleton<VehicleManager>.instance.m_vehicles.m_buffer;
                int end = Mathf.Min(all.Length, at + Mathf.Max(Least, all.Length / Round));
                for (; at < end; at++) Take(ref all[at]);
                if (at >= all.Length)
                {
                    at = 0;
                    if (!missed) fails = 0;
                    missed = false;
                    Forget(Singleton<NetManager>.instance.m_segments.m_buffer);
                    Blend((sim.m_currentFrameIndex - since) / 60f);
                    since = sim.m_currentFrameIndex;
                }
                wait += Time.unscaledDeltaTime;
                if (wait < Every || !Ready) return;
                wait = 0f;
                if (History.Count >= Most) History.RemoveAt(0);
                History.Add(CitySpeed);
            }
            catch (Exception e)
            {
                at++;
                fails++;
                missed = true;
                CSModernLog.Exception(e, fails < Give ? "교통 재기 · 이 차는 넘김" : "교통 재기 · 이 도시에서는 그만 잼");
            }
        }

        static void Take(ref Vehicle v)
        {
            if ((v.m_flags & (On | Skip)) != On || v.m_leadingVehicle != 0) return;
            uint path = v.m_path; // 읽는 사이 0 이 될 수 있음
            if (path == 0) return;
            var info = v.Info;
            if (info == null || info.m_vehicleType != VehicleInfo.VehicleType.Car) return;
            // 255 = 아직 첫 자리를 안 잡음
            int index = v.m_pathPositionIndex == 255 ? 0 : v.m_pathPositionIndex >> 1;
            if (!Singleton<PathManager>.instance.m_pathUnits.m_buffer[path].GetPosition(index, out var pos)) return;
            var net = Singleton<NetManager>.instance;
            ref var seg = ref net.m_segments.m_buffer[pos.m_segment];
            var road = seg.Info;
            if (road == null || road.m_netAI is not RoadBaseAI || road.m_lanes == null || pos.m_lane >= road.m_lanes.Length || !SignTool.Car(road.m_lanes[pos.m_lane])) return;
            var lane = road.m_lanes[pos.m_lane];
            uint id = PathManager.GetLaneID(pos);
            if (id == 0) return;
            // 공원 구역의 저속 정책으로 느린 차는 막힌 것이 아니므로 재지 않음(TM:PE 는 게임과 다른 속도를 써서 견줄 값도 다름)
            if (!road.m_netAI.IsHighway() && !road.m_netAI.IsTunnel() && !road.IsPedestrianZoneOrPublicTransportRoad())
            {
                var parks = Singleton<DistrictManager>.instance;
                byte park = parks.GetPark(v.GetLastFramePosition());
                if (park != 0 && (parks.m_parks.m_buffer[park].m_parkPolicies & DistrictPolicies.Park.SlowDriving) != 0) return;
            }
            // 게임의 VehicleAI.CalculateTargetSpeed 와 같은 식
            float free = Mathf.Min(Mathf.Min(1000f / (1f + net.m_lanes.m_buffer[id].m_curve * 1000f / info.m_turning) + 2f, 8f * Limit(id, lane)), info.m_maxSpeed);
            float go = v.GetLastFrameVelocity().magnitude;
            // 회전 값이 0 인 차 에셋이나 튄 속도는 숫자가 아닌 값이 되고, 한 번 섞이면 평균이 끝까지 망가짐(그래서 거꾸로 견줌)
            if (!(free >= 0.1f) || !(go < 1000f)) return;
            int slot = Slot(pos.m_segment, (lane.m_finalDirection & NetInfo.Direction.Forward) != 0 == ((seg.m_flags & NetSegment.Flags.Invert) == 0));
            Put(slot, Mathf.Min(1f, go / free), go * Kmh, seg.m_buildIndex);
            sumCars += 1f;
            sumSpeed += go * Kmh;
        }

        static void Put(int slot, float share, float kmh, uint index = 0)
        {
            if (nowCars[slot] == 0f && cars[slot] == 0f) used.Add(slot);
            if (built[slot] != index)
            {
                // 없앤 도로의 번호를 새 도로가 씀
                cars[slot] = ratio[slot] = speed[slot] = nowCars[slot] = nowRatio[slot] = nowSpeed[slot] = 0f;
                built[slot] = index;
            }
            nowCars[slot] += 1f;
            nowRatio[slot] += share;
            nowSpeed[slot] += kmh;
        }

        /// <summary>없앤 도로에서 잰 값을 버림(그 번호를 받은 새 도로가 막힌 것으로 보이지 않게).</summary>
        static void Forget(NetSegment[] b)
        {
            for (int k = used.Count - 1; k >= 0; k--)
            {
                int i = used[k];
                ref var s = ref b[i >> 1];
                if ((s.m_flags & NetSegment.Flags.Created) != 0 && s.m_buildIndex == built[i]) continue;
                cars[i] = ratio[i] = speed[i] = nowCars[i] = nowRatio[i] = nowSpeed[i] = 0f;
                used[k] = used[used.Count - 1];
                used.RemoveAt(used.Count - 1);
            }
        }

        /// <summary>한 번 다 훑은 값을 섞음. dt = 지난 훑기부터 흐른 시간(초).</summary>
        static void Blend(float dt)
        {
            float keep = Mathf.Exp(-dt / Mix), add = 1f - keep;
            warm = warm * keep + add;
            for (int k = used.Count - 1; k >= 0; k--)
            {
                int i = used[k];
                cars[i] = cars[i] * keep + nowCars[i] * add;
                ratio[i] = ratio[i] * keep + nowRatio[i] * add;
                speed[i] = speed[i] * keep + nowSpeed[i] * add;
                nowCars[i] = nowRatio[i] = nowSpeed[i] = 0f;
                if (cars[i] >= 1e-4f) continue;
                cars[i] = ratio[i] = speed[i] = 0f;
                used[k] = used[used.Count - 1];
                used.RemoveAt(used.Count - 1);
            }
            cityCars = cityCars * keep + sumCars * add;
            citySpeed = citySpeed * keep + sumSpeed * add;
            sumCars = sumSpeed = 0f;
        }

        /// <summary>같은 차가 늘 있으면 값이 그대로 남고, 떠나면 칸이 목록에서 빠지는지(도시를 열기 전에만). 맞으면 null.</summary>
        internal static string SelfCheck()
        {
            Clear();
            Room(10);
            for (int n = 0; n < 200; n++)
            {
                Put(3, 0.5f, 20f);
                Put(3, 0.5f, 20f);
                if (n < 50) Put(7, 1f, 50f);
                Blend(1f);
            }
            float all = Read(3, out float share, out float kmh), gone = Read(7, out _, out _);
            int two = used.Count;
            for (int n = 0; n < 900; n++) Blend(1f);
            string bad = Mathf.Abs(all - 2f) > 0.05f || Mathf.Abs(share - 0.5f) > 0.01f || Mathf.Abs(kmh - 20f) > 0.1f || gone > 0.1f || two != 2 || used.Count != 0 || cars[3] != 0f ? "교통 재기 섞기 " + all + " " + share + " " + kmh + " " + gone + " " + two + " " + used.Count : null;
            // 없앤 도로(구간 1)와 번호를 다시 쓴 도로(구간 2)의 값은 버리고 그대로인 것(구간 3)만 남음
            var b = new NetSegment[5];
            b[2].m_flags = b[3].m_flags = NetSegment.Flags.Created;
            b[2].m_buildIndex = 9;
            b[3].m_buildIndex = 7;
            foreach (int slot in new[] { 2, 4, 6 }) Put(slot, 0.1f, 5f, 7);
            Blend(20f);
            Forget(b);
            if (used.Count != 1 || cars[2] != 0f || cars[4] != 0f || cars[6] <= 0f) bad ??= "없앤 도로의 교통 " + used.Count;
            b[3].m_buildIndex = 8;
            Put(6, 1f, 50f, 8);
            Forget(b);
            if (used.Count != 1 || cars[6] != 0f || nowCars[6] != 1f) bad ??= "번호를 다시 쓴 도로의 첫 차 " + used.Count;
            Clear();
            return bad;
        }

        static void Room(int slots)
        {
            cars = new float[slots];
            built = new uint[slots];
            ratio = new float[slots];
            speed = new float[slots];
            nowCars = new float[slots];
            nowRatio = new float[slots];
            nowSpeed = new float[slots];
        }

        // ---------------- 제한속도

        delegate float LimitOf(uint lane, NetInfo.Lane info);

        static LimitOf limit;
        static bool asked;

        /// <summary>차로 제한속도. TM:PE 가 켜져 있으면 거기서 정한 값(낮춘 길이 정체로 보이지 않게).</summary>
        static float Limit(uint id, NetInfo.Lane lane)
        {
            if (!asked)
            {
                asked = true;
                limit = Tmpe();
            }
            return limit != null ? limit(id, lane) : lane.m_speedLimit;
        }

        static LimitOf Tmpe()
        {
            try
            {
                foreach (var p in Singleton<PluginManager>.instance.GetPluginsInfo())
                {
                    if (!p.isEnabled) continue;
                    foreach (var a in p.GetAssemblies())
                    {
                        if (a.GetName().Name != "TrafficManager") continue;
                        var type = a.GetType("TrafficManager.Manager.Impl.SpeedLimitManager");
                        var one = type?.GetField("Instance")?.GetValue(null);
                        var get = type?.GetMethod("GetGameSpeedLimit", new[] { typeof(uint), typeof(NetInfo.Lane) });
                        if (one == null || get == null) break;
                        CSModernLog.Info("교통 재기: 제한속도를 TM:PE 에서 읽음");
                        return (LimitOf)Delegate.CreateDelegate(typeof(LimitOf), one, get);
                    }
                }
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "TM:PE 제한속도 찾기 · 도로의 기본 제한속도로 잼");
            }
            return null;
        }
    }
}
