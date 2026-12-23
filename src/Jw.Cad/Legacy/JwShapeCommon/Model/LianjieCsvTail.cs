using System.Globalization;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年12月10日 200×200 勝方の連結（BR8）端点孔（非標準孔距の翼缘孔）の CSV 行で、Y 座以降の項目。
    /// CSV 1 行：穴径,絶相,先尾両端,X座,Y座,横穴数,横ピッチ,縦穴数,縦ピッチ,マーク番号,フランジ
    /// Manual = false：従来どおり自動（Y = -(孔距/2 + Y 調整量)、横穴数 1、横ピッチ = 孔距、縦穴数 1、縦ピッチ = CSV 設定の縦ピッチ）。
    /// Manual = true：ここで設定した値をそのまま出力する（右面・左面とも）。
    /// 「連結の設定」（LianjieOffsetForm）で変更、出力設定（ExportSettings.Winner200LianjieCsv）。CSV 出力時に反映（再解析は不要）。
    /// </summary>
    public sealed record LianjieCsvTail
    {
        public bool Manual { get; init; }
        public double Y { get; init; } = -78;
        public int HorizontalCount { get; init; } = 1;
        public double HorizontalPitch { get; init; } = 156;
        public int VerticalCount { get; init; } = 1;
        public double VerticalPitch { get; init; }
        /// <summary>マーク番号（空なら空欄）</summary>
        public string Mark { get; init; } = "";
        /// <summary>フランジ（空なら出力しない）</summary>
        public string Flange { get; init; } = "";

        /// <summary>自動のときの値（孔距 pairPitch の場合）。手動に切り替えたときの初期値にも使う。</summary>
        public static LianjieCsvTail Auto(double pairPitch, double yAdjust) => new()
        {
            Manual = false,
            Y = -(pairPitch / 2 + yAdjust),
            HorizontalCount = 1,
            HorizontalPitch = pairPitch,
            VerticalCount = 1,
            VerticalPitch = JwConstants.CsvZxJianju,
        };

        /// <summary>Y 座以降の CSV 文字列（行末の改行は含まない）。例：-78.0,1,156.0,1,0.0,</summary>
        public string ToCsvTail()
        {
            var ci = CultureInfo.InvariantCulture;
            var s = string.Join(",",
                Y.ToString("0.0", ci),
                HorizontalCount.ToString(ci),
                HorizontalPitch.ToString("0.0", ci),
                VerticalCount.ToString(ci),
                VerticalPitch.ToString("0.0", ci),
                Clean(Mark));
            var flange = Clean(Flange);
            return flange.Length == 0 ? s : s + "," + flange;
        }

        /// <summary>カンマ・改行は CSV の列を崩すので除く</summary>
        private static string Clean(string? v) =>
            (v ?? "").Replace(",", "").Replace("\r", "").Replace("\n", "").Trim();
    }
}
