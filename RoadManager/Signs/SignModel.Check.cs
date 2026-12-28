using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace RoadManager.Signs
{
    internal sealed partial class SignModel
    {
        /// <summary>
        /// 자가 검사(문제 없으면 null): 저장하고 다시 읽기 · 판이 기둥 안에 들고 서로 안 겹침 · 면이 바깥을 봄. 게임 밖에서도 돌아감.
        /// dump = 모양을 적을 폴더(눈으로 볼 때, 없으면 null).
        /// </summary>
        internal static string SelfCheck(byte[] file, string dump)
        {
            parts = Read(file);
            for (int k = 0; k < 4; k++)
                for (int lanes = 1; lanes <= 6; lanes++)
                    foreach (bool left in new[] { false, true })
                    {
                        string bad = CheckOne((Kind)k, lanes, left, dump);
                        if (bad != null) return $"{(Kind)k} {lanes}차로 {(left ? "왼쪽" : "오른쪽")}: {bad}";
                    }
            return SignTool.Round(44f) == 40 && SignTool.Round(310f) == 300 && SignTool.Round(1240f) == 1200 && SignTool.Round(2f) == 10 ? null : "거리 어림";
        }

        static string CheckOne(Kind k, int lanes, bool left, string dump)
        {
            float w = lanes * 3.6f, edge = w * 0.5f + 1f;
            var s = Sign.New(k);
            s.Left = left;
            s.Lanes = lanes;
            s.LaneL = -w * 0.5f;
            s.LaneR = w * 0.5f;
            s.PostL = -edge - 0.9f;
            s.PostR = edge + 0.9f;
            s.Room = Mathf.Max(1.8f, Mathf.Min(2, lanes) * 3.6f * 0.92f);
            s.Reach = SignTool.ReachOf(k, s.Room);
            s.Distance = 300;
            s.Yaw = 30f;
            var raw = new List<byte[]>();
            var back = SignSave.Unpack(SignSave.Pack(new[] { s, s }, raw), raw);
            if (raw.Count > 0 || back.Count != 2 || string.Join("|", back[1].Text) != string.Join("|", s.Text) || back[1].PostR != s.PostR || back[1].Left != left || back[1].Lanes != lanes || back[1].Yaw != 30f) return "저장하고 읽은 것이 다름";
            s = back[0];
            var all = Arrange(s);
            if (all.Length == 0) return "판 없음";
            for (int i = 0; i < all.Length; i++)
            {
                var a = all[i];
                if (a.Width < 1f || a.Width > 24f) return "판 폭 " + a.Width;
                if (Faces.Gantry(k) && (a.X - a.Width * 0.5f < s.PostL || a.X + a.Width * 0.5f > s.PostR)) return "판이 기둥 밖 " + i;
                if (!Faces.Gantry(k) && Mathf.Abs(a.X) < a.Width * 0.5f + 0.15f) return "판이 기둥에 닿음";
                for (int j = 0; j < i; j++)
                {
                    var b = all[j];
                    if (Mathf.Abs(a.X - b.X) < (a.Width + b.Width) * 0.5f - 0.01f && a.Y < b.Y + b.Plate.Tall(b.Width) && b.Y < a.Y + a.Plate.Tall(a.Width)) return $"판 {j} · {i} 겹침";
                }
            }
            for (int lod = 0; lod < 2; lod++)
            {
                var m = Frame(s, all, lod == 1);
                if (m.V.Count > 65000) return "꼭짓점 " + m.V.Count;
                for (int i = 0; i < m.T.Count; i += 3)
                {
                    Vector3 a = m.V[m.T[i]], n = Vector3.Cross(m.V[m.T[i + 1]] - a, m.V[m.T[i + 2]] - a);
                    if (n.magnitude > 1e-6f && Vector3.Dot(n, m.N[m.T[i]] + m.N[m.T[i + 1]] + m.N[m.T[i + 2]]) < 0f) return "뒤집힌 면 " + i;
                }
                if (dump == null) continue;
                var o = new StringBuilder();
                for (int i = 0; i < m.V.Count; i++) o.Append($"v {m.V[i].x} {m.V[i].y} {m.V[i].z} {m.U[i].x} {m.U[i].y}\n");
                for (int i = 0; i < m.T.Count; i += 3) o.Append("f ").Append(m.T[i]).Append(' ').Append(m.T[i + 1]).Append(' ').Append(m.T[i + 2]).Append('\n');
                foreach (var p in all) o.Append($"p {p.X} {p.Y} {p.Z} {p.Width} {p.Plate.Tall(p.Width)}\n");
                File.WriteAllText(Path.Combine(dump, $"{(int)k}-{lanes}-{(left ? "L" : "R")}-{lod}.txt"), o.ToString());
            }
            return null;
        }
    }
}
