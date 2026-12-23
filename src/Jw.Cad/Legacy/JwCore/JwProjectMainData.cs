
namespace JwCore
{
    public class JwProjectMainData:BaseEntityData
    {
        public JwProjectMainData() {
            Biaochi = "";

        }
        public virtual string ProjectName { get; set; }

        public virtual int? BeamsNumber { get; set; }

        public virtual string? Biaochi { get; set; }

        public virtual int PillarCount { get; set; }

        public virtual int KPillarCount { get; set; }

        public virtual int SinglePillarCount { get; set; }

        public virtual int BCount { get; set; }

        public virtual int BGCount { get; set; }

        

        /// <summary>
        /// 楼层数量 也可是图纸数量
        /// </summary>
        public int FloorQuantity { get; set; }

        /// <summary>
        /// 已处理数量
        /// </summary>
        public int ParsedQuantity { get; set; }

        /// <summary>
        /// 总的导出次数
        /// </summary>
        public virtual int ExportCount { get; set; }

        public ProjectStatus ProjectStatus { get; set; }

        /// <summary>
        /// 工事地址
        /// </summary>
        public string SiteAddress { get; set; }

        /// <summary>
        /// 2026年12月10日 土台梁符号なし（確認済み）。true のとき土台梁符号が 0 件でも図面を取り込める。
        /// </summary>
        public bool NoDodaiBeamCode { get; set; }

        public long? JwCustomerDataId { get; set; }
        public virtual JwCustomerData? JwCustomerData { get; set; } = null!;

        /// <summary>
        /// 2026年11月21日 一覧表示用の顧客名（NewProjectMainPage の「顧客名」列が参照）。
        /// JwCustomerData を Include して読み込んだ場合に値が入る。DB 列ではない。
        /// </summary>
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string CustomerName => JwCustomerData?.CompanyName ?? "";
        public virtual List<JwProjectSubData> JwProjectSubDatas { get;  } = new();
    }
}
