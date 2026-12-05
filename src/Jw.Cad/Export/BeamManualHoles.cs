using JwCore;
using JwShapeCommon;
using JwShapeCommon.Model;

namespace Jw.Cad.Export;

/// <summary>梁プレビューに出す穴（加工する穴の中心）。X は単体図の座標。Manual＝手動追加の穴。</summary>
public sealed record BeamPreviewHole(string Id, double X, bool Manual, int KongNum, bool Top, bool Center, bool Bottom);

/// <summary>
/// 梁プレビューで穴を手動追加するための図の寸法（旧版 jwtest SingleBeamShow.HolePlacementSpec と同じ考え方）。
/// 座標は単体図（DrawToJwwwSingle）の座標。StartCenterX ≦ EndCenterX（始芯＝座標の小さい側）。
/// FaceTopY＝上フランジ（CSV 右面）、FaceCenterY＝ウェブ（CSV 上面）、FaceBottomY＝下フランジ（CSV 左面）の中心線。
/// </summary>
public sealed record BeamHoleGeometry(
    bool CanAdd, double StartCenterX, double EndCenterX,
    double FaceTopY, double FaceCenterY, double FaceBottomY,
    double MmPerUnit, double HoleRadius, double HalfSpacing, double ColumnHalf,
    IReadOnlyList<BeamPreviewHole> Holes);

/// <summary>手動追加の穴の位置（図面座標）と、保存に使う梁の向き・縮尺。</summary>
public sealed record ManualHoleLocation(double X, double Y, BeamDirectionType Direction, double Scale);

/// <summary>
/// 2026年12月6日 梁プレビューで手動で穴を追加する（旧版 jwtest JwBeamManualHole）。
/// 追加した穴は通常の穴（FloorHoles、FirstCreateFrom = Manual）として保存するので、
/// holeorder で加工点になり、2D 図・CSV・3D・JW 出力に反映される。
/// 4 穴：中心から梁方向 ±28（間距 56）の 2 列 × 上下 56（HoleType = Center）。2 穴：上下 56 の 1 列（HoleType = AddedHole）。
/// </summary>
public static class BeamManualHoles
{
    /// <summary>置ける範囲の端からの余白（mm）。</summary>
    private const double MarginMm = 1;

    /// <summary>
    /// 単体図の各面の中心線の Y。DrawToJwwwSingle と同じ式（topy = 4 + 2 の上フランジは topy − 0.5、
    /// ウェブは centery − 1、下フランジは bottomy − 0.5）。
    /// </summary>
    public static (double Top, double Center, double Bottom) FaceY()
    {
        const double yconst = 4;
        double topy = yconst + 2, centery = 0, bottomy = -yconst - 2;
        return (topy - 0.5, centery - 1, bottomy - 0.5);
    }

    /// <summary>単体図の X 原点（梁の始点の座標）。図の X = 座標 − この値。</summary>
    public static double OriginX(JwBeam beam) =>
        beam.jwBeamMarks.Find(t => t.IsBeamStart)?.Coordinate
        ?? (beam.DirectionType == BeamDirectionType.Horizontal ? beam.TopLeft!.X : beam.BottomLeft!.Y);

    public static double Along(JwBeam beam, JWPoint p) =>
        beam.DirectionType == BeamDirectionType.Horizontal ? p.X : p.Y;

    public static BeamHoleGeometry Geometry(JwBeam beam)
    {
        var scale = beam.Drawing.Scale > 0 ? beam.Drawing.Scale : 1;
        var faces = FaceY();
        var canAdd = beam.DirectionType is BeamDirectionType.Horizontal or BeamDirectionType.Vertical;
        double origin = canAdd ? OriginX(beam) : 0;
        double s = beam.StartCenter - origin, e = beam.EndCenter - origin;
        if (s > e) (s, e) = (e, s);
        var holes = canAdd
            ? beam.Holes.Where(h => h?.Location is not null && h.IsMachining)
                .Select(h => new BeamPreviewHole(h.Id ?? "", Along(beam, h.Location) - origin, h.FirstCreateFrom == HoleCreateFrom.Manual,
                    h.KongNum == 4 ? 4 : 2, h.HasTop, h.HasCenter, h.HasBottom))
                .OrderBy(h => h.X).ToList()
            : [];
        return new BeamHoleGeometry(canAdd, s, e, faces.Top, faces.Center, faces.Bottom, scale,
            beam.Drawing.Export.HoleDiameter / 2 / scale, JwConstants.EllipseSpacing / 2 / scale,
            JwConstants.Kongjing / 2 / scale, holes);
    }

    /// <summary>
    /// 始芯からの距離（mm）を図面座標に直す。置けない位置・梁なら InvalidOperationException。
    /// 4 穴は両側の列（±28）が始芯～終芯の内側に入るように（範囲外の列は加工点にならない）。
    /// </summary>
    public static ManualHoleLocation Locate(JwProjectSubData floor, string beamId, ExportSettings settings, ParseSettings? parseSettings,
        double fromStartMm, int kongNum)
    {
        lock (JwwNative.Sync)
        {
            var beam = floor.DataToCanvas(settings, parseSettings).Beams.FirstOrDefault(b => b.Id == beamId)
                       ?? throw new InvalidOperationException("梁が見つかりません。");
            if (beam.DirectionType is not (BeamDirectionType.Horizontal or BeamDirectionType.Vertical))
                throw new InvalidOperationException("斜めの梁には穴を追加できません。");

            var g = Geometry(beam);
            var half = kongNum == 4 ? g.ColumnHalf : 0;
            var minMm = Math.Ceiling((half * g.MmPerUnit) + MarginMm);
            var maxMm = Math.Floor((g.EndCenterX - g.StartCenterX - half) * g.MmPerUnit - MarginMm);
            if (minMm > maxMm) throw new InvalidOperationException("梁が短すぎるため、この穴は追加できません。");
            var mm = Math.Round(fromStartMm);
            if (mm < minMm || mm > maxMm)
                throw new InvalidOperationException($"穴の位置は始芯から {minMm:0}～{maxMm:0} mm の範囲で指定してください。");

            var along = OriginX(beam) + g.StartCenterX + mm / g.MmPerUnit;
            return beam.DirectionType == BeamDirectionType.Horizontal
                ? new ManualHoleLocation(along, beam.Center, beam.DirectionType, g.MmPerUnit)
                : new ManualHoleLocation(beam.Center, along, beam.DirectionType, g.MmPerUnit);
        }
    }

    /// <summary>手動追加の穴の種類：4 穴は Center（±Kongjing/2 の 2 列）、2 穴は AddedHole（1 列）。</summary>
    public static KongzuType HoleTypeOf(int kongNum) => kongNum == 4 ? KongzuType.Center : KongzuType.AddedHole;
}
