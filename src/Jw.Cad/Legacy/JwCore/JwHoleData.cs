
namespace JwCore
{
    public class JwHoleData:JwSquareBaseData
    {
        public bool HasTop { get; set; }

        public bool HasCenter { get; set; }

        public bool HasBottom { get; set; }

        public int KongNum { get; set; }

        public HoleCreateFrom FirstCreateFrom { get; set; }

        public HoleCreateFrom ChangeFrom { get; set; }

        public bool IsStart { get;set; }

        public bool IsEnd { get;set; }

        public KongzuType HoleType { get; set; }

        //孔径和 孔间距存在 projectsub 里
        public virtual string JwBeamDataId { get; set; }

        public virtual JwBeamData JwBeamData { get; set; } = null!;

        /// <summary>
        /// 拥有前 的链接洞
        /// </summary>
        public bool HasPreLinkHole { get; set; }

        public bool HasBhLinkHole { get; set; }

        /// <summary>
        /// 是否加工显示
        /// 2026年7月17日
        /// </summary>
        public bool IsMachining { get; set; }

        /// <summary>
        /// 2026年12月10日 一对孔（勝方の幅方向）の間隔 mm。連結（BR8）端点の孔で勝方が 200 のときだけ 156（±78）など、
        /// それ以外の孔は従来どおり 56。
        /// </summary>
        public double PairPitch { get; set; } = 56;
    }
}
