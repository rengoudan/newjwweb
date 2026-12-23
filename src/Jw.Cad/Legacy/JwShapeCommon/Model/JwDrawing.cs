using JwCore;
using JwShapeCommon.Jwbase;

namespace JwShapeCommon
{
    /// <summary>
    /// 一次解析使用的设定（不可变）。旧版放在 JwFileConsts 的静态字段里，由设定画面在解析前写入；
    /// 现在作为参数显式传入解析器，多个解析可以同时进行、互不影响。
    /// </summary>
    public sealed class ParseSettings
    {
        /// <summary>梁輪郭線の線色。</summary>
        public JwColor BeamParseColor { get; init; } = JwColor.Of(-1);
        /// <summary>注釈（梁符号）の線色。</summary>
        public JwColor BeamSymbolTextColor { get; init; } = JwColor.Of(-1);
        /// <summary>継手記号の線色。</summary>
        public JwColor BeamSplitParseColor { get; init; } = JwColor.Of(-1);
        /// <summary>柱の線色。</summary>
        public JwColor BeamPillarParseColor { get; init; } = JwColor.Of(-1);
        public JwPenStyle PillarPenStyle { get; init; } = JwPenStyle.Of(-1);
        public JwPenStyle SplitPenStyle { get; init; } = JwPenStyle.Of(-1);
        /// <summary>ブレースの線色。</summary>
        public JwColor LianjieParseColor { get; init; } = JwColor.Of(-1);
        /// <summary>追加の穴の線色。</summary>
        public JwColor EWaiKongColor { get; init; } = JwColor.Of(-1);
        /// <summary>下階柱記号の線色番号。</summary>
        public int BRParseColore { get; init; } = 1;

        /// <summary>識別範囲エラー（継手の近接距離）。自動解析で切断梁が見つからないときだけ、判定中に一時的に広げる（JwFileHandle.Cutting.cs）。</summary>
        public double NearSpliteMax { get; set; } = 1;
        /// <summary>梁の識別範囲（基準値 + 導入時の補正）。</summary>
        public double MaxBeamScope { get; init; } = JwConstants.MaxBeamScope;

        public LianjieParsingMethod LianjieParsingMethod { get; init; } = LianjieParsingMethod.OnBeam;
        public PillarDrawingMethod PillarDrawingMethod { get; init; } = PillarDrawingMethod.Shape;
        public PillarDrawingMethod SpliteDrawingMethod { get; init; } = PillarDrawingMethod.Shape;
        /// <summary>K 柱の型（900／910）。InferKPillarType が有効な解析では、柱の識別後に図面から判定した値で置き換える。</summary>
        public KPillarType Ktype { get; set; } = KPillarType.A900;
        /// <summary>自動解析時 true：柱の識別後に K 柱の間隔から Ktype を判定する（旧版 JwFileConsts.KtypeAuto）。</summary>
        public bool InferKPillarType { get; init; }
        public LianjieCompentType LjCompentType { get; init; } = LianjieCompentType.BR8;
        /// <summary>最少打孔策略。</summary>
        public bool MinimalStrategy { get; init; }
        /// <summary>識別時に退化矩形（面積 0）を除外する。</summary>
        public bool ExcludeDegenerateRectangles { get; init; }

        /// <summary>勝方が 200mm 梁のときの勝方と敗方の隙間（mm）。顧客の解析設定。旧版 JwFileConsts.Gjianju200。</summary>
        public double Gap200 { get; init; } = JwConstants.Gjianju;

        /// <summary>自動解析（設定を図面に合わせて調整してよい）。継手があるのに切断梁が無いとき、継手の近接距離を広げて判定し直す。</summary>
        public bool IsAutoParse { get; init; }

        /// <summary>穴あけ・連結・幅判定の共通規則（顧客に関係しない）。旧版は appconfig.json。</summary>
        public ParseRules Rules { get; init; } = ParseRules.Default;

        /// <summary>
        /// G 端：勝方の中心線から敗方の端面までの距離（mm）= 勝方の公称幅/2 + 隙間。勝方 100 → 55、勝方 200 → 100 + Gap200。
        /// 公称幅を使うのは、図面の測定誤差（99.99 など）で孔位置がずれないようにするため。
        /// </summary>
        public double WinnerGOffset(BeamWidthType winner) =>
            (int)winner / 2.0 + (winner == BeamWidthType.W200 ? Gap200 : JwConstants.Gjianju);

        /// <summary>导出等不做识别的场合使用的默认设定。</summary>
        public static ParseSettings Default { get; } = new();
    }

    /// <summary>
    /// 出力（JW 図面・梁製造 CSV）の設定。旧版はアプリの設定画面（appconfig.json の Csv 節）で変更でき、
    /// 起動時に静的変数 JwFileConsts.EllipseDiameter / CsvYTiaozheng に入れていた。
    /// 新版はシステム設定（データベース）に保存し、出力のたびに渡す。
    /// </summary>
    public sealed class ExportSettings
    {
        /// <summary>孔径（mm）。旧版 Csv.Kongjing。図面の穴の円と CSV の孔径列に使う。</summary>
        public double HoleDiameter { get; init; } = 17;

        /// <summary>梁製造 CSV の Y 方向調整（mm）。旧版 Csv.Ytiaozheng。</summary>
        public double CsvYAdjust { get; init; }

        /// <summary>梁製造 CSV の穴位置（先端からの距離）に小数を許可する。false なら整数に四捨五入。旧版 Csv.AllowDecimal。</summary>
        public bool CsvAllowDecimal { get; init; } = true;

        /// <summary>200×200 勝方の連結端点孔の CSV 行（Y 座以降）。旧版 LianjieOffsets.Winner200Csv*。</summary>
        public LianjieCsvTail Winner200LianjieCsv { get; init; } = new();

        public static ExportSettings Default { get; } = new();
    }

    /// <summary>
    /// 一张图纸（一层）的上下文：缩尺来自文件头，属于图纸本身；加上解析设定。
    /// 不可变，由解析器在读完文件头后创建，传给该图纸内的所有图形对象（梁、孔、柱、连接件…）。
    /// 从数据库重建画布时，用保存的缩尺新建一个。旧版这些值是进程级静态变量 JwFileConsts.JwScale 等。
    /// </summary>
    public sealed class JwDrawing
    {
        public JwDrawing(double scale, ParseSettings settings = null, ExportSettings export = null)
        {
            if (!(scale > 0)) throw new ArgumentOutOfRangeException(nameof(scale), scale, "縮尺が不正です。");
            Scale = scale;
            Settings = settings ?? ParseSettings.Default;
            Export = export ?? ExportSettings.Default;
            Precision = (int)Math.Log(scale, 10);
        }

        /// <summary>图纸缩尺（1/Scale）。旧版 JwFileConsts.JwScale。</summary>
        public double Scale { get; }

        /// <summary>按缩尺保留的小数位数。旧版 JwFileConsts.JiangjingduInt。</summary>
        public int Precision { get; }

        /// <summary>
        /// 梁の幅・高さを丸める桁数（Precision - 2、Math.Round が受け付ける 0～15 に収める）。
        /// 縮尺が 1/100 より大きい図面（1/50 など）では負になり「梁線の変換」で例外になっていた。旧版 JwFileConsts.SizeRoundDigits。
        /// </summary>
        public int SizeRoundDigits => Math.Clamp(Precision - 2, 0, 15);

        public ParseSettings Settings { get; }

        /// <summary>出力の設定（孔径・CSV 調整）。</summary>
        public ExportSettings Export { get; }

        /// <summary>
        /// 图纸内对象之间的通知（例如梁识别出连接件时通知解析器）。旧版是进程级单例 GlobalEvent，
        /// 所有解析共享且订阅从不取消；现在每张图纸一个，只在本图纸内流动。
        /// </summary>
        public GlobalEvent Events { get; } = new GlobalEvent();
    }

    /// <summary>解析日志（旧版 JwLogging.AppLog 的实例版，模板语法相同）。</summary>
    public sealed class ParseLog
    {
        private readonly Microsoft.Extensions.Logging.ILogger _logger;

        public ParseLog(Microsoft.Extensions.Logging.ILogger logger) =>
            _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

#pragma warning disable CA2254 // 模板来自旧代码，保持原样
        public void Debug(string template, params object[] args) => Microsoft.Extensions.Logging.LoggerExtensions.LogDebug(_logger, template, args);
        public void Info(string template, params object[] args) => Microsoft.Extensions.Logging.LoggerExtensions.LogInformation(_logger, template, args);
        public void Warn(string template, params object[] args) => Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(_logger, template, args);
        public void Warn(Exception ex, string template, params object[] args) => Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(_logger, ex, template, args);
        public void Error(string template, params object[] args) => Microsoft.Extensions.Logging.LoggerExtensions.LogError(_logger, template, args);
        public void Error(Exception ex, string template, params object[] args) => Microsoft.Extensions.Logging.LoggerExtensions.LogError(_logger, ex, template, args);
#pragma warning restore CA2254
    }
}
