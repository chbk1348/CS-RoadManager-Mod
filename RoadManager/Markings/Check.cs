using System.Collections.Generic;
using UnityEngine;

namespace RoadManager.Markings
{
    /// <summary>노면 표시 자가 검사(문제 없으면 null). 게임 밖에서도 돌아감.</summary>
    internal static class Check
    {
        internal static string Run()
        {
            // 구간 병합: 좁은 중앙분리대(1m)는 합치고, 넓은 분리대(3m)는 나눔
            var merged = Paint.MergeBands(new List<Band> { new(-6f, -0.5f), new(0.5f, 6f) }, 2.5f);
            if (merged.Count != 1 || merged[0].A != -6f || merged[0].B != 6f) return "좁은 분리대 병합";
            var split = Paint.MergeBands(new List<Band> { new(-8f, -2f), new(2f, 8f) }, 2.5f);
            if (split.Count != 2 || split[0].B != -2f || split[1].A != 2f) return "넓은 분리대 분리";

            // 횡단보도 줄무늬: 폭 7m 안 좌우 대칭
            var stripes = Paint.Stripes(-3.5f, 3.5f);
            if (stripes.Count < 6 || Mathf.Abs((stripes[0].A + stripes[stripes.Count - 1].B)) > 0.001f) return "줄무늬 대칭";
            if (Paint.Stripes(0f, 0.2f).Count != 0) return "좁은 구간 줄무늬";

            // 좁은 교차로 클램프: 중심 1.5m 안으로 침범하지 않음
            Paint.CrosswalkSpan(12f, 3.2f, 4.5f, out float f1, out float b1);
            if (Mathf.Abs(b1 - (-1f)) > 0.001f || Mathf.Abs(f1 - (-4.2f)) > 0.001f) return "일반 교차로 위치";
            Paint.CrosswalkSpan(3f, 3.2f, 0f, out float f2, out float b2);
            if (-f2 > 1.501f || Mathf.Abs((b2 - f2) - 3.2f) > 0.001f) return "좁은 교차로 클램프";
            // 넓은 길과 만나는 좁은 교차로: 그 길의 차도까지 나가지 않고, 나란한 길은 셈하지 않음
            Paint.CrosswalkSpan(10f, 3.6f, Paint.Crossing(Vector3.forward, Vector3.right, 6.4f), out float f3, out float b3);
            if (Mathf.Abs(f3 - (-3.6f)) > 0.001f || Mathf.Abs(b3) > 0.001f) return "가로지르는 길의 차도 " + f3;
            if (Paint.Crossing(Vector3.forward, Vector3.back, 6.4f) != 0f) return "나란한 길";

            // 사각형 법선이 항상 위(+Y)를 보고 감기 방향이 맞음
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var u = new List<Vector2>();
            var t = new List<int>();
            Paint.Quad(v, n, u, t, new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1));
            Paint.Quad(v, n, u, t, new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, 0));
            for (int i = 0; i < t.Count; i += 3)
            {
                var c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (c.y <= 0f || n[t[i]].y <= 0f) return "사각형 법선 방향";
            }

            // 저장 왕복(65535 넘는 번호 포함) 및 손상 원본 보존
            var raw = new List<byte[]>();
            var m = new Marking { Node = 40000, At = new Vector3(12.5f, 3.2f, -45.7f), Crosswalk = true, StopLine = false, Japan = true, ArmMask = 0b10101 };
            raw.Add(new byte[] { 1, 2, 3 });
            var broken = new List<byte[]>();
            var back = MarkingSave.Unpack(MarkingSave.Pack(new[] { m }, raw), broken);
            if (back.Length != 1 || broken.Count != 1 || back[0].Node != 40000 || back[0].StopLine || !back[0].Japan || back[0].ArmMask != 0b10101 || (back[0].At - m.At).sqrMagnitude > 1e-5f) return "노면 표시 저장 왕복";

            // 둘째 칸의 길을 철거하고 다시 열면 셋째가 둘째로 당겨짐
            if (Marking.Closed(0b11111011, k => (ushort)(k == 1 || k > 3 ? 0 : k + 1)) != 0b11111101 || Marking.Closed(0b11111101, k => (ushort)(k == 1 || k > 3 ? 0 : k + 1)) != 0xFF) return "철거 뒤 진입로 칸";

            var old = new Marking { Node = 1, ArmMask = 5 };
            var made = new Marking { Node = 1 };
            var other = new Marking { Node = 2 };
            var later = new Marking { Node = 3 };
            var again = new Marking { Node = 2 };
            Marking[] before = [old, m], added = [made, other];
            var replaced = MarkingSave.Replaced(before, added);
            var marked = MarkingSave.Merge(before, replaced, added);
            if (marked.Length != 3 || marked[0] != m || marked[1] != made || marked[2] != other || before[0] != old) return "기존 마킹 교체";

            // 자동 마킹 뒤 삭제 · 추가 · 같은 번호에 다시 그린 결과는 모두 유지.
            var changed = MarkingSave.Merge(marked, [m, other], [later, again]);
            var undone = MarkingSave.Merge(changed, added, replaced);
            if (undone.Length != 3 || undone[0] != later || undone[1] != again || undone[2] != old || old.ArmMask != 5) return "자동 마킹 되돌리기";
            var redrawn = new Marking { Node = old.Node };
            var kept = MarkingSave.Merge([redrawn, other], added, replaced);
            if (kept.Length != 1 || kept[0] != redrawn) return "교체 뒤 다시 그린 마킹 보호";
            var restored = MarkingSave.Merge([later, made], [], before);
            if (restored.Length != 3 || restored[0] != later || restored[1] != made || restored[2] != m) return "모두 지우기 되돌리기";
            var single = MarkingSave.Merge([made], [], [old]);
            if (single.Length != 1 || single[0] != made) return "교차로 지우기 되돌리기 중복";
            return null;
        }
    }
}
