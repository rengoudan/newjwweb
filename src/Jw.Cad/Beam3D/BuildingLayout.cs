namespace Jw.Cad.Beam3D;

/// <summary>階の図面座標 → 全体座標の平行移動。Method＝どう決めたか（画面表示用）。</summary>
public sealed record FloorOffset(double Dx, double Dy, string Method, bool IsManual = false);

/// <summary>柱の上端の状態（色分け）。</summary>
public enum PillarState
{
    /// <summary>上の階の叉線と一致。</summary>
    Matched = 0,
    /// <summary>上の階に叉線が無い（確かめられない）。</summary>
    NoMarks = 1,
    /// <summary>上の階なし（階高で仮表示）。</summary>
    NoUpper = 2,
    /// <summary>上の階の叉線と一致しない。</summary>
    Unmatched = 3,
}

/// <summary>1 つの階の置き方。MissMarks＝上の階の叉線のうち、この階に柱が無いもの（全体座標）。</summary>
public sealed record BuildingFloorLayout(string Id, FloorOffset Offset, IReadOnlyList<PillarState> PillarStates, IReadOnlyList<double[]> MissMarks);

/// <summary>階どうしの位置合わせと、柱と上の階の叉線の突き合わせ（旧版 FloorAligner と Building3DView.Show）。</summary>
public static class BuildingLayout
{
    private const double MatchTolerance = 150, GridTolerance = 50;

    /// <param name="floors">下の階から順。</param>
    /// <param name="manual">手で調整した位置（階 Id → [dx, dy]）。無い階は下の階に合わせて自動。</param>
    public static List<BuildingFloorLayout> Compute(IReadOnlyList<BuildingFloor> floors, IReadOnlyDictionary<string, double[]> manual)
    {
        var offsets = new List<FloorOffset>();
        for (var i = 0; i < floors.Count; i++)
            offsets.Add(manual.TryGetValue(floors[i].Id, out var v) && v.Length >= 2 ? new FloorOffset(v[0], v[1], "手で調整", true)
                : i == 0 ? new FloorOffset(0, 0, "一番下の階（基準）")
                : Align(floors[i - 1], offsets[i - 1], floors[i]));

        return floors.Select((f, i) =>
        {
            var o = offsets[i];
            var up = i + 1 < floors.Count ? floors[i + 1] : null;
            var marks = up?.DownMarks.Select(m => (X: m[0] + offsets[i + 1].Dx, Y: m[1] + offsets[i + 1].Dy)).ToList() ?? [];
            var states = f.Pillars.Select(p => up is null ? PillarState.NoUpper : marks.Count == 0 ? PillarState.NoMarks
                : Points(p).Any(q => marks.Any(m => Near(m, (q.X + o.Dx, q.Y + o.Dy)))) ? PillarState.Matched : PillarState.Unmatched).ToList();
            var points = f.Pillars.SelectMany(Points).Select(q => (X: q.X + o.Dx, Y: q.Y + o.Dy)).ToList();
            return new BuildingFloorLayout(f.Id, o, states, marks.Where(m => !points.Any(q => Near(q, m))).Select(m => new[] { m.X, m.Y }).ToList());
        }).ToList();
    }

    private static bool Near((double X, double Y) a, (double X, double Y) b) =>
        (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) <= MatchTolerance * MatchTolerance;

    /// <summary>柱の竖柱の中心（K 柱は 2 本＋中心）。叉線が柱ごと・竖柱ごとどちらで描かれても当たるようにする。</summary>
    private static IEnumerable<(double X, double Y)> Points(BuildingPillar p) =>
        p.IsK ? [(p.Ax, p.Ay), (p.Bx, p.By), ((p.Ax + p.Bx) / 2, (p.Ay + p.By) / 2)] : [(p.Ax, p.Ay)];

    /// <summary>
    /// 上の階を下の階に合わせる平行移動。優先順：
    /// 1) 下の階の柱 ↔ 上の階の叉線（2 点以上一致）　2) 通り芯（軸ごとに 2 本以上一致）　3) 梁全体の外形の左下。
    /// 同点の候補が複数あるときは、外形の左下を揃えた位置に近いもの。
    /// </summary>
    private static FloorOffset Align(BuildingFloor lower, FloorOffset lowerOffset, BuildingFloor upper)
    {
        var bbox = BboxOffset(lower, lowerOffset, upper);

        var pillars = lower.Pillars.SelectMany(Points).Select(p => (X: p.X + lowerOffset.Dx, Y: p.Y + lowerOffset.Dy)).ToList();
        var marks = upper.DownMarks.Select(m => (X: m[0], Y: m[1])).ToList();
        if (pillars.Count > 0 && marks.Count > 0)
        {
            var r = MatchPoints(pillars, marks, MatchTolerance, bbox);
            if (r.Score >= Math.Min(2, marks.Count)) return new FloorOffset(r.Dx, r.Dy, $"柱と叉線 {r.Score}/{marks.Count} 箇所一致");
        }

        var gx = Match1D(GridLines(lower, true).Select(v => v + lowerOffset.Dx).ToList(), GridLines(upper, true), GridTolerance, bbox.Dx);
        var gy = Match1D(GridLines(lower, false).Select(v => v + lowerOffset.Dy).ToList(), GridLines(upper, false), GridTolerance, bbox.Dy);
        bool okx = gx.Score >= 2, oky = gy.Score >= 2;
        if (okx || oky)
            return new FloorOffset(okx ? gx.D : bbox.Dx, oky ? gy.D : bbox.Dy,
                $"通り芯 X {(okx ? gx.Score + " 本" : "外形")}・Y {(oky ? gy.Score + " 本" : "外形")}");

        return bbox;
    }

    /// <summary>通り芯：vertical＝縦の梁の中心 X、false＝横の梁の中心 Y。近い値はまとめる。</summary>
    private static List<double> GridLines(BuildingFloor f, bool vertical)
    {
        var merged = new List<double>();
        var group = new List<double>();
        foreach (var v in f.Beams.Where(b => b.Horizontal != vertical).Select(b => vertical ? (b.X0 + b.X1) / 2 : (b.Y0 + b.Y1) / 2).Order())
        {
            if (group.Count > 0 && v - group[^1] > GridTolerance)
            {
                merged.Add(group.Average());
                group.Clear();
            }
            group.Add(v);
        }
        if (group.Count > 0) merged.Add(group.Average());
        return merged;
    }

    private static FloorOffset BboxOffset(BuildingFloor lower, FloorOffset lo, BuildingFloor upper)
    {
        if (lower.Beams.Count == 0 || upper.Beams.Count == 0) return new FloorOffset(lo.Dx, lo.Dy, "梁の外形（左下）");
        return new FloorOffset(lower.Beams.Min(b => b.X0) + lo.Dx - upper.Beams.Min(b => b.X0),
            lower.Beams.Min(b => b.Y0) + lo.Dy - upper.Beams.Min(b => b.Y0), "梁の外形（左下）");
    }

    /// <summary>点群 target（上の階）を移動して fixedPts（下の階、全体座標）に重ねる移動量。</summary>
    private static (double Dx, double Dy, int Score) MatchPoints(
        List<(double X, double Y)> fixedPts, List<(double X, double Y)> target, double tol, FloorOffset prefer)
    {
        double tol2 = tol * tol;
        (double Dx, double Dy, int Score, double Dist) best = (prefer.Dx, prefer.Dy, 0, double.MaxValue);
        foreach (var f in fixedPts)
        {
            foreach (var t in target)
            {
                double dx = f.X - t.X, dy = f.Y - t.Y;
                int score = 0;
                foreach (var q in target)
                {
                    double qx = q.X + dx, qy = q.Y + dy;
                    foreach (var p in fixedPts)
                    {
                        double ex = p.X - qx, ey = p.Y - qy;
                        if (ex * ex + ey * ey <= tol2) { score++; break; }
                    }
                }
                double dist = (dx - prefer.Dx) * (dx - prefer.Dx) + (dy - prefer.Dy) * (dy - prefer.Dy);
                if (score > best.Score || (score == best.Score && score > 0 && dist < best.Dist))
                    best = (dx, dy, score, dist);
            }
        }
        if (best.Score == 0) return (prefer.Dx, prefer.Dy, 0);

        // 一致した組のずれの平均で微調整
        double sx = 0, sy = 0; int n = 0;
        foreach (var q in target)
        {
            double qx = q.X + best.Dx, qy = q.Y + best.Dy;
            (double X, double Y)? near = null; double nd = tol2;
            foreach (var p in fixedPts)
            {
                double ex = p.X - qx, ey = p.Y - qy, d = ex * ex + ey * ey;
                if (d <= nd) { nd = d; near = p; }
            }
            if (near != null) { sx += near.Value.X - qx; sy += near.Value.Y - qy; n++; }
        }
        return n > 0 ? (best.Dx + sx / n, best.Dy + sy / n, best.Score) : (best.Dx, best.Dy, best.Score);
    }

    /// <summary>1 次元：target（上の階の通り芯）を d だけ動かして fixedVals に重ねる。</summary>
    private static (double D, int Score) Match1D(List<double> fixedVals, List<double> target, double tol, double prefer)
    {
        (double D, int Score, double Dist) best = (prefer, 0, double.MaxValue);
        foreach (var f in fixedVals)
        {
            foreach (var t in target)
            {
                double d = f - t;
                int score = target.Count(q => fixedVals.Any(p => Math.Abs(p - (q + d)) <= tol));
                double dist = Math.Abs(d - prefer);
                if (score > best.Score || (score == best.Score && score > 0 && dist < best.Dist))
                    best = (d, score, dist);
            }
        }
        if (best.Score == 0) return (prefer, 0);
        var res = target.Select(q => fixedVals.Select(p => p - (q + best.D)).Where(e => Math.Abs(e) <= tol).DefaultIfEmpty(double.NaN).OrderBy(e => Math.Abs(e)).First())
                        .Where(e => !double.IsNaN(e)).ToList();
        return (best.D + (res.Count > 0 ? res.Average() : 0), best.Score);
    }
}
