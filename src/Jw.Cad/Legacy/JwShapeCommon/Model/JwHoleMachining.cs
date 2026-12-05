using JwCore;
using JwwHelper;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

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
        /// 2026年12月6日 手動追加の穴（HoleCreateFrom.Manual）を含む面。他の穴の列と同じ位置で合流しても、手動の面だけ色を変えるため面ごとに持つ。
        /// JwBeam.reifneedaddm で設定・合流する。
        /// </summary>
        public bool ManualLeft { get; set; }
        public bool ManualRight { get; set; }
        public bool ManualTop { get; set; }

        /// <summary>手動追加の穴を描く JW の線色（5＝マゼンタ）。通常の穴は 2。</summary>
        public const int ManualPenColor = 5;


        public string ToCsvString(double y)
        {

            //double ysjv = Math.Abs(Y) + .CsvYwucha;
            return string.Format("{3},絶対,先端,{0},{1},1,{2},1,0.0,\r\n", RelativeStartDistance.ToString("0.0"), y.ToString("0.0"), "0.0", Drawing.Export.HoleDiameter.ToString("0.0"));
            //return $"{Id},{RelativeStartDistance},{HasLeft},{HasRight},{HasTop}";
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
            var halfy=JwConstants.EllipseSpacing/ (2 * Drawing.Scale);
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
