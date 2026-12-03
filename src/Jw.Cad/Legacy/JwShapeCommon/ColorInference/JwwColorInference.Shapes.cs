namespace JwShapeCommon.ColorInference;

/// <summary>形の検出（すべて格子で近傍だけを調べる。大きな図面でも線数にほぼ比例する時間で終わる）。</summary>
public sealed partial class JwwColorInference
{
    static (long, long) Cell(CPoint p, double size) => ((long)Math.Floor(p.X / size), (long)Math.Floor(p.Y / size));

    static Dictionary<(long, long), List<int>> Grid(IReadOnlyList<CPoint> pts, double size)
    {
        var g = new Dictionary<(long, long), List<int>>();
        for (int i = 0; i < pts.Count; i++)
        {
            var k = Cell(pts[i], size);
            if (!g.TryGetValue(k, out var l)) g[k] = l = new List<int>();
            l.Add(i);
        }
        return g;
    }

    static IEnumerable<int> Near(Dictionary<(long, long), List<int>> g, CPoint p, double size)
    {
        var (cx, cy) = Cell(p, size);
        for (long dx = -1; dx <= 1; dx++)
            for (long dy = -1; dy <= 1; dy++)
                if (g.TryGetValue((cx + dx, cy + dy), out var l)) foreach (var i in l) yield return i;
    }

    /// <summary>2 線分が互いの内部で交わる（端点での接触は除く）。</summary>
    static bool ProperlyCross(CSegment a, CSegment b)
    {
        static double Cr(CPoint o, CPoint p, CPoint q) => (p.X - o.X) * (q.Y - o.Y) - (p.Y - o.Y) * (q.X - o.X);
        double tol = 1e-9 * Math.Max(1, a.Len * b.Len);
        double d1 = Cr(a.A, a.B, b.A), d2 = Cr(a.A, a.B, b.B), d3 = Cr(b.A, b.B, a.A), d4 = Cr(b.A, b.B, a.B);
        return ((d1 > tol && d2 < -tol) || (d1 < -tol && d2 > tol)) && ((d3 > tol && d4 < -tol) || (d3 < -tol && d4 > tol));
    }

    static bool IsSquareish(double w, double h) => w > 0 && h > 0 && Math.Max(w, h) / Math.Min(w, h) <= 1.6;

    /// <summary>正方形 solid と「三角形 2 枚で正方形」になる組の中心。組にならなかった三角形を leftover に返す。</summary>
    List<CPoint> SquaresFromSolids(List<CSolid> sols, out List<CSolid> leftover)
    {
        var centers = new List<CPoint>();
        var tris = new List<CSolid>();
        foreach (var s in sols)
        {
            if (s.IsTriangle) tris.Add(s);
            else if (IsSquareish(s.MaxX - s.MinX, s.MaxY - s.MinY)) centers.Add(s.Center);
        }
        var used = new bool[tris.Count];
        double eps = Real(5), cell = Real(100);
        var grid = Grid(tris.Select(t => t.Center).ToList(), cell);
        for (int i = 0; i < tris.Count; i++)
        {
            if (used[i]) continue;
            foreach (var j in Near(grid, tris[i].Center, cell))
            {
                if (j <= i || used[j]) continue;
                var a = tris[i]; var b = tris[j];
                double x1 = Math.Min(a.MinX, b.MinX), x2 = Math.Max(a.MaxX, b.MaxX), y1 = Math.Min(a.MinY, b.MinY), y2 = Math.Max(a.MaxY, b.MaxY);
                // 2 枚の外接矩形が一致し、斜辺を共有する（共有頂点 2 つ）
                if (Math.Abs((x2 - x1) - (a.MaxX - a.MinX)) > eps || Math.Abs((y2 - y1) - (a.MaxY - a.MinY)) > eps) continue;
                if (Math.Abs((x2 - x1) - (b.MaxX - b.MinX)) > eps || Math.Abs((y2 - y1) - (b.MaxY - b.MinY)) > eps) continue;
                int shared = a.Distinct().Count(p => b.Distinct().Any(q => (p - q).Len < eps));
                if (shared != 2 || !IsSquareish(x2 - x1, y2 - y1)) continue;
                used[i] = used[j] = true;
                centers.Add(new CPoint((x1 + x2) / 2, (y1 + y2) / 2));
                break;
            }
        }
        leftover = tris.Where((t, i) => !used[i]).ToList();
        return centers;
    }

    /// <summary>
    /// 水平 2 本・垂直 2 本で閉じた小さな正方形の中心。
    /// dropCrossed：他の線と内部で交差する線を先に除く（解析側の線モードの柱と同じ扱い：対角線入りの箱は柱にしない）。
    /// </summary>
    List<CPoint> SquaresFromLines(List<CSegment> sens, bool dropCrossed = false)
    {
        double eps = Real(5), cell = Real(1200);
        if (dropCrossed)
        {
            var grid = Grid(sens.Select(s => s.Mid).ToList(), cell);
            var crossed = new bool[sens.Count];
            for (int i = 0; i < sens.Count; i++)
                foreach (var j in Near(grid, sens[i].Mid, cell))
                    if (j > i && ProperlyCross(sens[i], sens[j])) crossed[i] = crossed[j] = true;
            sens = sens.Where((s, i) => !crossed[i]).ToList();
        }
        var hs = sens.Where(s => s.IsH && !s.IsV).Select(s => (y: s.A.Y, x1: Math.Min(s.A.X, s.B.X), x2: Math.Max(s.A.X, s.B.X))).ToList();
        var vs = sens.Where(s => s.IsV && !s.IsH).Select(s => (x: s.A.X, y1: Math.Min(s.A.Y, s.B.Y), y2: Math.Max(s.A.Y, s.B.Y))).ToList();
        var vGrid = Grid(vs.Select(v => new CPoint(v.x, v.y1)).ToList(), cell);
        var res = new HashSet<CPoint>();
        foreach (var g in hs.GroupBy(h => (Math.Round(h.x1 / eps), Math.Round(h.x2 / eps))))
        {
            var list = g.OrderBy(h => h.y).ToList();
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    var a = list[i]; var b = list[j];
                    double w = a.x2 - a.x1, h = b.y - a.y;
                    if (h > w * 1.6) break;
                    if (h < eps || !IsSquareish(w, h)) continue;
                    bool Side(double x) => Near(vGrid, new CPoint(x, a.y), cell)
                        .Any(k => Math.Abs(vs[k].x - x) < eps && vs[k].y1 <= a.y + eps && vs[k].y2 >= b.y - eps);
                    if (Side(a.x1) && Side(a.x2)) res.Add(new CPoint(Math.Round((a.x1 + a.x2) / 2, 4), Math.Round((a.y + b.y) / 2, 4)));
                }
        }
        return res.ToList();
    }

    /// <summary>端点を共有する 3 本の線で閉じた三角形（重心と外接矩形の大きさ）。</summary>
    List<(CPoint c, double size)> TrianglesFromLines(List<CSegment> sens)
    {
        double eps = Real(5);
        bool Same(CPoint a, CPoint b) => (a - b).Len < eps;
        var ends = new List<CPoint>(); var owner = new List<int>();
        for (int i = 0; i < sens.Count; i++) { ends.Add(sens[i].A); owner.Add(i); ends.Add(sens[i].B); owner.Add(i); }
        var grid = Grid(ends, eps * 2);
        IEnumerable<int> Touching(CPoint p) => Near(grid, p, eps * 2).Where(e => Same(ends[e], p)).Select(e => owner[e]).Distinct();
        var res = new Dictionary<CPoint, double>();
        for (int i = 0; i < sens.Count; i++)
        {
            var a = sens[i];
            if (a.Len < eps) continue;
            foreach (var sp in new[] { a.A, a.B })
            {
                CPoint ea = Same(a.A, sp) ? a.B : a.A;
                foreach (var j in Touching(sp))
                {
                    if (j <= i) continue;
                    var b = sens[j];
                    CPoint eb = Same(b.A, sp) ? b.B : b.A;
                    if (Same(ea, eb)) continue;
                    if (!Touching(ea).Any(k => k != i && k != j && (Same(sens[k].A, eb) || Same(sens[k].B, eb)))) continue;
                    var c = new CPoint(Math.Round((sp.X + ea.X + eb.X) / 3, 3), Math.Round((sp.Y + ea.Y + eb.Y) / 3, 3));
                    double size = Math.Max(Math.Max(sp.X, Math.Max(ea.X, eb.X)) - Math.Min(sp.X, Math.Min(ea.X, eb.X)),
                                           Math.Max(sp.Y, Math.Max(ea.Y, eb.Y)) - Math.Min(sp.Y, Math.Min(ea.Y, eb.Y)));
                    res[c] = size;
                }
            }
        }
        return res.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    /// <summary>ほぼ等長の斜線 2 本が互いの中点付近で交わる「×」の中心。</summary>
    List<CPoint> Crosses(List<CSegment> diag)
    {
        var res = new List<CPoint>();
        var used = new bool[diag.Count];
        double cell = Real(150);
        var grid = Grid(diag.Select(d => d.Mid).ToList(), cell);
        for (int i = 0; i < diag.Count; i++)
        {
            if (used[i]) continue;
            foreach (var j in Near(grid, diag[i].Mid, cell))
            {
                if (j <= i || used[j]) continue;
                var a = diag[i]; var b = diag[j];
                if ((a.Mid - b.Mid).Len > a.Len * 0.15) continue;
                if (Math.Abs(a.Len - b.Len) > Math.Max(a.Len, b.Len) * 0.2) continue;
                var da = a.B - a.A; var db = b.B - b.A;
                double cos = Math.Abs((da.X * db.X + da.Y * db.Y) / (a.Len * b.Len));
                if (cos > 0.5) continue; // ほぼ直交（60° 以上）
                used[i] = used[j] = true;
                res.Add(a.Mid);
                break;
            }
        }
        return res;
    }
}
