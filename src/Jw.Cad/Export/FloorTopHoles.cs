using JwCore;
using JwShapeCommon;
using JwShapeCommon.Model;

namespace Jw.Cad.Export;

/// <summary>梁の上面（上フランジ＝CSV「右面穴」）の穴の円。図面座標（Y は上向き）。R は半径。</summary>
public sealed record TopFaceHole(string BeamId, double X, double Y, double R);

/// <summary>
/// 階の平面図に描く穴（旧版「番付図（上）」上F孔伏図：<c>JwBeam.DrawBeamWithHoleToJww(true)</c> と同じ）。
/// 梁ごとに holeorder が作った加工穴のうち HasRight（上フランジ）のものを、
/// 梁の長さ方向は RealLocation、幅方向は中心線 ± 孔距/2（56/2 mm）の 2 か所に、孔径（既定 17.5 mm）の円で描く。
/// </summary>
public static class FloorTopHoles
{
    public static IReadOnlyList<TopFaceHole> Build(JwProjectSubData floor, ExportSettings settings, ParseSettings? parseSettings = null)
    {
        if (floor.Location is null || floor.JwBeamDatas.Count == 0) return [];
        lock (JwwNative.Sync)
        {
            var canvas = floor.DataToCanvas(settings, parseSettings);
            var scale = canvas.Drawing.Scale > 0 ? canvas.Drawing.Scale : 1;
            var r = canvas.Drawing.Export.HoleDiameter / (2 * scale);
            var half = JwConstants.Kongjing / (2 * scale);
            var result = new List<TopFaceHole>();
            foreach (var beam in canvas.Beams)
            {
                var horizontal = beam.DirectionType == BeamDirectionType.Horizontal;
                if (!horizontal && beam.DirectionType != BeamDirectionType.Vertical) continue;
                foreach (var m in beam.JwHoleMachinings.Where(t => t.HasRight).OrderBy(t => t.RelativeStartDistance))
                {
                    if (horizontal)
                    {
                        result.Add(new TopFaceHole(beam.Id, m.RealLocation, beam.Center + half, r));
                        result.Add(new TopFaceHole(beam.Id, m.RealLocation, beam.Center - half, r));
                    }
                    else
                    {
                        result.Add(new TopFaceHole(beam.Id, beam.Center + half, m.RealLocation, r));
                        result.Add(new TopFaceHole(beam.Id, beam.Center - half, m.RealLocation, r));
                    }
                }
            }
            return result;
        }
    }
}
