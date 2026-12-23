using System.Text.RegularExpressions;
using Jw.Cad.Export;
using Jw.Cad.Parsing;
using JwCore;
using JwShapeCommon;

namespace Jw.Cad.Beam3D;

// 建物全体の 3D 表示（旧版 JwBeam3D.Building と Building3DMapper の移植。表示のみで、データは書き換えない）。
// 平面座標は各階の図面座標 × 縮尺（＝実寸 mm）。高さは階ごとに梁天端（H 形鋼の右面）を 0 とする。
//   柱の下端＝その階の梁天端、柱の上端＝上の階の梁の左面（下フランジ下面、上階の図の叉線の位置）。

/// <summary>
/// 梁。X0,Y0 は図面で X／Y の小さい端（先端）。Holes は 1 穴ごとに [x1,y1,z1, x2,y2,z2, 直径, 問題あり=1]（階の座標、Z は梁天端が 0）。
/// </summary>
public sealed record BuildingBeam(string Id, string Code, bool Horizontal, double X0, double Y0, double X1, double Y1,
    string Size, double H, double B, double Tw, double Tf, double Length, IReadOnlyList<double[]> Holes, int BadHoles, string? HoleError);

/// <summary>柱。A＝竖柱（単柱はこれのみ）、B＝K 柱のもう 1 本（単柱は A と同じ）。</summary>
public sealed record BuildingPillar(string Id, string Code, bool IsK, double Ax, double Ay, double Bx, double By);

/// <summary>連接線（ブレース）。高さはこの階の梁の左面。Length＝保存されている長さ。</summary>
public sealed record BuildingLink(double X0, double Y0, double X1, double Y1, double Length);

/// <summary>1 つの階の部材。DownMarks＝叉線（下の階の柱が当たる位置）の中心。FittingMiss＝取り付く梁が見つからない金物の数。</summary>
public sealed record BuildingFloor(string Id, string Name, IReadOnlyList<BuildingBeam> Beams, IReadOnlyList<BuildingPillar> Pillars,
    IReadOnlyList<double[]> DownMarks, IReadOnlyList<BuildingLink> Links, IReadOnlyList<FittingJoint> Joints, int BCount, int BGCount, int FittingMiss);

public static class BuildingBuilder
{
    public const double DefaultFloorHeight = 2000;

    /// <summary>穴の位置は単梁の 3D・加工機と同じく、その梁の加工 CSV から作る。</summary>
    public static BuildingFloor Build(JwProjectSubData floor, ExportSettings settings, ParseSettings? parseSettings = null)
    {
        double s = floor.Scale > 0 ? floor.Scale : double.TryParse(floor.Biaochi, out var bs) && bs > 0 ? bs : 1;
        var name = string.IsNullOrWhiteSpace(floor.FloorName) ? "（階名なし）" : floor.FloorName;
        var defaultSize = FittingKit.ParseSize(floor.DefaultBeamXHName);

        Dictionary<string, JwBeam> drawn = [];
        string? drawError = null;
        try { drawn = floor.DataToCanvas(settings, parseSettings).Beams.DistinctBy(b => b.Id).ToDictionary(b => b.Id); }
        catch (Exception ex) { drawError = FloorExporter.ErrorText(floor, ex); } // 古いデータなど。梁の形は出す

        var kit = new List<FittingKit.Beam>();
        var beams = new List<BuildingBeam>();
        foreach (var data in floor.JwBeamDatas)
        {
            if (data.Location is null || data.IsParentBeam) continue;
            var b = FittingKit.ToBeam(data, s, defaultSize);
            kit.Add(b);
            var (holes, bad, error) = drawError is not null ? ([], 0, drawError) : Holes(b, drawn.GetValueOrDefault(b.Id));
            beams.Add(new BuildingBeam(b.Id, b.Code, b.Horizontal, b.X0, b.Y0, b.X1, b.Y1,
                b.Size.Raw, b.Size.H, b.Size.B, b.Size.Tw, b.Size.Tf, b.Length, holes, bad, error));
        }

        var pillars = new List<BuildingPillar>();
        foreach (var p in floor.JwPillarDatas)
        {
            if (p.BaseType == PillarBaseType.None) continue;
            var isK = p.BaseType == PillarBaseType.KPillar;
            var a = p.FirstLocation ?? p.Location;
            var c = isK ? p.LastLocation ?? a : a;
            if (a is null || c is null) continue;
            pillars.Add(new BuildingPillar(p.Id, string.IsNullOrEmpty(p.TaggTitle) ? p.PillarCode ?? "" : p.TaggTitle, isK, a.X * s, a.Y * s, c.X * s, c.Y * s));
        }

        var fittings = FittingKit.FittingsOf(floor, s).ToList();
        var joints = FittingKit.Joints(kit, fittings, 0, null, (ft, host) =>
            $"梁 {host.Code} のウェブ {(ft.Nx > 0 ? "＋X" : ft.Nx < 0 ? "－X" : ft.Ny > 0 ? "＋Y" : "－Y")} 側", out var miss);

        return new BuildingFloor(floor.Id, name, beams, pillars,
            floor.JwDownPillarDatas.Where(m => m.Location is not null).Select(m => new[] { m.Location.X * s, m.Location.Y * s }).ToList(),
            floor.JwLianjieDatas.Where(l => l.Start is not null && l.End is not null)
                .Select(l => new BuildingLink(l.Start.X * s, l.Start.Y * s, l.End.X * s, l.End.Y * s, l.Length)).ToList(),
            joints.Select(j => FittingKit.Finish(j, name + "　")).ToList(), fittings.Count(f => !f.IsBG), fittings.Count(f => f.IsBG), miss);
    }

    /// <summary>
    /// 梁の穴（単梁の局所座標 → 階の座標）。局所 X＝先端からの材軸方向、Z＝梁下端から。
    /// 横方向の正の向きは材軸の左側（横の梁＝+Y、縦の梁＝-X）。
    /// </summary>
    private static (IReadOnlyList<double[]> Holes, int Bad, string? Error) Holes(FittingKit.Beam b, JwBeam? beam)
    {
        try
        {
            if (beam is { HasCsv: false }) return ([], 0, "CSV 対象外の梁です");
            var product = ProcessCsvParser.Parse(beam?.ToProcessCsv() ?? "").FirstOrDefault();
            if (product?.Size is not { IsH: true }) return ([], 0, "CSV を読めません");
            double[] G((double X, double Y, double Z) p) => b.Horizontal
                ? [b.X0 + p.X, b.Y0 + p.Y, p.Z - b.Size.H]
                : [b.X0 - p.Y, b.Y0 + p.X, p.Z - b.Size.H];
            var placed = BeamGeometry.Place(product, JwConstants.EllipseSpacing).Where(h => h.Source.Face != CsvFace.Bottom).ToList();
            return (placed.Select(h => (double[])[.. G(h.P1).Select(R), .. G(h.P2).Select(R), h.Source.Diameter, h.Problems.Count > 0 ? 1 : 0]).ToList(),
                placed.Count(h => h.Problems.Count > 0), null);
        }
        catch (Exception ex)
        {
            return ([], 0, ex.Message);
        }
    }

    /// <summary>穴は数が多いので、画面へ送る量を減らすために丸める（位置合わせに使う座標は丸めない）。</summary>
    private static double R(double v) => Math.Round(v, 2);
}

/// <summary>階の順（下の階から）。</summary>
public static partial class FloorOrder
{
    /// <summary>
    /// 全階の名前に階の数字があればその順、無ければ取り込んだ順（floors の順）。
    /// saved＝手で並べ替えて保存した順。新しく増えた階は自動の順のまま上へ足す。
    /// </summary>
    public static List<T> Sort<T>(IReadOnlyList<T> floors, Func<T, string> name, Func<T, string> id, IReadOnlyList<string> saved)
    {
        var numbered = floors.Select(f => (Item: f, No: FloorNumber(name(f)))).ToList();
        var auto = numbered.All(x => x.No.HasValue) ? numbered.OrderBy(x => x.No!.Value).Select(x => x.Item).ToList() : [.. floors];
        if (saved.Count == 0) return auto;
        var byId = auto.ToDictionary(id);
        return [.. saved.Where(byId.ContainsKey).Distinct().Select(k => byId[k]), .. auto.Where(f => !saved.Contains(id(f)))];
    }

    /// <summary>「xxx1階」「2F」→ 1・2、「B1」「地下1階」→ -1、「RF」「屋上」→ 最上。読めなければ null。</summary>
    public static int? FloorNumber(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var n = string.Concat(name.Select(ch => ch is >= '０' and <= '９' or >= 'Ａ' and <= 'Ｚ' or >= 'ａ' and <= 'ｚ' ? (char)(ch - 0xFEE0) : ch));
        if (Roof().IsMatch(n)) return 10000;
        var m = Basement().Match(n);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var b)) return -b;
        var all = Above().Matches(n);
        return all.Count > 0 && int.TryParse(all[^1].Groups[1].Value, out var a) ? a : null; // 末尾に近い方（工事番号などの数字を避ける）
    }

    [GeneratedRegex(@"(?:地下|(?<![A-Za-z])B)\s*(\d+)\s*(?:階|F)?", RegexOptions.IgnoreCase)] private static partial Regex Basement();
    [GeneratedRegex(@"(\d+)\s*(?:階|F)", RegexOptions.IgnoreCase)] private static partial Regex Above();
    [GeneratedRegex(@"(?:^|[^A-Z])(?:RF|R階|PH)|屋上|屋根", RegexOptions.IgnoreCase)] private static partial Regex Roof();
}
