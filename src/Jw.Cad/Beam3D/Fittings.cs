using JwCore;

namespace Jw.Cad.Beam3D;

/// <summary>3D に描く直方体（中心と大きさ、mm）。</summary>
public sealed record FittingBox(double X, double Y, double Z, double Sx, double Sy, double Sz);

/// <summary>金物 1 個（底板・上下の板・中リブ）。Normal＝ウェブから見た外向き（分解表示で離す向き）。</summary>
public sealed record FittingPart(string Kind, double[] Normal, IReadOnlyList<FittingBox> Boxes, string Tip);

/// <summary>
/// ボルト（またはナット）1 本。頭は Seat から Out の向きに HeadH、軸は Seat から -Out の向きに Shank（0＝ナット）。
/// Part＝一緒に動く金物の番号（-1＝動かない）。DemoOnly＝分解表示のときだけ見せる（ウェブの裏のナット）。
/// </summary>
public sealed record FittingBolt(double[] Seat, double[] Out, double HeadR, double HeadH, double Shank, int Part, bool DemoOnly);

/// <summary>1 つの接合（同じ梁・同じ位置の表裏の金物とボルト）。</summary>
public sealed record FittingJoint(string Title, string Kinds, int BoltCount, double[] Center,
    IReadOnlyList<FittingPart> Parts, IReadOnlyList<FittingBolt> Bolts, string BoltTip)
{
    /// <summary>接合に関わる梁（勝方・敗方）。建物の 3D の分解表示で不透明のまま残す。</summary>
    public IReadOnlyList<string> BeamIds { get; init; } = [];
}

/// <summary>相手の梁（接合の近くだけ半透明で添える参考表示）。</summary>
public sealed record FittingGhost(IReadOnlyList<FittingBox> Boxes, string Tip);

/// <summary>梁 1 本の 3D に出す金物。座標は単梁の 3D と同じ（X＝先端からの材軸、Y＝横、Z＝梁下端から）。</summary>
public sealed record BeamFittings(IReadOnlyList<FittingJoint> Joints, IReadOnlyList<FittingGhost> Ghosts, int BCount, int BGCount);

/// <summary>
/// 金物（B・BG）の形を、解析結果の金物の位置から作る（旧版 JwBeam3D.Building の FittingKit・Building3DMapper の移植。表示のみ）。
/// B：底板（4 穴）をウェブに当て、中リブが上下フランジの間を通る。
/// BG：B と同じ形で中リブだけ外へ長く、その 2 穴を敗方（端が当たる梁）のウェブの穴に合わせる。
/// </summary>
public static class BeamFittingBuilder
{
    private const double GhostHalf = 400;     // 相手の梁を表示する範囲（接合の中心から ±）

    /// <summary>beamId の梁に付く金物（勝方として）と、この梁のウェブにリブが付く BG（敗方として）。梁が階に無ければ null。</summary>
    public static BeamFittings? Build(JwProjectSubData floor, string beamId, double height)
    {
        var scale = floor.Scale > 0 ? floor.Scale : 1;
        if (floor.JwBeamDatas.FirstOrDefault(b => b.Id == beamId) is not { Location: not null, IsParentBeam: false } data) return null;
        var origin = FittingKit.ToBeam(data, scale);

        // 材軸を X、横方向を Y（単梁の 3D の穴と同じ向き：横の梁＝+Y、縦の梁＝-X）にした局所座標へ移す
        double ux = origin.Horizontal ? 1 : 0, uy = origin.Horizontal ? 0 : 1, nx = origin.Horizontal ? 0 : -1, ny = origin.Horizontal ? 1 : 0;
        (double X, double Y) P(double x, double y) => (ux * (x - origin.X0) + uy * (y - origin.Y0), nx * (x - origin.X0) + ny * (y - origin.Y0));
        FittingKit.Beam Local(FittingKit.Beam b)
        {
            var (x0, y0) = P(b.X0, b.Y0);
            var (x1, y1) = P(b.X1, b.Y1);
            var hz = Math.Abs(y1 - y0) < Math.Abs(x1 - x0);
            if (hz ? x0 > x1 : y0 > y1) ((x0, y0), (x1, y1)) = ((x1, y1), (x0, y0));
            return b with { Horizontal = hz, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 };
        }
        var beams = floor.JwBeamDatas.Where(b => b.Location is not null && !b.IsParentBeam).Select(b => Local(FittingKit.ToBeam(b, scale))).ToList();
        var target = beams.First(b => b.Id == beamId);

        var fittings = FittingKit.FittingsOf(floor, scale).Select(ft =>
        {
            var (x, y) = P(ft.X, ft.Y);
            return ft with { X = x, Y = y, Nx = (int)(ux * ft.Nx + uy * ft.Ny), Ny = (int)(nx * ft.Nx + ny * ft.Ny) };
        });
        var joints = FittingKit.Joints(beams, fittings, height, (host, loser) => host == target || loser == target, (ft, host) => $"梁 {host.Code} のウェブ", out _);

        var ghosts = new List<FittingGhost>();
        foreach (var j in joints)
            foreach (var other in j.Losers.Prepend(j.Host).Where(b => b != target).Distinct())
                if (GhostBoxes(other, j.Center, height) is { } g)
                    ghosts.Add(new FittingGhost(g, $"{(other == j.Host ? "勝方" : "敗方")} 梁 {other.Code}（接合の近くだけ参考表示）"));

        return new BeamFittings(joints.Select(j => FittingKit.Finish(j)).ToList(), ghosts,
            joints.Where(j => j.Host == target).Sum(j => j.Parts.Count(p => p.Part.Kind == "B")),
            joints.Sum(j => j.Parts.Count(p => p.Part.Kind == "BG")));
    }

    /// <summary>梁を、材軸方向に接合の中心 ±GhostHalf の範囲だけ H 形で作る（範囲が梁に重ならなければ null）。</summary>
    private static List<FittingBox>? GhostBoxes(FittingKit.Beam b, double[] center, double zTop)
    {
        var s = b.Size;
        var c = b.Horizontal ? center[0] : center[1];
        double t0 = Math.Max(b.Horizontal ? b.X0 : b.Y0, c - GhostHalf), t1 = Math.Min(b.Horizontal ? b.X1 : b.Y1, c + GhostHalf);
        var len = t1 - t0;
        if (len < 1) return null;
        double x = b.Horizontal ? (t0 + t1) / 2 : b.X0, y = b.Horizontal ? b.Y0 : (t0 + t1) / 2, zb = zTop - s.H;
        FittingBox Box(double z, double across, double sz) => new(x, y, z, b.Horizontal ? len : across, b.Horizontal ? across : len, sz);
        return [Box(zb + s.Tf / 2, s.B, s.Tf), Box(zTop - s.Tf / 2, s.B, s.Tf), Box(zb + s.H / 2, s.Tw, s.H - 2 * s.Tf)];
    }
}

/// <summary>金物の形と、金物が取り付く梁の探し方。梁 1 本の 3D（局所座標）と建物全体の 3D（階の図面座標）で共用する。</summary>
internal static class FittingKit
{
    private const double BaseWidth = 100, BaseThickness = 6, CapWidth = 116, CapThickness = 8, RibThickness = 6;
    private const double MaxDepth = 42, FlangeClearance = 5, BoltPitch = 56, BoltHeadRadius = 13, BoltHeadHeight = 10;
    private const double GEdge = 35;          // 敗方の端面から G 穴まで／G 穴からリブ先端まで
    private const double DefaultGap = 5;      // 勝方のフランジ縁と敗方の端面の隙間（敗方が見つからないとき）
    private const double HostTolerance = 60;  // 取り付く梁を位置から探すときの材軸方向の許容差

    private static readonly SteelSize Beam100 = SteelSize.Parse("H-200x100x5.5x8")!;
    private static readonly SteelSize Beam200 = SteelSize.Parse("H-200x200x8x12")!;

    /// <summary>梁（実寸 mm。局所座標または階の図面座標）。横の梁は X0 &lt; X1、縦の梁は Y0 &lt; Y1。</summary>
    internal sealed record Beam(string Id, string Code, bool Horizontal, double X0, double Y0, double X1, double Y1, SteelSize Size)
    {
        public double Length => Math.Sqrt((X1 - X0) * (X1 - X0) + (Y1 - Y0) * (Y1 - Y0));
    }

    internal sealed record Fitting(bool IsBG, double X, double Y, int Nx, int Ny, string BeamId, bool IsSplit);

    internal sealed class Bolt
    {
        public required double[] Seat, Out;
        public double HeadH = BoltHeadHeight, Shank;
        public bool Follows = true, IsBase;
        public double Through, PairedShank, SingleShank;
    }

    internal sealed class Joint
    {
        public required Beam Host;
        public required double[] Center;
        public readonly List<Beam> Losers = [];
        public readonly List<(FittingPart Part, List<Bolt> Bolts)> Parts = [];
    }

    /// <summary>階の金物（取り付く向きが分かるもの）。階の図面座標、実寸 mm。</summary>
    internal static IEnumerable<Fitting> FittingsOf(JwProjectSubData floor, double scale)
    {
        foreach (var lp in floor.JwLinkPartDatas)
        {
            if (lp.Location is null || lp.GouJianType == GouJianType.None) continue;
            (int X, int Y)? dir = lp.Directed switch
            {
                TaggDirect.Up => (0, 1), TaggDirect.Down => (0, -1), TaggDirect.Left => (-1, 0), TaggDirect.Right => (1, 0), _ => null,
            };
            if (dir is { } d)
                yield return new Fitting(lp.GouJianType == GouJianType.BG, lp.Location.X * scale, lp.Location.Y * scale, d.X, d.Y, lp.BeamId ?? "", lp.IsLianjie);
        }
    }

    /// <summary>
    /// 金物を接合（同じ梁・同じ位置の表裏）ごとにまとめる。zTop＝梁の上端の高さ。
    /// include：表示する金物か（勝方・敗方で判定）。miss＝取り付く梁が見つからなかった金物の数。
    /// </summary>
    internal static List<Joint> Joints(List<Beam> beams, IEnumerable<Fitting> fittings, double zTop,
        Func<Beam, Beam?, bool>? include, Func<Fitting, Beam, string> where, out int miss)
    {
        miss = 0;
        var joints = new List<Joint>();
        foreach (var ft in fittings)
        {
            if (FindHost(beams, ft) is not { } host) { miss++; continue; }
            var loser = ft.IsBG ? FindLoser(beams, ft, host) : null;
            if (include is not null && !include(host, loser?.Beam)) continue;

            var bolts = new List<Bolt>();
            var (boxes, center) = Shape(ft, host, loser, zTop, bolts);
            var tip = $"{(ft.IsBG ? "BG" : "B")} 金物　{where(ft, host)}" + (ft.IsSplit ? "（梁の分割位置）" : "")
                + (!ft.IsBG ? "" : loser is { } l ? $"\n長いリブ → 敗方 梁 {l.Beam.Code} のウェブ（端面から {GEdge:0} の 2 穴）"
                    : "\n⚠ 敗方の梁が見つかりません（リブは既定の長さで表示）");
            var joint = joints.FirstOrDefault(j => j.Host == host && Distance(j.Center, center) < 30);
            if (joint is null) joints.Add(joint = new Joint { Host = host, Center = center });
            if (loser is { } lo && !joint.Losers.Contains(lo.Beam)) joint.Losers.Add(lo.Beam);
            joint.Parts.Add((new FittingPart(ft.IsBG ? "BG" : "B", [ft.Nx, ft.Ny, 0], boxes, tip), bolts));
        }
        return joints;
    }

    /// <summary>解析結果の梁 → 実寸の中心線（Location＝左上、Y は上向き）。</summary>
    internal static Beam ToBeam(JwBeamData b, double s, SteelSize? defaultSize = null)
    {
        double x = b.Location.X, y = b.Location.Y, w = b.Width, h = b.Height;
        var hz = b.DirectionType == BeamDirectionType.Horizontal;
        return new Beam(b.Id, b.BeamCode, hz,
            (hz ? x : x + w / 2) * s, (hz ? y - h / 2 : y - h) * s, (hz ? x + w : x + w / 2) * s, (hz ? y - h / 2 : y) * s,
            ParseSize(b.BeamXHName) ?? (b.WidthType == BeamWidthType.W200 ? Beam200 : defaultSize ?? Beam100));
    }

    internal static SteelSize? ParseSize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var t = raw.Replace('×', 'x').Replace('Ｘ', 'x').Replace('X', 'x').Replace('ｘ', 'x').Replace(" ", "").Replace("　", "");
        return SteelSize.Parse(t) is { IsH: true } size ? size : null;
    }

    /// <summary>
    /// 金物が取り付く梁（勝方）。金物の向きが上下なら横の梁、左右なら縦の梁で、接合の中心がその梁の上にあるもの。
    /// 保存されている BeamId は分割前の親梁のことがあるので位置で探し、Id が合う梁を優先する。
    /// </summary>
    private static Beam? FindHost(List<Beam> beams, Fitting ft)
    {
        var horizontal = ft.Ny != 0;
        Beam? best = null;
        var bestScore = double.MaxValue;
        foreach (var b in beams)
        {
            if (b.Horizontal != horizontal || b.Length < 1) continue;
            var cross = Math.Abs(horizontal ? ft.Y - b.Y0 : ft.X - b.X0);
            if (cross > b.Size.B / 2 + 10) continue;
            double t = horizontal ? ft.X : ft.Y, t0 = horizontal ? b.X0 : b.Y0, t1 = horizontal ? b.X1 : b.Y1;
            var outside = t < t0 ? t0 - t : t > t1 ? t - t1 : 0;
            if (outside > HostTolerance) continue;
            var score = cross + outside - (b.Id == ft.BeamId ? 1000 : 0);
            if (score < bestScore) (bestScore, best) = (score, b);
        }
        return best;
    }

    /// <summary>BG の敗方：取り付く梁と直交し、中心線が接合の中心を通り、金物の側で端が勝方のすぐ外にある梁。EndDist＝勝方の中心線から敗方の端面まで。</summary>
    private static (Beam Beam, double EndDist)? FindLoser(List<Beam> beams, Fitting ft, Beam host)
    {
        (Beam Beam, double EndDist)? best = null;
        foreach (var b in beams)
        {
            if (b.Horizontal == host.Horizontal || b.Length < 1) continue;
            if (Math.Abs(host.Horizontal ? b.X0 - ft.X : b.Y0 - ft.Y) > 10) continue;
            var d = host.Horizontal
                ? ft.Ny > 0 ? b.Y0 - host.Y0 : host.Y0 - b.Y1
                : ft.Nx > 0 ? b.X0 - host.X0 : host.X0 - b.X1;
            if (d <= 0 || d > host.Size.B / 2 + 150) continue;
            if (best is null || d < best.Value.EndDist) best = (b, d);
        }
        return best;
    }

    /// <summary>
    /// 金物 1 個の形。a＝取り付く梁の材軸方向（接合の中心が 0）、n＝ウェブ中心から外向き、z＝鉛直。
    /// 返す中心は取り付く梁の中心線上、梁せいの中央。
    /// </summary>
    private static (List<FittingBox> Boxes, double[] Center) Shape(Fitting ft, Beam host, (Beam Beam, double EndDist)? loser, double zTop, List<Bolt> bolts)
    {
        var s = host.Size;
        var hz = host.Horizontal;
        double ax = hz ? 1 : 0, ay = hz ? 0 : 1, nx = ft.Nx, ny = ft.Ny;
        // 接合の中心は取り付く梁の中心線上に寄せる（柱の中心が少しずれていることがある）
        double cx = hz ? ft.X : host.X0, cy = hz ? host.Y0 : ft.Y;
        double[] P(double a, double n, double z) => [cx + ax * a + nx * n, cy + ay * a + ny * n, z];
        var boxes = new List<FittingBox>();
        void Box(double a0, double a1, double n0, double n1, double z0, double z1)
        {
            var c = P((a0 + a1) / 2, (n0 + n1) / 2, (z0 + z1) / 2);
            double la = a1 - a0, ln = n1 - n0;
            boxes.Add(new(c[0], c[1], c[2], hz ? la : ln, hz ? ln : la, z1 - z0));
        }

        double w = s.Tw / 2, zLo = zTop - s.H + s.Tf, zHi = zTop - s.Tf, zMid = zTop - s.H / 2;
        var cap = Math.Min(CapThickness, (zHi - zLo) / 4);
        var depth = Math.Clamp((s.B - s.Tw) / 2 - FlangeClearance, 15, MaxDepth);
        double nBase = w + BaseThickness, nOut = w + depth, hr = RibThickness / 2, bp = BoltPitch / 2;

        Box(-BaseWidth / 2, BaseWidth / 2, w, nBase, zLo + cap, zHi - cap); // 底板
        Box(-CapWidth / 2, CapWidth / 2, w, nOut, zHi - cap, zHi);          // 上の板
        Box(-CapWidth / 2, CapWidth / 2, w, nOut, zLo, zLo + cap);          // 下の板

        double[] vn = [nx, ny, 0], va = [ax, ay, 0], minusA = [-ax, -ay, 0];
        // 底板の 4 本のボルト（頭だけ見える。軸は底板とウェブの中）
        foreach (var a in new[] { -bp, bp })
            foreach (var z in new[] { zMid - bp, zMid + bp })
                bolts.Add(new Bolt
                {
                    Seat = P(a, nBase, z), Out = vn, IsBase = true,
                    Through = nBase + w,                          // 座面 → ウェブの反対面
                    PairedShank = 2 * nBase + BoltHeadHeight + 3, // 表裏の底板とウェブを貫通し、裏のナットの先まで
                    SingleShank = nBase + w + BoltHeadHeight + 3, // 片側だけのとき（ウェブの裏にナット）
                });

        if (!ft.IsBG)
        {
            Box(-hr, hr, nBase, nOut, zLo + cap, zHi - cap); // 中リブ
            return (boxes, P(0, 0, zMid));
        }

        // BG：長い中リブ。敗方の端面から GEdge の位置に 2 穴、そこから GEdge 先までリブ（敗方のウェブの材軸 + 側の面に当てる）
        var endDist = loser?.EndDist ?? s.B / 2 + DefaultGap;
        var lw = (loser?.Beam.Size.Tw ?? s.Tw) / 2;
        double nHole = endDist + GEdge, ra = lw + hr;
        Box(ra - hr, ra + hr, nBase, nHole + GEdge, zLo + cap, zHi - cap);
        foreach (var z in new[] { zMid - bp, zMid + bp })
        {
            bolts.Add(new Bolt { Seat = P(ra + hr, nHole, z), Out = va, Shank = ra + hr + lw + BoltHeadHeight + 3 });
            // 敗方のウェブ側のナット（敗方に付いたまま。金物とは一緒に動かない）
            if (loser is not null) bolts.Add(new Bolt { Seat = P(-lw, nHole, z), Out = minusA, Follows = false });
        }
        return (boxes, P(0, 0, zMid));
    }

    /// <summary>表裏の組では最初の金物の底板ボルトを頭＋軸、ほかの金物の底板ボルトをナットにする。片側だけなら、裏のナットを分解表示用に足す。</summary>
    internal static FittingJoint Finish(Joint j, string prefix = "")
    {
        var bolts = new List<FittingBolt>();
        for (var i = 0; i < j.Parts.Count; i++)
            foreach (var b in j.Parts[i].Bolts)
            {
                var shank = !b.IsBase ? b.Shank : i > 0 ? 0 : j.Parts.Count > 1 ? b.PairedShank : b.SingleShank;
                bolts.Add(new(b.Seat, b.Out, BoltHeadRadius, b.HeadH, shank, b.Follows ? i : -1, false));
                if (b.IsBase && j.Parts.Count == 1)
                    bolts.Add(new([.. b.Seat.Zip(b.Out, (p, o) => p - o * b.Through)], [.. b.Out.Select(o => -o)], BoltHeadRadius, b.HeadH, 0, -1, true));
            }
        var kinds = string.Join("＋", j.Parts.Select(p => p.Part.Kind));
        var count = bolts.Count(b => b.Shank > 0);
        var title = $"{prefix}梁 {j.Host.Code}";
        return new FittingJoint(title, kinds, count, j.Center, j.Parts.Select(p => p.Part).ToList(), bolts,
            $"{title}　{kinds} 金物のボルト　{count} 本")
        {
            BeamIds = j.Losers.Prepend(j.Host).Select(b => b.Id).Distinct().ToList(),
        };
    }

    private static double Distance(double[] a, double[] b) => Math.Sqrt(a.Zip(b, (p, q) => (p - q) * (p - q)).Sum());
}
