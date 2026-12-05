using System.Globalization;
using System.Text;
using Jw.Application.Abstractions;
using Jw.Application.Common;
using Jw.Cad.Export;
using Jw.Cad.Parsing;
using Jw.Domain.Authorization;
using JwCore;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Jw.Application.Floors;

/// <summary>
/// 図面プレビュー用の図形（図面座標。Y は上向き）。
/// Tint＝工区の色（旧版 GetBeamColor）、Center＝中心線（水平は Y、垂直は X）、Start/End＝芯芯、Dir＝"h"/"v"（寸法・補助線用）。
/// </summary>
public sealed record SceneRect(string Id, double X, double Y, double W, double H, string Kind, string Label, bool Warn,
    string Tint = "", double Center = 0, double Start = 0, double End = 0, string Dir = "", string Gongqu = "",
    double Length = 0, int Holes = 0, bool HasCsv = true, string Ends = "", bool Manual = false);

/// <summary>
/// 点：穴・B/BG 金物。Kind＝hole／b／bg／downb（下階柱の B）／downbg。Label＝B1・BG2 などの番号、Dir＝金物の向き。
/// R＝穴の半径（図面座標。孔径/2/縮尺）。穴は梁の上面（上フランジ＝CSV 右面穴）の実際の位置に描く。
/// </summary>
public sealed record ScenePoint(double X, double Y, string Kind, string Label = "", string Dir = "", double R = 0);

/// <summary>線分：ブレース（brace）、補助線（fuzhu）、下階柱（downpillar）。</summary>
public sealed record SceneLine(double X1, double Y1, double X2, double Y2, string Kind);

/// <summary>多角形（継手記号など）。Points は「x,y x,y …」（図面座標）。</summary>
public sealed record ScenePolygon(string Kind, string Points);

/// <summary>
/// 寸法（通り芯の芯芯）。Horizontal の場合 From/To は X、At は寸法線の Y（図面座標）。垂直は From/To が Y、At が X。
/// Outward は数字を寸法線のどちら側に置くか（+1 は図の外側＝上・右、-1 は下・左）。
/// At は図の外形の端（上・下・左・右のどれか）。段の位置 Level（1＝最も内側）の分だけ、画面の px でずらして描く（拡大縮小しても間隔が変わらない）。
/// </summary>
public sealed record SceneDimension(bool Horizontal, double From, double To, double At, int Outward, string Text, int Level);

/// <summary>工区の凡例：工区名（空は未設定）・色・梁の本数。</summary>
public sealed record SceneGongqu(string Name, string Color, int Count);

public sealed record FloorSceneData(
    double MinX, double MinY, double MaxX, double MaxY, double Scale,
    IReadOnlyList<SceneRect> Rects, IReadOnlyList<ScenePoint> Points, IReadOnlyList<SceneLine> Lines)
{
    /// <summary>元の図面（全線色の線・ソリッド）を 1 本の SVG パスにしたもの。解析結果と重ねて照合するための下絵。null は下絵なし。</summary>
    public string? Background { get; init; }
    /// <summary>継手記号（切断）の多角形。</summary>
    public IReadOnlyList<ScenePolygon> Polygons { get; init; } = [];
    /// <summary>通り芯の寸法（旧版「寸法」）。</summary>
    public IReadOnlyList<SceneDimension> Dimensions { get; init; } = [];
    /// <summary>工区の凡例（旧版「工区色」）。</summary>
    public IReadOnlyList<SceneGongqu> Gongqus { get; init; } = [];
}

/// <summary>階の図面プレビュー（梁・柱・穴・金物・ブレース・下階柱・継手・寸法・工区）。描画はブラウザの SVG で行う。</summary>
public sealed class FloorSceneService(IAppDbContextFactory dbFactory, ICurrentUser currentUser)
{
    public async Task<FloorSceneData> GetAsync(Guid floorId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var floor = await db.Floors.AsNoTracking().FirstOrDefaultAsync(f => f.Id == floorId, ct) ?? throw new NotFoundException("階");
        var settings = await ExportService.LoadSettingsAsync(db, ct);
        // 出力と同じ構造に組み立てる（穴の位置は旧版の画布を復元して求めるため）
        var data = await ExportService.LoadFloorDataAsync(db, floor, ct);
        var beams = data.JwBeamDatas;
        var holes = beams.SelectMany(b => b.JwHoles).ToList();
        var topHoles = TopHolesOf(data, settings, ExportService.ParseSettingsOf(floor));

        return Build(floor.Scale, floor.LocationX, floor.LocationY, floor.Width, floor.Height, beams, holes, data.JwPillarDatas,
            data.JwLinkPartDatas, data.JwLianjieDatas, data.JwDownPillarDatas, data.JwCuttings, topHoles);
    }

    /// <summary>
    /// 梁の上面の穴（旧版「番付図（上）」と同じ位置・孔径）。プレビューは梁の上面（CSV の右面）を表すため、
    /// 穴グループの位置ではなく、上フランジの加工穴ごとに中心線 ± 孔距/2 の 2 つの円を描く。失敗したら穴は描かない。
    /// </summary>
    public static IReadOnlyList<TopFaceHole> TopHolesOf(JwProjectSubData data, ExportSettings settings, ParseSettings? parseSettings)
    {
        try
        {
            return FloorTopHoles.Build(data, settings, parseSettings);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>
    /// 図形を組み立てる。保存済みの階（DB）と、保存前の解析結果（メモリ上のジョブ）の両方から使う。
    /// 図面範囲は左上（locX, locY）と幅・高さ（Y は上向き）。
    /// </summary>
    public static FloorSceneData Build(
        double scale, double locX, double locY, double width, double height,
        IEnumerable<JwBeamData> beams, IEnumerable<JwHoleData> holes, IEnumerable<JwPillarData> pillars,
        IEnumerable<JwLinkPartData> links, IEnumerable<JwLianjieData> lianjies,
        IEnumerable<JwDownPillarData>? downPillars = null, IEnumerable<JwCutting>? cuttings = null,
        IEnumerable<TopFaceHole>? topHoles = null)
    {
        var beamList = beams.Where(b => b.Location is not null).ToList();
        var holeList = holes.ToList();
        var holeBeams = holeList.Select(h => h.JwBeamDataId).ToHashSet();
        var tol = GridDimension.Tolerance(scale);

        var rects = new List<SceneRect>();
        var spans = new List<GridDimension.BeamSpan>();
        var holeCounts = holeList.GroupBy(h => h.JwBeamDataId).ToDictionary(g => g.Key, g => g.Count());
        // 2026年12月6日 手動追加の穴のある梁（図にマゼンタの枠）
        var manualBeams = holeList.Where(h => h.FirstCreateFrom == HoleCreateFrom.Manual).Select(h => h.JwBeamDataId).ToHashSet();
        // 旧版 DataToJw：Location が左上、幅・高さは図面座標（Y は上向きなので下端は Y - 高さ）
        foreach (var b in beamList)
        {
            var horizontal = b.DirectionType == BeamDirectionType.Horizontal;
            var vertical = b.DirectionType == BeamDirectionType.Vertical;
            // 中心線：水平梁は幅の狭い側（高さ）の中央の Y、垂直梁は幅の中央の X（旧版 JwSquareBase.Center）。
            // 旧版は CenterLine を設定せず Center をそのまま使うため（GridDimension.CenterLineOf）、保存値は持たず同じ式で求める。
            var center = horizontal ? b.Location!.Y - b.Height / 2 : b.Location!.X + b.Width / 2;
            var dir = horizontal ? "h" : vertical ? "v" : "";
            rects.Add(new SceneRect(b.Id, b.Location.X, b.Location.Y - b.Height, b.Width, b.Height, "beam", b.BeamCode,
                !holeBeams.Contains(b.Id), GongquColors.TintOf(b), center, b.StartCenter, b.EndCenter, dir, b.GongQu ?? "",
                b.Length, holeCounts.GetValueOrDefault(b.Id), b.HasCsv, EndsOf(b), manualBeams.Contains(b.Id)));
            if (horizontal) spans.Add(new(BeamDirectionType.Horizontal, center, b.StartCenter, b.EndCenter));
            else if (vertical) spans.Add(new(BeamDirectionType.Vertical, center, b.StartCenter, b.EndCenter));
        }

        // 柱は中心点で保存。正方形は一辺 100mm（図面座標で 100/Scale）、
        // K 柱は 2 つの正方形（FirstLocation・LastLocation）と、その間をつなぐ長さ CenterWidth・幅 50mm の長方形
        var side = 100 / (scale > 0 ? scale : 1);
        foreach (var p in pillars)
        {
            if (p.BaseType == PillarBaseType.KPillar && p.FirstLocation is not null && p.LastLocation is not null && (p.CenterWidth ?? 0) != 0)
            {
                double ax = p.FirstLocation.X, ay = p.FirstLocation.Y, bx = p.LastLocation.X, by = p.LastLocation.Y;
                AddCentered(rects, p.Id + "-a", ax, ay, side, side, p.PillarCode);
                AddCentered(rects, p.Id + "-b", bx, by, side, side, "");
                // 方向は旧版と同じく 2 点の X/Y どちらが揃っているかで判定（揃っていなければ差の大きい方）
                var horizontal = Math.Abs(bx - ax) >= Math.Abs(by - ay);
                double dist = p.CenterWidth!.Value, cx = (ax + bx) / 2, cy = (ay + by) / 2;
                if (horizontal) AddCentered(rects, p.Id + "-c", cx, cy, dist, side / 2, "");
                else AddCentered(rects, p.Id + "-c", cx, cy, side / 2, dist, "");
            }
            else if (p.Location is not null)
                AddCentered(rects, p.Id, p.Location.X, p.Location.Y, side, side, p.PillarCode);
        }

        // 穴（梁の上面＝上フランジの加工穴を孔径の円で）と金物。B/BG の番号は旧版と同じく、図の順に B と BG を別々に数える
        var points = (topHoles ?? []).Select(h => new ScenePoint(h.X, h.Y, "hole", R: h.R)).ToList();
        int bNo = 0, bgNo = 0;
        foreach (var link in links.Where(x => x.Location is not null))
        {
            var isBg = link.GouJianType == GouJianType.BG;
            var label = isBg ? $"BG{++bgNo}" : $"B{++bNo}";
            var kind = (link.IsDownPillar ? "down" : "") + (isBg ? "bg" : "b");
            points.Add(new ScenePoint(link.Location!.X, link.Location.Y, kind, label, DirOf(link.Directed)));
        }

        var lines = lianjies.Where(l => l.Start is not null && l.End is not null)
            .Select(l => new SceneLine(l.Start.X, l.Start.Y, l.End.X, l.End.Y, "brace")).ToList();
        // 下階柱：2 本の線分（A 側・B 側）
        foreach (var d in downPillars ?? [])
        {
            if (d.LineAS is not null && d.LineAE is not null) lines.Add(new SceneLine(d.LineAS.X, d.LineAS.Y, d.LineAE.X, d.LineAE.Y, "downpillar"));
            if (d.LineBS is not null && d.LineBE is not null) lines.Add(new SceneLine(d.LineBS.X, d.LineBS.Y, d.LineBE.X, d.LineBE.Y, "downpillar"));
        }

        // 表示範囲：保存されている図面範囲。図形がそれより外にあれば広げる
        double minX = locX, maxX = locX + width, maxY = locY, minY = locY - height;
        foreach (var r in rects) { minX = Math.Min(minX, r.X); minY = Math.Min(minY, r.Y); maxX = Math.Max(maxX, r.X + r.W); maxY = Math.Max(maxY, r.Y + r.H); }
        if (!(maxX > minX) || !(maxY > minY)) { minX = 0; minY = 0; maxX = 100; maxY = 100; }

        // 補助線：梁の中心線ごとに、図の端から端まで通す（旧版 FuzhuXs / FuzhuYs）
        var fuzhu = new List<SceneLine>();
        var seenH = new List<double>();
        var seenV = new List<double>();
        foreach (var s in spans)
        {
            if (s.Dir == BeamDirectionType.Horizontal)
            {
                if (seenH.Any(c => Math.Abs(c - s.Center) <= tol)) continue;
                seenH.Add(s.Center);
                fuzhu.Add(new SceneLine(minX, s.Center, maxX, s.Center, "fuzhu"));
            }
            else
            {
                if (seenV.Any(c => Math.Abs(c - s.Center) <= tol)) continue;
                seenV.Add(s.Center);
                fuzhu.Add(new SceneLine(s.Center, minY, s.Center, maxY, "fuzhu"));
            }
        }
        lines.AddRange(fuzhu);

        // 寸法：梁の芯芯を、中心線ごとに段に分けて図の外側へ並べる（旧版 JwShowBeams.DrawGridDimensions と同じ段の分け方）
        var dims = new List<SceneDimension>();
        var hLayers = GridDimension.SplitLayers(spans, BeamDirectionType.Horizontal, tol);
        var vLayers = GridDimension.SplitLayers(spans, BeamDirectionType.Vertical, tol);
        // 段の間隔は画面の px で描く（SceneDimension.Level）。表示範囲は図の大きさに合わせた見込みで広げる
        var size = Math.Max(maxX - minX, maxY - minY);
        var pitch = size / 45.0;
        for (var i = 0; i < hLayers.High.Count; i++)
            foreach (var (s, e) in hLayers.High[i].Spans)
                dims.Add(new SceneDimension(true, s, e, maxY, +1, GridDimension.Text(s, e, scale), i + 1));
        for (var i = 0; i < hLayers.Low.Count; i++)
            foreach (var (s, e) in hLayers.Low[i].Spans)
                dims.Add(new SceneDimension(true, s, e, minY, -1, GridDimension.Text(s, e, scale), i + 1));
        for (var i = 0; i < vLayers.High.Count; i++)
            foreach (var (s, e) in vLayers.High[i].Spans)
                dims.Add(new SceneDimension(false, s, e, maxX, +1, GridDimension.Text(s, e, scale), i + 1));
        for (var i = 0; i < vLayers.Low.Count; i++)
            foreach (var (s, e) in vLayers.Low[i].Spans)
                dims.Add(new SceneDimension(false, s, e, minX, -1, GridDimension.Text(s, e, scale), i + 1));

        // 寸法の段の分だけ表示範囲を広げる（寸法の数字が切れないように）
        double Ext(int n) => n == 0 ? 0 : pitch * (n + 1);
        minY -= Ext(hLayers.Low.Count); maxY += Ext(hLayers.High.Count);
        minX -= Ext(vLayers.Low.Count); maxX += Ext(vLayers.High.Count);

        // 凡例：工区ごとの本数（旧版 DrawGongquLegend。空の工区は「未設定」）
        var gongqus = beamList.GroupBy(b => b.GongQu ?? "")
            .OrderBy(g => g.Key == "" ? "~" : g.Key, StringComparer.Ordinal)
            .Select(g => new SceneGongqu(g.Key, g.Key == "" ? GongquColors.Unset : GongquColors.Of(g.Key), g.Count()))
            .ToList();

        // 継手記号（切断）：3 点の多角形
        var polygons = new List<ScenePolygon>();
        foreach (var c in cuttings ?? [])
        {
            var pts = new[] { c.FirstPoint, c.SecondPoint, c.ThirdPoint }.Where(p => p is not null).ToList();
            if (pts.Count < 3) continue;
            polygons.Add(new ScenePolygon("cutting", string.Join(" ", pts.Select(p => $"{N(p!.X)},{N(p.Y)}"))));
        }

        return new FloorSceneData(minX, minY, maxX, maxY, scale, rects, points, lines)
        {
            Polygons = polygons,
            Dimensions = dims,
            Gongqus = gongqus,
        };
    }

    /// <summary>下絵の図形数の上限（これを超える図面は下絵なしで表示する。ブラウザが重くなるため）。</summary>
    public const int MaxBackgroundShapes = 400_000;

    /// <summary>
    /// 元の図面を下絵として重ねる：全線色の線・ソリッドを 1 本の SVG パス（図面座標）にする。
    /// </summary>
    public static FloorSceneData WithBackground(FloorSceneData scene, JwwColorStats stats)
    {
        if (stats.IsEmpty) return scene;
        var shapes = stats.Geometry.Values.Sum(g => g.L.Count / 4 + g.S.Count);
        if (shapes > MaxBackgroundShapes) return scene;

        var size = Math.Max(stats.MaxX - stats.MinX, stats.MaxY - stats.MinY);
        // 図面の大きさに応じて小数桁を決める（パスの文字数を抑える）
        var fmt = size > 5000 ? "0" : size > 500 ? "0.#" : "0.##";
        var sb = new StringBuilder(shapes * 24);
        void Pt(char cmd, float x, float y) =>
            sb.Append(cmd).Append(x.ToString(fmt, CultureInfo.InvariantCulture)).Append(' ').Append(y.ToString(fmt, CultureInfo.InvariantCulture));
        foreach (var g in stats.Geometry.Values)
        {
            var l = g.L;
            for (var i = 0; i + 3 < l.Count; i += 4) { Pt('M', l[i], l[i + 1]); Pt('L', l[i + 2], l[i + 3]); }
            foreach (var poly in g.S)
            {
                if (poly.Length < 4) continue;
                Pt('M', poly[0], poly[1]);
                for (var i = 2; i + 1 < poly.Length; i += 2) Pt('L', poly[i], poly[i + 1]);
                sb.Append('Z');
            }
        }
        // 表示範囲は解析範囲のまま（図枠まで広げると建物が小さくなる）。図面全体は縮小すれば見える
        return scene with { Background = sb.ToString() };
    }

    /// <summary>柱のブロック：保存位置（中心点）を中心に描く。SceneRect の X/Y は左下。</summary>
    private static void AddCentered(List<SceneRect> rects, string id, double cx, double cy, double w, double h, string label) =>
        rects.Add(new SceneRect(id, cx - w / 2, cy - h / 2, w, h, "pillar", label, false));

    /// <summary>梁の端部（旧版 JwBeam の情報カード「端部」。端部がなければ B）。</summary>
    private static string EndsOf(JwBeamData b) =>
        $"{(b.HasStartSide ? b.StartTelosType.ToString() : "B")}–{(b.HasEndSide ? b.EndTelosType.ToString() : "B")}";

    /// <summary>金物の向き（旧版 TaggDirect）。プレビューで番号を置く向きに使う。</summary>
    private static string DirOf(TaggDirect d) => d switch
    {
        TaggDirect.Up => "up",
        TaggDirect.Down => "down",
        TaggDirect.Left => "left",
        TaggDirect.Right => "right",
        _ => "",
    };

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
