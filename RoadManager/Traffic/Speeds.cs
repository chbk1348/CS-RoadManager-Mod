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
        /// <summary>프레임마다 훑는 차 칸 수 · 값을 섞는 시간(초, 게임 속도 1 기준) · 게임 속도 값 → km/h(차로 속도 1 = 8 = 50km/h).</summary>
        const int Slice = 1024;
        const float Mix = 40f;
        internal const float Kmh = 6.25f;
        /// <summary>흐름 기록: 몇 초마다 · 많아야 몇 점(30분).</summary>
        internal const float Every = 15f;
        internal const int Most = 121;

        const Vehicle.Flags On = Vehicle.Flags.Created | Vehicle.Flags.Spawned;
        const Vehicle.Flags Skip = Vehicle.Flags.Deleted | Vehicle.Flags.WaitingPath | Vehicle.Flags.Parking | Vehicle.Flags.Emergency2 | Vehicle.Flags.Stopped | Vehicle.Flags.InsideBuilding | Vehicle.Flags.WaitingSpace;

        /// <summary>칸 번호 = 구간 × 2 (+ 1 이면 끝 → 시작 쪽). cars = 그 칸에 늘 있는 차 수, ratio · speed 는 차 수를 곱해 둔 값.</summary>
        static float[] cars, ratio, speed, nowCars, nowRatio, nowSpeed;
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
            at = 0;
            since = 0;
            cityCars = citySpeed = sumCars = sumSpeed = wait = warm = 0f;
            History.Clear();
            limit = null;
            asked = false;
            fails = 0;
        }

        /// <summary>실패한 횟수. 도로를 고치는 순간과 겹친 한 번은 넘기고, 거듭되면 그만 잼.</summary>
        static int fails;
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
                    int n = (int)Singleton<NetManager>.instance.m_segments.m_size * 2;
                    cars = new float[n];
                    ratio = new float[n];
                    speed = new float[n];
                    nowCars = new float[n];
                    nowRatio = new float[n];
                    nowSpeed = new float[n];
                    since = sim.m_currentFrameIndex;
                }
                var all = Singleton<VehicleManager>.instance.m_vehicles.m_buffer;
                int end = Mathf.Min(all.Length, at + Slice);
                for (; at < end; at++) Take(ref all[at]);
                if (at >= all.Length)
                {
                    at = 0;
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
                CSModernLog.Exception(e, fails < Give ? "교통 재기 · 이 차는 넘김" : "교통 재기 · 이 도시에서는 그만 잼");
            }
        }

        static void Take(ref Vehicle v)
        {
            if ((v.m_flags & (On | Skip)) != On || v.m_leadingVehicle != 0 || v.m_path == 0) return;
            var info = v.Info;
            if (info == null || info.m_vehicleType != VehicleInfo.VehicleType.Car) return;
            // 255 = 아직 첫 자리를 안 잡음
            int index = v.m_pathPositionIndex == 255 ? 0 : v.m_pathPositionIndex >> 1;
            if (!Singleton<PathManager>.instance.m_pathUnits.m_buffer[v.m_path].GetPosition(index, out var pos)) return;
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
            nowCars[slot] += 1f;
            nowRatio[slot] += Mathf.Min(1f, go / free);
            nowSpeed[slot] += go * Kmh;
            sumCars += 1f;
            sumSpeed += go * Kmh;
        }

        /// <summary>한 번 다 훑은 값을 섞음. dt = 지난 훑기부터 흐른 시간(초).</summary>
        static void Blend(float dt)
        {
            float keep = Mathf.Exp(-dt / Mix), add = 1f - keep;
            warm = warm * keep + add;
            for (int i = 0; i < cars.Length; i++)
            {
                if (nowCars[i] == 0f && cars[i] == 0f) continue;
                cars[i] = cars[i] * keep + nowCars[i] * add;
                ratio[i] = ratio[i] * keep + nowRatio[i] * add;
                speed[i] = speed[i] * keep + nowSpeed[i] * add;
                if (cars[i] < 1e-4f) cars[i] = ratio[i] = speed[i] = 0f;
                nowCars[i] = nowRatio[i] = nowSpeed[i] = 0f;
            }
            cityCars = cityCars * keep + sumCars * add;
            citySpeed = citySpeed * keep + sumSpeed * add;
            sumCars = sumSpeed = 0f;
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
