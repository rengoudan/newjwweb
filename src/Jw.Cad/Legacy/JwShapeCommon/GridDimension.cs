using System.Globalization;
using JwCore;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年11月23日 通り芯（梁の中心線）の寸法の共通処理。
    /// 水平梁は Center＝Y、垂直梁は Center＝X（JwSquareBase.Center：幅の狭い側の中央）。
    /// 同じ中心線上に分かれた梁（切断梁など）は 1 本の通り芯として扱う。
    /// </summary>
    public static class GridDimension
    {
        /// <summary>1 本の通り芯：Value＝図面座標（Center）、Pos＝描く位置（jww では Value と同じ、画面では画面座標）。</summary>
        public readonly record struct Line(double Value, double Pos);

        /// <summary>中心線をまとめて並べる（tol 以内は同じ線。並びは描く位置の順）。</summary>
        public static List<Line> Merge(IEnumerable<(double Value, double Pos)> items, double tol)
        {
            var result = new List<(double Value, double PosSum, int Count)>();
            foreach (var (v, p) in items.OrderBy(i => i.Value))
            {
                if (result.Count > 0 && Math.Abs(result[^1].Value - v) <= tol)
                {
                    var last = result[^1];
                    result[^1] = (last.Value, last.PosSum + p, last.Count + 1);
                }
                else result.Add((v, p, 1));
            }
            return result.Select(r => new Line(r.Value, r.PosSum / r.Count)).OrderBy(l => l.Pos).ToList();
        }

        /// <summary>2 本の通り芯の間隔（実寸 mm、整数、3 桁区切り）。</summary>
        public static string Text(double value1, double value2, double scale) =>
            Math.Round(Math.Abs(value2 - value1) * scale, 0).ToString("#,0", CultureInfo.InvariantCulture);

        /// <summary>同じ線とみなす許容差（図面座標。実寸 1mm）。</summary>
        public static double Tolerance(double scale) => 1.0 / (scale > 0 ? scale : 1);

        // ───────────── 2026年12月1日 梁の芯芯寸法（解析プレビュー・jww 出力で共通） ─────────────

        /// <summary>梁 1 本の芯芯情報（図面座標）：Center＝中心線（水平＝Y、垂直＝X）、Start/End＝芯芯の両端。Web のプレビューは保存データから、jww 出力は画布の梁から作る。</summary>
        public readonly record struct BeamSpan(BeamDirectionType Dir, double Center, double Start, double End);

        public static BeamSpan SpanOf(JwBeam b) => new(b.DirectionType, CenterLineOf(b), b.StartCenter, b.EndCenter);

        /// <summary>1 段分：同じ中心線の梁の芯芯（Start, End：図面座標、Start 昇順）。</summary>
        public sealed record Layer(double CenterLine, List<(double Start, double End)> Spans);

        /// <summary>梁の中心線（水平＝Y、垂直＝X）。CenterLine が未設定（0）のときは Center を使う。</summary>
        public static double CenterLineOf(JwBeam b) => b.CenterLine != 0 ? b.CenterLine : b.Center;

        /// <summary>同じ中心線の梁ごとに 1 段にまとめる（CenterLine 昇順）。同じ芯芯の梁（重なり）は 1 つにまとめる。</summary>
        public static List<Layer> Layers(IEnumerable<BeamSpan> beams, BeamDirectionType dir, double tol)
        {
            var layers = new List<Layer>();
            foreach (var b in beams.Where(b => b.Dir == dir).OrderBy(b => b.Center))
            {
                double s = Math.Min(b.Start, b.End), e = Math.Max(b.Start, b.End);
                if (e - s <= tol) continue;
                double cl = b.Center;
                if (layers.Count == 0 || Math.Abs(layers[^1].CenterLine - cl) > tol)
                    layers.Add(new Layer(cl, new List<(double, double)>()));
                var spans = layers[^1].Spans;
                if (!spans.Any(p => Math.Abs(p.Start - s) <= tol && Math.Abs(p.End - e) <= tol))
                    spans.Add((s, e));
            }
            foreach (var l in layers) l.Spans.Sort((x, y) => x.Start.CompareTo(y.Start));
            return layers;
        }

        /// <summary>
        /// 中心線の中間値（最小と最大の中央）で 2 つに分ける。
        /// High＝中間値以上（水平梁なら上側、垂直梁なら右側）：内側から外側へ CenterLine 昇順（大きいほど外側）。
        /// Low＝中間値未満（水平梁なら下側、垂直梁なら左側）：内側から外側へ CenterLine 降順（小さいほど外側）。
        /// 同じ方向の中で起点・終点が同じ寸法は 1 つだけ残す（High の内側 → 外側、Low の内側 → 外側の順で最初のもの）。空になった段は詰める。
        /// </summary>
        public static (List<Layer> High, List<Layer> Low) SplitLayers(IEnumerable<BeamSpan> beams, BeamDirectionType dir, double tol)
        {
            var layers = Layers(beams, dir, tol);
            if (layers.Count == 0) return (layers, new());
            double mid = (layers[0].CenterLine + layers[^1].CenterLine) / 2;
            var high = layers.Where(l => l.CenterLine >= mid - tol).ToList();
            var low = layers.Where(l => l.CenterLine < mid - tol).OrderByDescending(l => l.CenterLine).ToList();

            var seen = new List<(double Start, double End)>();
            List<Layer> Dedup(List<Layer> side)
            {
                var result = new List<Layer>();
                foreach (var l in side)
                {
                    var spans = new List<(double Start, double End)>();
                    foreach (var p in l.Spans)
                    {
                        if (seen.Any(q => Math.Abs(q.Start - p.Start) <= tol && Math.Abs(q.End - p.End) <= tol)) continue;
                        seen.Add(p);
                        spans.Add(p);
                    }
                    if (spans.Count > 0) result.Add(new Layer(l.CenterLine, spans));
                }
                return result;
            }
            high = Dedup(high);
            low = Dedup(low);
            return (high, low);
        }
    }
}
