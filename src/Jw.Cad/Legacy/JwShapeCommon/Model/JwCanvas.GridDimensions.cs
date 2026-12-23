using JwCore;
using JwwHelper;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年11月23日 設計図の jww 出力に寸法を追加する（番付図上・番付図下・ブレース施工図）。
    /// 2026年12月1日 Sub の解析プレビュー（JwShowBeams.Dimensions.cs）と同じ寸法に変更：各梁の芯芯間距離（StartCenter ～ EndCenter）。
    /// ・水平梁：中心線（Y）ごとに 1 段。中心線の中間値以上は図の上側、未満は下側。図の端に近い梁ほど外側。
    /// ・垂直梁：中心線（X）ごとに 1 段。中間値以上は右側、未満は左側。端に近い梁ほど外側。
    /// ・同じ方向の中で起点・終点が同じ寸法は 1 つだけ（図に近い段のもの）。段の分け方は GridDimension.SplitLayers で共通。
    /// ・数字は寸法線の外側（図に重ならない）
    /// ・色はブレース長さの寸法（JwLianjieSingle）と同じ灰色の設定：線色 2、文字 2×3、端点 線色 9
    /// 梁・穴・CSV など他の出力内容は変えない（追加のみ）。
    /// </summary>
    public partial class JwCanvas
    {
        // 図面（用紙）上の寸法。jww の座標は用紙 mm（実寸＝座標×縮尺）
        private const double DimLayerPitch = 6; // 段の間隔（図の外形から 1 段目までも同じ）
        private const double DimTextGap = 0.8;  // 寸法線と数字の間
        private const double DimTextW = 2;      // 文字幅
        private const double DimTextH = 3;      // 文字高さ
        private const short DimPenColor = 2;    // 灰色（ブレース長さの寸法と同じ）
        private const short DimTenColor = 9;

        /// <summary>梁の芯芯寸法（jww データ）。梁が無ければ空。</summary>
        public List<JwwData> DrawGridDimensions()
        {
            var jd = new List<JwwData>();
            if (Beams == null || Beams.Count == 0) return jd;

            // 図の外形（梁・柱）
            var pts = new List<JWPoint>();
            void AddCorners(JwSquareBase s)
            {
                foreach (var p in new[] { s.TopLeft, s.TopRight, s.BottomLeft, s.BottomRight })
                    if (p != null) pts.Add(p);
            }
            foreach (var b in Beams) AddCorners(b);
            if (Pillars != null) foreach (var p in Pillars) AddCorners(p);
            if (pts.Count == 0) return jd;
            double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X), minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);

            // 2026年12月1日 解析プレビューと同じ：各梁の芯芯寸法を中心線ごとに段に並べる
            // 水平梁（X 方向の寸法）：jww は Y 上向きなので High（中心線が大きい）＝上側（maxY の外）、Low＝下側
            var h = GridDimension.SplitLayers(Beams.Select(GridDimension.SpanOf), BeamDirectionType.Horizontal, GridDimension.Tolerance(Drawing.Scale));
            for (int i = 0; i < h.High.Count; i++)
                foreach (var (s, e) in h.High[i].Spans)
                    jd.AddRange(Dim(s, e, maxY + DimLayerPitch * (i + 1), true, +1, GridDimension.Text(s, e, Drawing.Scale)));
            for (int i = 0; i < h.Low.Count; i++)
                foreach (var (s, e) in h.Low[i].Spans)
                    jd.AddRange(Dim(s, e, minY - DimLayerPitch * (i + 1), true, -1, GridDimension.Text(s, e, Drawing.Scale)));

            // 垂直梁（Y 方向の寸法）：High（中心線が大きい）＝右側、Low＝左側
            var v = GridDimension.SplitLayers(Beams.Select(GridDimension.SpanOf), BeamDirectionType.Vertical, GridDimension.Tolerance(Drawing.Scale));
            for (int i = 0; i < v.High.Count; i++)
                foreach (var (s, e) in v.High[i].Spans)
                    jd.AddRange(Dim(s, e, maxX + DimLayerPitch * (i + 1), false, +1, GridDimension.Text(s, e, Drawing.Scale)));
            for (int i = 0; i < v.Low.Count; i++)
                foreach (var (s, e) in v.Low[i].Spans)
                    jd.AddRange(Dim(s, e, minX - DimLayerPitch * (i + 1), false, -1, GridDimension.Text(s, e, Drawing.Scale)));
            return jd;
        }

        /// <summary>
        /// 寸法 1 つ（寸法線・数字・両端の点）。horizontalDim＝X 方向の寸法（線は y＝at）。
        /// 数字は寸法線の外側（outward 方向）に置く。縦の寸法は 90° 回転（下から上へ読む。文字の上は −X 方向）。
        /// </summary>
        private static List<JwwData> Dim(double a, double b, double at, bool horizontalDim, int outward, string text)
        {
            var result = new List<JwwData>();
            var s = new JwwSunpou();
            s.m_Sen.m_nPenColor = DimPenColor;
            s.m_Sen.m_nPenStyle = 1;
            double textLen = text.Length * DimTextW;
            double mid = (a + b) / 2;
            if (horizontalDim)
            {
                s.m_Sen.m_start_x = a; s.m_Sen.m_start_y = at;
                s.m_Sen.m_end_x = b; s.m_Sen.m_end_y = at;
                s.m_Moji.m_start_x = mid - textLen / 2;
                s.m_Moji.m_start_y = outward > 0 ? at + DimTextGap : at - DimTextGap - DimTextH;
                s.m_Moji.m_degKakudo = 0;
            }
            else
            {
                s.m_Sen.m_start_x = at; s.m_Sen.m_start_y = a;
                s.m_Sen.m_end_x = at; s.m_Sen.m_end_y = b;
                // 90° 回転：基準線から −X 側に文字が立つ
                s.m_Moji.m_start_x = outward > 0 ? at + DimTextGap + DimTextH : at - DimTextGap;
                s.m_Moji.m_start_y = mid - textLen / 2;
                s.m_Moji.m_degKakudo = 90;
            }
            s.m_Moji.m_string = text;
            s.m_Moji.m_dSizeX = DimTextW;
            s.m_Moji.m_dSizeY = DimTextH;
            result.Add(s);

            foreach (var (x, y) in horizontalDim ? new[] { (a, at), (b, at) } : new[] { (at, a), (at, b) })
                result.Add(new JwwTen { m_start_x = x, m_start_y = y, m_nPenColor = DimTenColor, m_nPenStyle = 1 });
            return result;
        }
    }
}
