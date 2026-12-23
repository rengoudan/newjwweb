using Jw.Domain.Auditing;

namespace Jw.Domain.Common;

/// <summary>システム設定（キーと値）。旧版はパソコンごとの appconfig.json に保存していた出力設定など。</summary>
public class SystemSetting : AuditedEntity, IAuditable
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";

    public string AuditDisplay => Key;

    public static class Keys
    {
        /// <summary>孔径（mm）。旧版 Csv.Kongjing。</summary>
        public const string HoleDiameter = "Export.HoleDiameter";
        /// <summary>梁製造 CSV の Y 方向調整（mm）。旧版 Csv.Ytiaozheng。</summary>
        public const string CsvYAdjust = "Export.CsvYAdjust";
        /// <summary>梁製造 CSV の穴位置に小数を許可する（false なら整数に四捨五入）。旧版 Csv.AllowDecimal。</summary>
        public const string CsvAllowDecimal = "Export.CsvAllowDecimal";
        /// <summary>200×200 勝方の連結端点孔の CSV（Y 座以降、JSON）。旧版 LianjieOffsets.Winner200Csv*。</summary>
        public const string Winner200LianjieCsv = "Export.Winner200LianjieCsv";
        /// <summary>解析の共通規則（穴の設定・連結の設定、JSON）。旧版 HoleRules・LianjieOffsets。</summary>
        public const string ParseRules = "Parse.Rules";
    }
}
