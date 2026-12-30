using System;
using System.Collections.Generic;
using ColossalFramework;
using CSModernUX;
using RoadManager.Signs;
using RoadManager.Traffic;
using UnityEngine;

namespace RoadManager.Roads
{
    /// <summary>
    /// 시민이 치퍼에 길 소식을 올림: 막힌 분기점 · 나들목에 서 있는 운전자, 휴게소에서 쉬는 운전자.
    /// ChirpPanel 에 바로 넘겨 세이브에 남지 않음(모드를 빼도 도시가 그대로 열림). 메인 스레드 전용.
    /// </summary>
    internal static class Talk
    {
        sealed class Chirp : ICities.IChirperMessage
        {
            public string senderName { get; set; }
            public string text { get; set; }
            public uint senderID { get; set; }
        }

        /// <summary>한 곳을 보는 시간 · 정체 소식 사이 · 쉬는 소식 사이 · 같은 곳을 다시 말하기까지(초) · 말할 만한 가장 짧은 줄(m).</summary>
        const float Step = 0.5f, JamGap = 240f, RestGap = 420f, Same = 900f, Shortest = 200f;

        static readonly System.Random dice = new();
        /// <summary>곳 번호마다 마지막으로 말한 때.</summary>
        static readonly Dictionary<int, float> told = new();
        static float next, jamAt, restAt;
        static int turn;

        internal static void Clear()
        {
            told.Clear();
            next = 0f;
            turn = 0;
        }

        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (now < next || !Setting.Current.Chirps || !Places.Ready || Singleton<SimulationManager>.instance.SimulationPaused) return;
            if (next == 0f)
            {
                // 도시를 열자마자 쏟아지지 않게
                jamAt = now + 60f;
                restAt = now + 90f;
            }
            next = now + Step;
            try
            {
                if (now >= restAt && Rest()) restAt = now + RestGap;
                var all = Places.All;
                if (now < jamAt || !Speeds.Known || all.Length == 0) return;
                var p = all[turn++ % all.Length];
                if (p.Kind is not (PlaceKind.Jct or PlaceKind.Ic) || p.Lost || p.Name.Trim().Length == 0 || told.TryGetValue(p.Id, out float last) && now - last < Same) return;
                float length = Jam(Bundle.Roads(), p, out var at);
                if (length < Shortest || !Driver(at, out uint who, out string name)) return;
                Post(who, name, Line(p.Spoken, length, told.ContainsKey(p.Id), dice.Next(3)));
                told[p.Id] = now;
                jamAt = now + JamGap;
            }
            catch (Exception e)
            {
                next = now + 60f;
                CSModernLog.Exception(e, "길 소식 올리기 · 1분 뒤 다시");
            }
        }

        /// <summary>곳의 이름은 늘 '분기점' · '나들목'으로 끝나 조사가 하나임.</summary>
        internal static string Line(string place, float length, bool again, int pick) =>
            again ? place + (pick == 0 ? "이 또 막혀요. 다음에는 다른 길로 가야겠어요." : pick == 1 ? "이 또 막혀요. 길 좀 넓혀 주세요." : " 앞은 오늘도 " + Trip.Far(length) + " 넘게 줄을 섰네요.")
            : pick == 0 ? place + " 앞이 " + Trip.Far(length) + " 넘게 밀려 있어요. 돌아가는 게 빠르겠어요." : pick == 1 ? place + "이 꽉 막혔어요. 언제쯤 도착할까요?" : "지금 " + place + "인데 차가 꼼짝도 안 해요.";

        internal static string Rested(string place, bool tourist, int pick) =>
            tourist ? "여행길에 " + place + "에 들렀어요. 다음 목적지까지 힘내 볼게요." : pick == 0 ? place + "에서 잠깐 쉬었다 가요. 먼 길에는 역시 휴게소예요." : pick == 1 ? place + "에 들렀어요. 커피 한 잔 마시고 다시 출발할게요." : "오래 운전했더니 허리가 아파서 " + place + "에서 쉬는 중이에요.";

        /// <summary>이 곳의 갈림목으로 들어오는 본선이나 나가는 연결로가 막힌 길이(m). at = 막힌 자리.</summary>
        static float Jam(Walk w, Place p, out Vector3 at)
        {
            var segs = Singleton<NetManager>.instance.m_segments.m_buffer;
            at = p.At;
            float worst = 0f;
            foreach (var side in p.Sides)
            {
                ushort into = w.Fork(side.Node, 0);
                if (into == 0) continue;
                float length = 0f;
                ushort node = side.Node, seg = into;
                for (int i = 0; i < 64 && seg != 0 && Flows.Now(seg, w.Head(seg, true) == node) == Flow.Jam; i++)
                {
                    length += w.Length(seg);
                    node = w.Other(seg, node);
                    seg = w.Before(node, seg);
                }
                if (length > worst)
                {
                    worst = length;
                    at = segs[into].m_middlePosition;
                }
                ushort through = w.Next(side.Node, into);
                for (int k = 0; k < 8; k++)
                {
                    ushort s = w.At(side.Node, k);
                    if (s == 0 || s == into || s == through || !w.Leaves(s, side.Node) || w.Length(s) <= worst || Flows.Now(s, w.Head(s, false) == side.Node) != Flow.Jam) continue;
                    worst = w.Length(s);
                    at = segs[s].m_middlePosition;
                }
            }
            return worst;
        }

        /// <summary>그 자리 둘레 100m 안에서 거의 멈춰 있는 승용차의 운전자.</summary>
        static bool Driver(Vector3 at, out uint who, out string name)
        {
            var vm = Singleton<VehicleManager>.instance;
            var all = vm.m_vehicles.m_buffer;
            int cx = (int)(at.x / 32f + 270f), cz = (int)(at.z / 32f + 270f);
            for (int z = Mathf.Max(0, cz - 3); z <= Mathf.Min(539, cz + 3); z++)
                for (int x = Mathf.Max(0, cx - 3); x <= Mathf.Min(539, cx + 3); x++)
                {
                    int guard = 0;
                    for (ushort id = vm.m_vehicleGrid[z * 540 + x]; id != 0 && guard++ < 1000; id = all[id].m_nextGridVehicle)
                        if (all[id].GetLastFrameVelocity().sqrMagnitude < 4f && Citizen(id, out who, out name)) return true;
                }
            who = 0;
            name = null;
            return false;
        }

        static bool Citizen(ushort id, out uint who, out string name)
        {
            who = 0;
            name = null;
            ref var v = ref Singleton<VehicleManager>.instance.m_vehicles.m_buffer[id];
            if ((v.m_flags & (Vehicle.Flags.Created | Vehicle.Flags.Deleted | Vehicle.Flags.Spawned)) != (Vehicle.Flags.Created | Vehicle.Flags.Spawned) || v.Info?.m_vehicleAI is not PassengerCarAI ai) return false;
            who = ai.GetOwnerID(id, ref v).Citizen;
            if (who != 0) name = Singleton<CitizenManager>.instance.GetCitizenName(who);
            return !string.IsNullOrEmpty(name);
        }

        static bool Rest()
        {
            for (int i = 0; Guests.Get(i, out int car, out var at, out string lot) is var state && state != 0; i++)
            {
                if (state != 2 || !Citizen((ushort)car, out uint who, out string name)) continue;
                bool tourist = (Singleton<CitizenManager>.instance.m_citizens.m_buffer[who].m_flags & global::Citizen.Flags.Tourist) != 0;
                Post(who, name, Rested(Guests.Name(at, lot), tourist, dice.Next(3)));
                return true;
            }
            return false;
        }

        static void Post(uint who, string name, string text)
        {
            var panel = ChirpPanel.instance;
            if (panel != null) panel.AddMessage(new Chirp { senderID = who, senderName = name, text = text });
        }
    }
}
