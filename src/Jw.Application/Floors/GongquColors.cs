using JwCore;

namespace Jw.Application.Floors;

/// <summary>
/// 工区の色（旧版 JwShapeHelper.GongquPalette と同じ配色。工区の頭文字 A～Z に 1 色ずつ）。
/// 梁の色の決め方は旧版 JwBeam.GetBeamColor と同じ：CSV 対象外は灰色、工区未設定は白、それ以外は工区の色。
/// </summary>
public static class GongquColors
{
    /// <summary>工区未設定（白）。</summary>
    public const string Unset = "#ffffff";
    /// <summary>CSV 出力の対象外（灰色）。</summary>
    public const string CsvOff = "#9ca3af";

    private static readonly string[] Palette =
    {
        "#e6194b", // A 赤
        "#0082ff", // B 青
        "#ffe119", // C 黄
        "#3cb44b", // D 緑
        "#f58230", // E 橙
        "#aa5aff", // F 紫
        "#46f0f0", // G シアン
        "#f032e6", // H マゼンタ
        "#bef03c", // I ライム
        "#faa0be", // J ピンク
        "#00a08c", // K ティール
        "#c8aaff", // L ラベンダー
        "#aa6e28", // M 茶
        "#ffeba0", // N ベージュ
        "#aa1e3c", // O えんじ
        "#82ffbe", // P ミント
        "#969600", // Q オリーブ
        "#ffc896", // R アプリコット
        "#5a78ff", // S 藤青
        "#ff6e00", // T 濃い橙
        "#00ff78", // U 若緑
        "#c80078", // V ラズベリー
        "#8cc8ff", // W 水色
        "#d2b43c", // X 金
        "#ff8cdc", // Y 薄いマゼンタ
        "#64c864", // Z 苔緑
    };

    /// <summary>梁の表示色（旧版 JwBeam.GetBeamColor）。</summary>
    public static string TintOf(JwBeamData beam)
    {
        if (!beam.HasCsv) return CsvOff;
        return string.IsNullOrEmpty(beam.GongQu) ? Unset : Of(beam.GongQu);
    }

    /// <summary>工区名の色（頭文字で決まる）。A～Z は固定の配色、それ以外は旧版 GetHighContrastColor（黄金角の色相）。</summary>
    public static string Of(string gongqu)
    {
        var index = char.ToUpperInvariant(gongqu[0]) - 'A';
        return index is >= 0 and < 26 ? Palette[index] : HighContrast(index);
    }

    /// <summary>旧版 JwShapeHelper.GetHighContrastColor：黄金角（137.508°）で色相を回し、彩度 0.85・明度 0.55 で作る。</summary>
    private static string HighContrast(int index)
    {
        var hue = (index * 137.508) % 360.0;
        const double s = 0.85, l = 0.55;
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs((hue / 60) % 2 - 1));
        var m = l - c / 2;
        double r = 0, g = 0, b = 0;
        if (hue < 60) { r = c; g = x; }
        else if (hue < 120) { r = x; g = c; }
        else if (hue < 180) { g = c; b = x; }
        else if (hue < 240) { g = x; b = c; }
        else if (hue < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return $"#{Channel(r + m):x2}{Channel(g + m):x2}{Channel(b + m):x2}";
    }

    private static int Channel(double v) => Math.Clamp((int)(v * 255), 0, 255);
}
