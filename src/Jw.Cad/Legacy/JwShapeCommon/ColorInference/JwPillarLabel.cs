using System.Text.RegularExpressions;

namespace JwShapeCommon.ColorInference;

/// <summary>柱符号の文字判定（旧版 JwFileHandle.IsPillarLabel と同じ規則）。</summary>
public static class JwPillarLabel
{
    private static readonly Regex PillarLabelPattern =
        new(@"^C\d+[A-Z]?(-\d+(\.\d+)?([X*]\d+(\.\d+)?)?)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>文字内容是否为柱符号（C1、C3-280 等）</summary>
    public static bool IsPillarLabel(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (char ch in text.Trim())
        {
            char c = ch;
            if (c >= '！' && c <= '～') c = (char)(c - 0xFEE0);              // 全角英数记号 → 半角
            else if ("－‐‑–—―ーｰ−".IndexOf(c) >= 0) c = '-';               // 各种横线 → '-'
            else if (c == '×') c = 'X';
            if (char.IsWhiteSpace(c)) continue;
            sb.Append(c);
        }
        return PillarLabelPattern.IsMatch(sb.ToString());
    }
}
