using System.ComponentModel.DataAnnotations.Schema;

namespace JwCore
{
    public class JwMaterialData: BaseGuidEntityData
    {
        /// <summary>
        /// 材料名称 全程 
        /// </summary>
        public string MaterialName { get; set; }

        /// <summary>
        /// 通用标识 缩写
        /// </summary>
        public string GeneralTitle { get; set; }

        /// <summary>
        /// 参数明细
        /// </summary>
        public string MaterialParameter { get; set; }

        [NotMapped]
        public virtual string MaterialDescription
        {
            get { return MaterialName + MaterialParameter; }
        }

        /// <summary>
        /// 单价
        /// </summary>
        public decimal UnitPrice { get; set; }

        public string UnitName { get; set; }

        /// <summary>
        /// 备用数值参数 默认为0
        /// </summary>
        public double NumParameter { get; set; }

        /// <summary>
        /// 可以用枚举 梁 柱 金物
        /// </summary>
        public MaterialType MaterialType { get; set; }

        /// <summary>
        /// 2026年12月1日 梁の幅の区分（梁のときだけ使う。100 → H-200x100 系、200 → H-200x200 系）。
        /// 予算作成時に、解析した梁の幅と同じ区分の型番だけを選択肢に出す。梁以外は null。
        /// </summary>
        public BeamWidthType? BeamWidth { get; set; }

        [NotMapped]
        public virtual string BeamWidthText => BeamWidth is { } w ? $"{(int)w}mm" : "";

        public string Remark { get; set; }

        public string JwMaterialTypeDataId { get; set; }

        public JwMaterialTypeData JwMaterialTypeData { get; set; }
    }
}
