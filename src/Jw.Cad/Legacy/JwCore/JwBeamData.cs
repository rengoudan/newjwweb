using NetTopologySuite.Geometries;

namespace JwCore
{
    public class JwBeamData: JwSquareBaseData
    {
        public string BeamCode { get; set; } = "";

        public string FloorName { get; set; } = "";

        public string GongQu { get; set; } = "";

        public bool HasQieGe { get; set; } = false;

        public int QieGeCount { get; set; }

        /// <summary>
        /// 是否为父beam  只有切割 才为True
        /// </summary>
        public bool IsParentBeam { get; set; } = false;

        public bool IsQiegeBeam { get; set; } = false;

        public double Length { get; set; }

        public double XXLength { get; set; }

        public bool HasStartSide { get; set; }

        public bool HasEndSide { get; set; }

        public KongzuType StartTelosType { get; set; }

        public KongzuType EndTelosType { get; set; }

        public string JwProjectSubDataId { get; set; }

        /// <summary>
        /// 默认梁的 型号
        /// </summary>
        public virtual string BeamXHId { get; set; } = string.Empty;

        public virtual string BeamXHName { get; set; } = string.Empty;

        public double StartCenter { get; set; }

        /// <summary>
        /// 中心终点
        /// </summary>
        public double EndCenter { get; set; }

        /// <summary>
        /// 2026年3月28日 是否有败方G
        /// </summary>
        public bool HasBFG { get; set; }

        public string InitialBeamCode { get; set; } = "";

        /// <summary>
        /// 2026年12月10日 芯長から計算した、土台梁符号と比べる前の初期梁符号。
        /// 土台梁符号と重なった場合、InitialBeamCode は顺延後の値になり、ここには元の値が残る。
        /// 土台梁符号を変えたあとの「梁番号の一括付け直し」で、ここから顺延をやり直す。空 = 旧データ（InitialBeamCode と同じ）。
        /// </summary>
        public string RawInitialBeamCode { get; set; } = "";

        /// <summary>2026年12月10日 InitialBeamCode が土台梁符号との重なりで顺延されたか（顺延されたものは末尾 A を外さない）</summary>
        public bool IsDodaiShifted { get; set; }

        /// <summary>
        /// 同上 在选择查看梁的时候 如果上面的属性为true则允许设置此
        /// </summary>
        public BaiFangGTBDistanceType BaiFangGTBDistance { get; set; } = BaiFangGTBDistanceType.A35;

        /// <summary>
        /// 2026年12月1日 設計図から測った梁の幅（mm）
        /// </summary>
        public double SectionWidth { get; set; } = 100;

        /// <summary>
        /// 2026年12月1日 梁の幅の区分（100 / 200）
        /// </summary>
        public BeamWidthType WidthType { get; set; } = BeamWidthType.W100;

        /// <summary>
        /// 2026年12月1日 G 端のとき、勝方の中心線から敗方の端面までの距離（mm）= 勝方の幅/2 + 隙間。
        /// 勝方 100 なら 55、勝方 200 なら 105（隙間 5 のとき）。
        /// </summary>
        public double StartGOffset { get; set; } = 55;

        public double EndGOffset { get; set; } = 55;

        /// <summary>
        /// 2026年12月1日 G 端の上下追加穴が K柱・下階柱の穴と 45mm 未満のため削除された梁（要確認）。
        /// 穴の計算（JwBeam.holeorder）の結果を保存時に写す。工事一覧の状態列・階画面の「確認」列で使う。
        /// </summary>
        public bool HasDroppedGExtraHole { get; set; }
        /// <summary>
        /// 2026年4月21日 增加梁指纹的概念
        /// </summary>
        public string BeamSignature { get; set; } = "";

        public virtual bool HasCsv { get; set; }=true;

        /// <summary>
        /// 增加角度 2026年7月9日
        /// </summary>
        public double Jiaodu { get; set; }

        /// <summary>
        /// 增加中心点 2026年7月9日
        /// </summary>
        public Point? CenterPoint { get; set; }


        public JwProjectSubData JwProjectSubData { get; set; } = null!;

        public List<JwHoleData> JwHoles { get; } = new();

        public List<JwBeamVerticalData> JwBeamVerticalDatas { get; } = new();
    }

    public class JwBeamHuiZong
    {
        public string BeamSignature { get; set; }

        public string InitialBeamCode { get; set; }

        public string BeamCode { get; set; }

        public int BeamCount { get; set; }

        public double TotalLength { get; set; }

        public double TotalXXLength { get; set; }

        public string Remark { get; set; } 

        public List<JwBeamData> BeamDatas { get; set; }
    }
}
