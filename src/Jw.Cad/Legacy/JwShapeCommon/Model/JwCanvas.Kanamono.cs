using JwCore;
using JwwHelper;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年12月21日 金物伏図（梁の伏図に B／BG 金物の絵を赤で配置した jww）。
    /// ・梁・ブレース・通り芯の寸法はブレース施工図（DrawLinesToJww）と同じ
    /// ・金物は解析済みの LinkParts（Location＝接合の中心、Directed＝金物が付く側。jww は Y 上向き：Up＝+Y）
    ///   形と大きさは階画面の金物表示（JwLinkDraw）と同じ：本体 幅 GoujianWidth × 奥行 GoujianHeight を中心から 10 mm 離して置く、
    ///   BG は本体の外側に 幅 20 × 長さ 90 のリブ（敗方のウェブに付く）
    /// ・金物は塗りつぶし（ソリッド）線色 8（赤）、専用のレイヤーに置く（jww 上で表示を切り替えられる）
    /// ・図の上に階名と金物の個数を書く
    /// 新しい出力を追加するだけで、既存の出力・解析・CSV は変えない。
    /// </summary>
    public partial class JwCanvas
    {
        /// <summary>金物の線色（jww の線色 8＝赤）。</summary>
        public const short KanamonoPenColor = 8;

        /// <summary>金物のレイヤー（既存の出力が使う 1～12 と重ならない番号）。</summary>
        public const int KanamonoLayer = 13;

        public List<JwwData> DrawKanamonoToJww()
        {
            var jd = new List<JwwData>();
            foreach (var item in Beams)
            {
                jd.AddRange(item.DrawToJww());
            }
            foreach (var lj in LianjieLsts)
            {
                jd.AddRange(lj.DrawToJww());
            }
            if (OthersDatas.Count > 0)
            {
                jd.AddRange(OthersDatas);
            }
            jd.AddRange(DrawGridDimensions());

            int b = 0, bg = 0;
            foreach (var part in LinkParts ?? new List<JwLinkPart>())
            {
                var shapes = KanamonoShape(part);
                if (shapes.Count == 0) continue;
                jd.AddRange(shapes);
                if (part.GouJianType == GouJianType.BG) bg++; else b++;
            }
            jd.AddRange(DrawKanamonoTitle(b, bg));
            return jd;
        }

        /// <summary>金物 1 個（本体＋BG のリブ）。向き・種類が無いものは描かない。</summary>
        public List<JwwData> KanamonoShape(JwLinkPart part)
        {
            var result = new List<JwwData>();
            if (part?.BjCenterPoint == null || part.GouJianType == GouJianType.None) return result;
            var (nx, ny) = part.Directed switch
            {
                TaggDirect.Up => (0, 1),
                TaggDirect.Down => (0, -1),
                TaggDirect.Left => (-1, 0),
                TaggDirect.Right => (1, 0),
                _ => (0, 0),
            };
            if (nx == 0 && ny == 0) return result;

            double scale = Drawing.Scale > 0 ? Drawing.Scale : 1;
            double w = JwConstants.GoujianWidth / scale;   // 材軸方向の幅
            double h = JwConstants.GoujianHeight / scale;  // 外向きの奥行
            double off = 10 / scale;                        // 中心からの離れ
            double cx = part.BjCenterPoint.X, cy = part.BjCenterPoint.Y;

            // 局所座標（t＝材軸方向、n＝外向き）→ 図面座標
            (double X, double Y) P(double t, double n) => (cx + t * -ny + n * nx, cy + t * nx + n * ny);

            result.Add(Solid(P(-w / 2, off), P(w / 2, off), P(w / 2, off + h), P(-w / 2, off + h)));
            if (part.GouJianType == GouJianType.BG)
            {
                double rw = 20 / scale, rl = 90 / scale;
                result.Add(Solid(P(-rw / 2, off + h), P(rw / 2, off + h), P(rw / 2, off + h + rl), P(-rw / 2, off + h + rl)));
            }
            return result;
        }

        private static JwwSolid Solid((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d) => new JwwSolid
        {
            m_nLayer = KanamonoLayer,
            m_nPenColor = KanamonoPenColor,
            m_start_x = a.X, m_start_y = a.Y,
            m_end_x = b.X, m_end_y = b.Y,
            m_DPoint2_x = c.X, m_DPoint2_y = c.Y,
            m_DPoint3_x = d.X, m_DPoint3_y = d.Y,
        };

        /// <summary>図の上（通り芯の寸法の外）に「階名　金物伏図　B金物 n 個・BG金物 m 個」。</summary>
        private List<JwwData> DrawKanamonoTitle(int b, int bg)
        {
            var jd = new List<JwwData>();
            if (Beams == null || Beams.Count == 0) return jd;
            var pts = Beams.SelectMany(x => new[] { x.TopLeft, x.TopRight, x.BottomLeft, x.BottomRight }).Where(p => p != null).ToList();
            if (pts.Count == 0) return jd;
            double minX = pts.Min(p => p.X), maxY = pts.Max(p => p.Y);
            int layers = GridDimension.SplitLayers(Beams.Select(GridDimension.SpanOf), BeamDirectionType.Horizontal, GridDimension.Tolerance(Drawing.Scale)).High.Count;
            double y = maxY + DimLayerPitch * (layers + 2);

            jd.Add(new JwwMoji
            {
                m_string = $"{FloorName}　金物伏図",
                m_start_x = minX, m_start_y = y + 6,
                m_dSizeX = 4, m_dSizeY = 5, m_dKankaku = 0.5,
                m_nPenColor = 2, m_nLayer = KanamonoLayer,
            });
            jd.Add(new JwwMoji
            {
                m_string = $"B金物 {b} 個・BG金物 {bg} 個（赤）",
                m_start_x = minX, m_start_y = y,
                m_dSizeX = 3, m_dSizeY = 4, m_dKankaku = 0.3,
                m_nPenColor = KanamonoPenColor, m_nLayer = KanamonoLayer,
            });
            return jd;
        }
    }
}
