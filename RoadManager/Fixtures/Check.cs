using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RoadManager.Fixtures
{
    /// <summary>시설물 자가 검사(문제 없으면 null). 게임 밖에서도 돌아감. dump = 모양을 적을 폴더(없으면 null).</summary>
    internal static class Check
    {
        internal static string Run(string dump)
        {
            // 반지름 60m 로 굽고 오르는 길 100m
            var arc = new List<Vector3>();
            for (int i = 0; i <= 50; i++)
            {
                float a = i * 2f / 60f;
                arc.Add(new Vector3(60f * Mathf.Sin(a), i * 0.04f, 60f - 60f * Mathf.Cos(a)));
            }
            var run = Tracer.Even(arc);
            if (run == null || run.Length != 26 || (run[25] - arc[50]).magnitude > 0.01f || Mathf.Abs(Vector3.Distance(run[3], run[4]) - 4f) > 0.05f) return "고른 간격 " + run?.Length;
            if (Tracer.Even(new List<Vector3> { Vector3.zero, new(5f, 0f, 0f) }) != null) return "짧은 토막";
            if (Sweep.Step(3f, 0, 9) != 1.5f || Sweep.Step(3f, 1, 9) != 2.5f || Sweep.Step(3f, 4, 9) != 3f || Sweep.Step(2f, 8, 9) != 1f || Sweep.Step(5f, 7, 9) != 4f) return "벽 끝 단";
            // 동쪽으로 가는 길의 오른쪽(남쪽) 길가에 정류장: 오른쪽 앞뒤 10m 만 비움
            var stop = new List<Vector3> { new(50f, 0f, -8f) };
            bool At(float x, float side) => Tracer.Stopped(stop, new Vector3(x, 0f, 0f), Vector3.right, Vector3.back, side);
            if (!At(50f, 1f) || !At(41f, 1f) || At(39f, 1f) || At(50f, -1f)) return "정류장 앞 비우기";
            var raw = new List<byte[]>();
            var broken = new List<byte[]>();
            for (int v = 0; v < 24; v++)
            {
                var f = new Fixture { Kind = (FixKind)(v % 3), Japan = (v & 4) != 0, Glare = (v & 8) != 0, Metal = (v & 8) == 0, Height = v % 2 == 0 ? (byte)3 : (byte)5, Right = v >= 12, Runs = new[] { run } };
                var back = FixtureSave.Unpack(FixtureSave.Pack(new[] { f, f }, raw), raw)[1];
                if (back.Kind != f.Kind || back.Glare != f.Glare || back.Metal != f.Metal || back.Height != f.Height || back.Right != f.Right || back.Runs[0].Length != run.Length || back.Runs[0][7] != run[7]) return "시설물 저장하고 읽기";
                var chunks = Fences.Split(f);
                if (chunks.Length != 2 || chunks[0].To != chunks[1].From || chunks[1].To != run.Length - 1) return "덩어리 나누기";
                int fine = 0, rough = 0;
                foreach (var c in chunks)
                    foreach (bool low in new[] { false, true })
                    {
                        var s = Sweep.Build(f, c.Run, c.From, c.To, low, out var glass);
                        if (glass != null != (f.Kind == FixKind.Wall && !f.Metal)) return "투명판";
                        string bad = Faces(s) ?? (glass != null ? Faces(glass) : null) ?? (c.From == 0 ? Side(f, s, c) : null);
                        if (bad != null) return $"{f.Kind} {v} {(low ? "먼" : "가까운")} 모양: {bad}";
                        if (low) rough += s.T.Count / 3;
                        else fine += s.T.Count / 3;
                        if (dump != null && c.From == 0) Write(System.IO.Path.Combine(dump, $"fix-{v}-{(low ? 1 : 0)}.txt"), s, glass);
                    }
                if (rough * 2 > fine) return $"먼 모양이 가볍지 않음 {f.Kind} {fine} {rough}";
            }
            var net = new Fixture { Kind = FixKind.Asset, Asset = "123.벽_Data", Centre = true, Flip = true, Segs = new[] { new Fixture.Piece { Id = 7, Built = 5 }, new Fixture.Piece { Id = 40000, Built = 4000000000 } }, Runs = new[] { run } };
            // 못 읽는 것이 끼어도 나머지는 살고 원본은 그대로 남음
            raw.Add(new byte[] { 9, 9, 9 });
            var some = FixtureSave.Unpack(FixtureSave.Pack(new[] { net }, raw), broken);
            if (some.Length != 1 || broken.Count != 1 || broken[0].Length != 3) return "못 읽은 시설물 두기";
            var read = some[0];
            if (read.Asset != net.Asset || !read.Centre || !read.Flip || read.Segs.Length != 2 || read.Segs[1].Id != 40000 || read.Segs[1].Built != 4000000000 || read.Runs[0].Length != run.Length) return "에셋 시설물 저장하고 읽기";
            // 곧은 길 640m 는 64m 씩 열, 반지름 60m 굽은 길은 어긋나지 않게
            var line = new List<Vector3>();
            for (int i = 0; i <= 320; i++) line.Add(new Vector3(i * 2f, 0f, 0f));
            var cut = Walls.Cut(Tracer.Even(line), 64f);
            if (cut.Count != 11 || cut[0] != 0 || cut[10] != 160) return "곧은 구간 나누기 " + cut.Count;
            cut = Walls.Cut(run, 64f);
            if (cut[0] != 0 || cut[cut.Count - 1] != run.Length - 1 || cut.Count < 3 || cut.Count > 8) return "굽은 구간 나누기 " + cut.Count;
            for (int i = 1; i < cut.Count; i++)
                if (cut[i] <= cut[i - 1]) return "구간 차례";
            return null;
        }

        /// <summary>면이 법선과 같은 쪽을 보고, 꼭짓점 수가 한 덩어리에 들어감.</summary>
        static string Faces(Sweep s)
        {
            if (s.V.Count > 65000 || s.N.Count != s.V.Count || s.U.Count != s.V.Count) return "꼭짓점 " + s.V.Count;
            for (int i = 0; i < s.T.Count; i += 3)
            {
                Vector3 a = s.V[s.T[i]], n = Vector3.Cross(s.V[s.T[i + 1]] - a, s.V[s.T[i + 2]] - a);
                if (n.magnitude > 1e-6f && Vector3.Dot(n, s.N[s.T[i]]) < 0f) return "뒤집힌 면 " + i;
            }
            return null;
        }

        /// <summary>가드레일 기둥은 길 바깥에, 보는 길 쪽에. 벽과 분리대는 선에서 멀리 벗어나지 않음.</summary>
        static string Side(Fixture f, Sweep s, Chunk c)
        {
            Vector3 go = c.Run[c.From + 1] - c.Run[c.From], right = new Vector3(go.z, 0f, -go.x).normalized;
            float min = float.MaxValue, max = float.MinValue;
            foreach (var p in s.V)
            {
                if (p.magnitude > 1.5f) continue;
                float x = Vector3.Dot(p, right) * (f.Right ? 1f : -1f);
                min = Mathf.Min(min, x);
                max = Mathf.Max(max, x);
            }
            if (f.Kind == FixKind.Rail) return min < -0.02f && min > -0.12f && max > 0.1f && max < 0.40f ? null : $"기둥 쪽 {min} {max}";
            return Mathf.Abs(min) < 0.5f && Mathf.Abs(max) < 0.5f ? null : $"폭 {min} {max}";
        }

        static void Write(string path, Sweep s, Sweep glass)
        {
            var o = new StringBuilder();
            int from = 0;
            foreach (var m in new[] { s, glass })
            {
                if (m == null) continue;
                for (int i = 0; i < m.V.Count; i++) o.Append($"v {m.V[i].x} {m.V[i].y} {m.V[i].z} {m.U[i].x} {m.U[i].y} {m.N[i].x} {m.N[i].y} {m.N[i].z}\n");
                for (int i = 0; i < m.T.Count; i += 3) o.Append(m == s ? "f " : "g ").Append(from + m.T[i]).Append(' ').Append(from + m.T[i + 1]).Append(' ').Append(from + m.T[i + 2]).Append('\n');
                from += m.V.Count;
            }
            System.IO.File.WriteAllText(path, o.ToString());
        }
    }
}
