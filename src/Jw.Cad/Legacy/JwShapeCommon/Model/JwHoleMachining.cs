using JwCore;
using JwwHelper;

namespace JwShapeCommon.Model
{
    /// <summary>
    /// 机加工 孔组所需的信息
    /// 在beam 的holeorder方法里 实现  对于一个孔组的 需要增加两个
    /// 内部实现tocsv的方法
    /// </summary>
    public class JwHoleMachining
    {
        // 移植：所属图纸（缩尺等），旧版读静态 JwFileConsts
        public JwDrawing Drawing { get; }

        public JwHoleMachining(JwDrawing drawing) { Drawing = drawing ?? throw new ArgumentNullException(nameof(drawing)); }


        public string Id { get; set; }

        public double RelativeStartDistance { get; set; }

        /// <summary>
        /// 用来绘制jww 使用 水平此为X  垂直此为Y  然后通过center 生成具体的location
        /// </summary>
        public double RealLocation { get; set; }

        /// <summary>
        /// 工字梁下翼缘 = CSV「左面穴」（来自 JwHole.HasBottom）
        /// 2026年11月22日 订正：原注释误写为「工字梁上面」
        /// </summary>
        public bool HasLeft { get; set; }


        /// <summary>
        /// 工字梁上翼缘 = CSV「右面穴」（来自 JwHole.HasTop）
        /// 2026年11月22日 订正：原注释误写为「工字梁下面」
        /// </summary>
        public bool HasRight { get; set; }

        /// <summary>
        /// 工字梁腹板（中间）= CSV「上面穴」（来自 JwHole.HasCenter）
        /// </summary>
        public bool HasTop { get; set; }

        public HoleCreateFrom HoleCreateFrom { get; set; }

        /// <summary>
        /// 2026年12月1日 G 端上下（翼缘）的追加孔列（GTopBottomAddHole 生成，G 中心往梁内侧 56mm）。
        /// 与 K柱・下階柱的翼缘孔列太近时会被去掉（JwBeam.DropGExtraNearPillar）。
        /// </summary>
        public bool IsGExtraFlange { get; set; }

        /// <summary>
        /// 2026年12月4日 手動追加の穴（HoleCreateFrom.Manual）を含む面。他の穴の列と同じ位置で合流しても、手動の面だけ色を変えるため面ごとに持つ。
        /// JwBeam.reifneedaddm で設定・合流する。
        /// </summary>
        public bool ManualLeft { get; set; }
        public bool ManualRight { get; set; }
        public bool ManualTop { get; set; }

        /// <summary>
        /// 2026年12月10日 这一列在面宽方向的一对孔的间距 mm（来自 JwHole.PairPitch）。
        /// 只有连结（BR8）端点孔且胜方为 200 时与 EllipseSpacing（56）不同；伏図・单梁图・CSV・3D 都按它处理。
        /// </summary>
        public double PairPitch { get; set; } = JwConstants.EllipseSpacing;

        /// <summary>2026年12月10日 是否为非标准孔距（需单独输出 CSV 的 Y・横ピッチ，不与标准列合流）</summary>
        public bool HasCustomPitch => Math.Abs(PairPitch - JwConstants.EllipseSpacing) > 1e-6;

        /// <summary>手動追加の穴を描く JW の線色（5＝マゼンタ）。通常の穴は 2。</summary>
        public const int ManualPenColor = 5;


        public string ToCsvString(double y, double? hxPitch = null)
        {
            // 2026年12月1日 小数を許可しない設定なら、穴位置を整数に四捨五入（0.5 は切り上げ）
            double x = Drawing.Export.CsvAllowDecimal ? RelativeStartDistance : Math.Round(RelativeStartDistance, 0, MidpointRounding.AwayFromZero);
            // 2026年12月10日 非标准孔距（200 胜方的连结端点孔）：横ピッチ = 孔距（156），由加工机按此打另一个孔
            double hx = hxPitch ?? JwConstants.CsvHxJianju;
            //double ysjv = Math.Abs(Y) + .CsvYwucha;
            return string.Format("{3},絶対,先端,{0},{1},1,{2},1,{4},\r\n", x.ToString("0.0"), y.ToString("0.0"), hx.ToString("0.0"), Drawing.Export.HoleDiameter.ToString("0.0"), JwConstants.CsvZxJianju.ToString("0.0"));
            //return $"{Id},{RelativeStartDistance},{HasLeft},{HasRight},{HasTop}";
        }

        /// <summary>
        /// 2026年12月10日 Y 座以降を指定文字列で出力する（200×200 勝方の連結端点孔、「連結の設定」で手動指定したとき）。
        /// 穴径・絶対・先端・X 座は ToCsvString と同じ。
        /// </summary>
        public string ToCsvStringWithTail(string tail)
        {
            double x = Drawing.Export.CsvAllowDecimal ? RelativeStartDistance : Math.Round(RelativeStartDistance, 0, MidpointRounding.AwayFromZero);
            return $"{Drawing.Export.HoleDiameter:0.0},絶対,先端,{x:0.0},{tail}\r\n";
        }

        /// <summary>
        /// 根据beam的baifangdistancetype
        /// 右上左下
        /// </summary>
        /// <param name="isadd"></param>
        /// <returns></returns>
        public JwHoleMachining GTopBottomAddHole(bool isadd)
        {
            var offset = JwConstants.Kongjing / Drawing.Scale;
            JwHoleMachining result = new JwHoleMachining(Drawing);
            result.Id = Guid.NewGuid().ToString();
            result.RelativeStartDistance = isadd ? this.RelativeStartDistance + offset * Drawing.Scale : this.RelativeStartDistance - offset * Drawing.Scale;
            result.RealLocation = isadd ? this.RealLocation + offset : this.RealLocation - offset;
            result.HasLeft = true;
            result.HasRight = true;
            result.HasTop = false;
            // 2026年12月1日 原来未设置由来，默认值成了 Pillar（与 K柱的孔无法区分）
            result.HoleCreateFrom = this.HoleCreateFrom;
            result.IsGExtraFlange = true;
            return result;
        }

        public JwHoleMachining GTopBottomAddHole(bool isadd, BaiFangGTBDistanceType baiFangGTB)
        {
            var offset = JwConstants.Kongjing / Drawing.Scale;
            JwHoleMachining result = new JwHoleMachining(Drawing);
            result.Id = Guid.NewGuid().ToString();
            result.RelativeStartDistance = isadd ? this.RelativeStartDistance + offset : this.RelativeStartDistance - offset;
            result.RealLocation = isadd ? this.RealLocation + offset : this.RealLocation - offset;
            result.HasLeft = true;
            result.HasRight = true;
            result.HasTop = false;
            return result;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="offset">为beamstart的coordrate</param>
        /// <param name="cy">cy 为绘制的梁面的中心线的y</param>
        /// <returns></returns>
        public List<JwwData> DrawToJww(double offset,double cy, bool manual = false)
        {
            short penColor = (short)(manual ? ManualPenColor : 2);
            var result = new List<JwwData>();
            var banjing = Drawing.Export.HoleDiameter / (2 * Drawing.Scale);
            var halfy=PairPitch/ (2 * Drawing.Scale); // 2026年12月10日 原来固定 EllipseSpacing
            JwwEnko enkoup = new JwwEnko();
            enkoup.m_nPenColor = penColor;
            enkoup.m_dHankei = banjing;
            enkoup.m_radKaishiKaku = 0;
            enkoup.m_radEnkoKaku = 6.2831853;
            enkoup.m_radKatamukiKaku = 0;
            enkoup.m_dHenpeiRitsu = 1;
            enkoup.m_bZenEnFlg = 1;
            enkoup.m_start_x = this.RealLocation-offset;
            enkoup.m_start_y = cy + halfy;
            enkoup.m_nLayer = (int)DrawShapeType.Beam + 1;
            result.Add(enkoup);
            JwwEnko enkodown = new JwwEnko();
            enkodown.m_nPenColor = penColor;
            enkodown.m_dHankei = banjing;
            enkodown.m_radKaishiKaku = 0;
            enkodown.m_radEnkoKaku = 6.2831853;
            enkodown.m_radKatamukiKaku = 0;
            enkodown.m_dHenpeiRitsu = 1;
            enkodown.m_bZenEnFlg = 1;
            enkodown.m_start_x = this.RealLocation - offset;
            enkodown.m_start_y = cy - halfy;
            enkodown.m_nLayer = (int)DrawShapeType.Beam + 1;
            result.Add(enkodown);
            return result;
        }
    }

    public class JwHoleMachiningComparint : IEqualityComparer<JwHoleMachining>
    {
        public bool Equals(JwHoleMachining? x, JwHoleMachining? y)
        {
            if (object.ReferenceEquals(x, null))
            {
                return false;
            }
            if (object.ReferenceEquals(y, null))
            {
                return false;
            }
            else
            {
                return x.Id.Equals(y.Id);
            }
        }

        public int GetHashCode(JwHoleMachining obj)
        {
            return obj.Id.GetHashCode();
        }

    }
}
