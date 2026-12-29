using System.Collections.Generic;
using RoadManager.Signs;

namespace RoadManager.Roads
{
    /// <summary>안내판의 노선 칸을 노선에 이음: 노선을 고치면 이어진 판의 번호 · 이름도 바뀜. 칸을 손으로 고치면 끊어짐.</summary>
    internal static class Links
    {
        /// <summary>이 칸에서 시작하는 노선 묶음의 칸 수: 2 = 종류 · 번호, 3 = 번호 · 도로 이름 · 로마자(일본 고속도로), 0 = 아님.</summary>
        internal static int Slot(FieldDef[] d, int i) => d[i].Type == Field.Route ? 2 : d[i].Type == Field.Number && i + 2 < d.Length && d[i + 1].Name == "도로 이름" ? 3 : 0;

        /// <summary>이 칸에 넣을 수 있는 노선. 한국 지방도는 판에 쓸 표시가 없어 뺌.</summary>
        internal static bool Suits(Line l, bool korean, int slot) => l.Japan != korean && (slot == 3 ? l.Kind == LineKind.Highway : korean ? l.Kind != LineKind.Local : l.Kind != LineKind.Highway);

        internal static void Tie(Sign s, int i, Line l)
        {
            Untie(s, i);
            s.Link[i] = l.Id;
            Write(s, i, l);
        }

        /// <summary>저절로 이음(손으로 고치면 Untie 가 표시를 지움). 글이나 연결이 바뀌면 true.</summary>
        internal static bool Follow(Sign s, int i, Line l)
        {
            int size = Slot(Faces.Defs(s.Kind), i);
            string was = s.Text[i] + "\n" + s.Text[i + 1] + "\n" + (size > 2 ? s.Text[i + 2] : "");
            bool same = s.Link[i] == l.Id;
            Tie(s, i, l);
            s.Auto |= 1 << i;
            return !same || was != s.Text[i] + "\n" + s.Text[i + 1] + "\n" + (size > 2 ? s.Text[i + 2] : "");
        }

        static void Write(Sign s, int i, Line l)
        {
            if (Slot(Faces.Defs(s.Kind), i) == 3)
            {
                s.Text[i] = l.No;
                s.Text[i + 1] = l.Name;
                s.Text[i + 2] = l.Roman;
                return;
            }
            s.Text[i] = l.Kind == LineKind.Highway ? "e" : l.Kind == LineKind.National ? "n" : "p";
            s.Text[i + 1] = l.No;
        }

        /// <summary>손으로 고친 칸이 든 묶음을 끊음.</summary>
        internal static void Untie(Sign s, int field)
        {
            var d = Faces.Defs(s.Kind);
            for (int i = field; i >= 0 && i > field - 3; i--)
                if (Slot(d, i) > field - i)
                {
                    s.Link[i] = 0;
                    s.Auto &= ~(1 << i);
                }
        }

        /// <summary>노선을 고친 뒤 이어진 판들을 다시 적음. 맞지 않게 된 것(나라 · 종류가 바뀜)은 끊음.</summary>
        internal static void Refresh(Line l)
        {
            foreach (var s in SignSave.All) Refresh(s, l);
        }

        internal static void Refresh(Sign s, Line l)
        {
            for (int i = 0; i < s.Link.Length; i++)
            {
                if (s.Link[i] != l.Id) continue;
                if (Suits(l, Faces.Korean(s.Kind), Slot(Faces.Defs(s.Kind), i))) Write(s, i, l);
                else s.Link[i] = 0;
                World.Free(s);
            }
        }

        internal static int Count(Line l)
        {
            int n = 0;
            foreach (var s in SignSave.All)
                if (System.Array.IndexOf(s.Link, l.Id) >= 0) n++;
            return n;
        }
    }
}
