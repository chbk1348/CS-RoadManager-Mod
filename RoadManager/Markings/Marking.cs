using System;
using System.Collections.Generic;
using System.IO;
using ColossalFramework;
using CSModernUX;
using ICities;
using UnityEngine;

namespace RoadManager.Markings
{
    /// <summary>
    /// 교차로 하나의 노면 표시(횡단보도 · 정지선). 노드 번호와 자리를 함께 기억해 철거 뒤 번호가 다른 곳에 쓰이면 건너뜀.
    /// 세이브에 따로 저장하므로 모드를 빼도 기존 세이브가 깨지지 않음.
    /// </summary>
    internal sealed class Marking
    {
        public ushort Node;
        public Vector3 At;
        public bool Crosswalk = true;
        public bool StopLine = true;
        public bool Japan;
        /// <summary>노드에 붙은 최대 8개 진입로 중 마킹을 그릴 자리(비트 k = GetSegment(k)). 0xFF = 적격 진입로 모두.</summary>
        public byte ArmMask = 0xFF;

        /// <summary>교차로 전체 횡단보도 · 정지선을 합친 메시(가까이 올 때 만들고 멀어지면 버림).</summary>
        [NonSerialized] public Mesh Mesh;
        /// <summary>마지막으로 모양을 만든 시점의 도로 지문(도로가 바뀌면 자동 재생성).</summary>
        [NonSerialized] public ulong Sig;
        [NonSerialized] public bool Built;

        public Marking Copy()
        {
            var m = (Marking)MemberwiseClone();
            m.Mesh = null;
            m.Sig = 0;
            m.Built = false;
            return m;
        }

        /// <summary>세이브를 다시 열면 교차로의 빈 칸이 없어지고 길이 앞으로 당겨짐: 끈 길이 다른 길로 바뀌지 않게 칸을 미리 당긴 것. 빈 칸은 켠 것으로.</summary>
        internal static byte Closed(byte mask, Func<int, ushort> at)
        {
            int made = 0xFF, next = 0;
            for (int k = 0; k < 8; k++)
            {
                if (at(k) == 0) continue;
                if ((mask & 1 << k) == 0) made &= ~(1 << next);
                next++;
            }
            return (byte)made;
        }

        public void Write(BinaryWriter w, byte mask)
        {
            w.Write((uint)Node);
            w.Write(At.x);
            w.Write(At.y);
            w.Write(At.z);
            byte flags = (byte)((Crosswalk ? 1 : 0) | (StopLine ? 2 : 0) | (Japan ? 4 : 0));
            w.Write(flags);
            w.Write(mask);
        }

        public static Marking Read(BinaryReader r)
        {
            uint id = r.ReadUInt32();
            var at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            float sum = at.x + at.y + at.z;
            if (float.IsNaN(sum) || float.IsInfinity(sum)) throw new InvalidDataException("마킹 자리가 이상함");
            byte flags = r.ReadByte(), mask = r.ReadByte();
            return new Marking
            {
                Node = (ushort)id,
                At = at,
                Crosswalk = (flags & 1) != 0,
                StopLine = (flags & 2) != 0,
                Japan = (flags & 4) != 0,
                ArmMask = mask,
            };
        }
    }

    /// <summary>세이브에 노면 표시를 넣고 꺼냄(키 "RoadManager.Markings"). 못 읽으면 원본을 따로 두고 덮어쓰지 않음.</summary>
    public sealed class MarkingSave : SerializableDataExtensionBase
    {
        const string Key = "RoadManager.Markings";
        const uint Magic = 0x524D4D31; // "RMM1"
        const int Format = 1;

        /// <summary>배열째 바꿔 끼움(저장은 시뮬레이션 스레드, 그리기는 메인 스레드).</summary>
        internal static volatile Marking[] All = new Marking[0];

        static byte[] whole;
        static readonly List<byte[]> unread = new();
        static bool blocked;
        static Exception trouble;

        internal static void Clear()
        {
            All = new Marking[0];
            whole = null;
            unread.Clear();
            trouble = null;
            blocked = false;
        }

        internal static Marking Find(ushort node)
        {
            foreach (var m in All)
                if (m.Node == node && Paint.Alive(m)) return m;
            return null;
        }

        internal static Marking[] Replaced(Marking[] all, Marking[] added)
        {
            var nodes = new HashSet<ushort>();
            foreach (var m in added) nodes.Add(m.Node);
            var replaced = new List<Marking>();
            foreach (var m in all)
                if (nodes.Contains(m.Node)) replaced.Add(m);
            return replaced.ToArray();
        }

        // 같은 번호에 나중에 그린 마킹을 보호하려고 삭제는 참조로, 복원은 번호로 판정.
        internal static Marking[] Merge(Marking[] all, Marking[] remove, Marking[] add)
        {
            var drop = new HashSet<Marking>(remove);
            var nodes = new HashSet<ushort>();
            var result = new List<Marking>(all.Length + add.Length);
            foreach (var m in all)
            {
                if (drop.Contains(m)) continue;
                result.Add(m);
                nodes.Add(m.Node);
            }
            foreach (var m in add)
                if (nodes.Add(m.Node)) result.Add(m);
            return result.ToArray();
        }

        public override void OnLoadData()
        {
            Clear();
            byte[] data;
            try
            {
                data = serializableDataManager.LoadData(Key);
            }
            catch (Exception e)
            {
                blocked = true;
                CSModernLog.Exception(e, "노면 표시 저장 꺼내기 · 이번에는 덮어쓰지 않음");
                return;
            }
            if (data == null || data.Length == 0) return;
            try
            {
                All = Unpack(data, unread);
                if (unread.Count > 0) CSModernLog.Exception(trouble, "노면 표시 하나 읽기 · 원본을 두고 건너뜀");
                CSModernLog.Info($"노면 표시 {All.Length}곳 읽음" + (unread.Count > 0 ? $" · 못 읽은 {unread.Count}곳은 원본을 둠" : ""));
            }
            catch (Exception e)
            {
                unread.Clear();
                whole = data;
                CSModernLog.Exception(e, "노면 표시 저장 읽기 · 원본을 통째로 둠");
            }
        }

        public override void OnSaveData()
        {
            if (blocked) return;
            try
            {
                if (whole != null)
                {
                    Signs.SignSave.Aside(serializableDataManager, Key, whole);
                    whole = null;
                }
                var all = All;
                var nodes = Singleton<NetManager>.instance.m_nodes.m_buffer;
                if (all.Length + unread.Count > 0) serializableDataManager.SaveData(Key, Pack(all, unread, m => Paint.Alive(m) ? Marking.Closed(m.ArmMask, k => nodes[m.Node].GetSegment(k)) : m.ArmMask));
                else serializableDataManager.EraseData(Key);
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "노면 표시 저장 쓰기");
            }
        }

        internal static byte[] Pack(Marking[] all, List<byte[]> raw, Func<Marking, byte> mask = null)
        {
            using var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Magic);
            w.Write(Format);
            w.Write(all.Length + raw.Count);
            foreach (var m in all)
            {
                using var one = new MemoryStream();
                m.Write(new BinaryWriter(one), mask == null ? m.ArmMask : mask(m));
                w.Write((int)one.Length);
                w.Write(one.GetBuffer(), 0, (int)one.Length);
            }
            foreach (var b in raw)
            {
                w.Write(b.Length);
                w.Write(b);
            }
            w.Flush();
            return ms.ToArray();
        }

        internal static Marking[] Unpack(byte[] data, List<byte[]> raw)
        {
            using var ms = new MemoryStream(data);
            var r = new BinaryReader(ms);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("머리 표가 다름");
            int format = r.ReadInt32(), n = r.ReadInt32();
            if (format != Format) throw new InvalidDataException("모르는 저장 판 " + format);
            if (n < 0 || n > data.Length / 4) throw new InvalidDataException("노면 표시 개수가 이상함");
            var all = new List<Marking>();
            for (int i = 0; i < n; i++)
            {
                int len = r.ReadInt32();
                if (len < 0 || len > ms.Length - ms.Position) throw new InvalidDataException("잘린 저장");
                var block = r.ReadBytes(len);
                try
                {
                    all.Add(Marking.Read(new BinaryReader(new MemoryStream(block))));
                }
                catch (Exception e)
                {
                    raw.Add(block);
                    trouble = e;
                }
            }
            return all.ToArray();
        }
    }
}
