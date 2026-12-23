using System.Text;
using System.Text.RegularExpressions;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年12月10日 梁符号の分解・土台梁符号による顺延・最終梁符号の付け方（解析時と「梁番号の一括付け直し」で共用）。
    ///
    /// 梁符号 = 基準 + 尾字母。基準 = 端部記号（B/G/J/BG/BJ/GJ/JJ…）+ 数字（+ "+余り"）。
    ///   B12A → 基準 B12・尾字母 A、B12+150 → 基準 B12+150・尾字母なし、B12+150A → 基準 B12+150・尾字母 A。
    /// 尾字母の並びは JwExtend.Letters（I・O を除く A..Z、Z の次は AA）。尾字母なしが最小（順位 0）、A = 1、B = 2 …。
    ///
    /// 土台梁符号：同じ基準は尾字母が最大の 1 つだけを持つ（＝その文字まで全部土台で使用済み）。
    /// 顺延：芯長から計算した初期梁符号の基準が土台にあれば、初期梁符号を「基準 + 土台の最大尾字母の次」にする。
    /// 最終梁符号：
    ///   ・顺延していない：従来どおり（1 本はそのまま、同形状のみは末尾 A を外す、形状が複数なら A,B,C…／"+" 付きは なし,A,B…）
    ///   ・顺延した：1 本・同形状のみは顺延後の符号のまま（A を外さない）、形状が複数なら顺延後の尾字母から順に（B12B → B12B,B12C,B12D）
    /// </summary>
    public static class BeamCodeRules
    {
        private static readonly Regex CodePattern = new(@"^([A-Z]+\d+(?:\+\d+)?)([A-Z]*)$", RegexOptions.Compiled);

        /// <summary>入力の正規化：全角→半角、大文字、空白除去。</summary>
        public static string Normalize(string? code)
        {
            if (string.IsNullOrWhiteSpace(code)) return "";
            var s = code.Normalize(NormalizationForm.FormKC).ToUpperInvariant();
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
                if (!char.IsWhiteSpace(c)) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>基準と尾字母に分ける。形式に合わない（I・O を含む尾字母も）なら false。</summary>
        public static bool TrySplit(string? code, out string baseCode, out string letters)
        {
            baseCode = ""; letters = "";
            var m = CodePattern.Match(Normalize(code));
            if (!m.Success) return false;
            if (m.Groups[2].Value.Any(c => Array.IndexOf(JwExtend.Letters, c) < 0)) return false;
            baseCode = m.Groups[1].Value;
            letters = m.Groups[2].Value;
            return true;
        }

        /// <summary>尾字母の順位：なし = 0、A = 1 … Z = 24、AA = 25 …（JwExtend.GetSuffix(i) の順位は i + 1）。</summary>
        public static int LetterRank(string letters)
        {
            int n = JwExtend.Letters.Length, rank = 0;
            foreach (var c in letters)
                rank = rank * n + Array.IndexOf(JwExtend.Letters, c) + 1;
            return rank;
        }

        /// <summary>順位 → 尾字母（0 = なし）。</summary>
        public static string LettersOf(int rank) => rank <= 0 ? "" : JwExtend.GetSuffix(rank - 1);

        /// <summary>
        /// 土台梁符号 → 基準ごとの最大尾字母順位。形式に合わないものは無視する。
        /// </summary>
        public static Dictionary<string, int> BuildReserved(IEnumerable<string>? dodaiCodes)
        {
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            if (dodaiCodes == null) return map;
            foreach (var code in dodaiCodes)
            {
                if (!TrySplit(code, out var b, out var l)) continue;
                int r = LetterRank(l);
                if (!map.TryGetValue(b, out var cur) || r > cur) map[b] = r;
            }
            return map;
        }

        /// <summary>
        /// 土台梁符号の整理：同じ基準は尾字母が最大の 1 つだけ残す。
        /// 戻り値：残す符号（入力順）、まとめられて外れた符号（基準ごと：外れた符号 → 残した符号）、形式に合わない符号。
        /// </summary>
        public static (List<string> Kept, List<(string Removed, string KeptAs)> Merged, List<string> Invalid) Consolidate(IEnumerable<string> codes)
        {
            var normalized = codes.Select(Normalize).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            var invalid = new List<string>();
            var best = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var c in normalized)
            {
                if (!TrySplit(c, out var b, out var l)) { invalid.Add(c); continue; }
                if (!best.TryGetValue(b, out var cur) || LetterRank(l) > LetterRank(Letters(cur))) best[b] = c;
            }
            var kept = new List<string>();
            var merged = new List<(string, string)>();
            foreach (var c in normalized)
            {
                if (!TrySplit(c, out var b, out _)) continue;
                if (best[b] == c) kept.Add(c);
                else merged.Add((c, best[b]));
            }
            return (kept, merged, invalid);

            static string Letters(string code) => TrySplit(code, out _, out var l) ? l : "";
        }

        /// <summary>
        /// 顺延：初期梁符号の基準が土台にあれば「基準 + 土台の最大尾字母の次」を返す（shifted = true）。無ければそのまま。
        /// </summary>
        public static string Shift(string initialCode, IReadOnlyDictionary<string, int>? reserved, out bool shifted)
        {
            shifted = false;
            if (reserved == null || reserved.Count == 0) return initialCode;
            if (!TrySplit(initialCode, out var b, out _)) return initialCode;
            if (!reserved.TryGetValue(b, out var maxRank)) return initialCode;
            shifted = true;
            return b + LettersOf(maxRank + 1);
        }

        /// <summary>
        /// 最終梁符号を付ける。初期梁符号ごとにまとめ、形状（署名）ごとに分けて符号を決める。
        /// </summary>
        public static void Assign<T>(IEnumerable<T> beams,
            Func<T, string> initialCode, Func<T, bool> isShifted, Func<T, string> signature, Action<T, string> setCode)
        {
            foreach (var group in beams.GroupBy(initialCode).ToList())
            {
                var list = group.ToList();
                string key = group.Key ?? "";
                if (list.Count == 1)
                {
                    setCode(list[0], key);
                    continue;
                }

                var bySignature = list.GroupBy(signature).ToList();
                bool shifted = list.Any(isShifted);

                if (shifted)
                {
                    // 顺延した符号は末尾 A を外さない。形状が複数なら顺延後の尾字母から順に。
                    if (bySignature.Count == 1 || !TrySplit(key, out var b, out var l))
                    {
                        foreach (var x in list) setCode(x, key);
                        continue;
                    }
                    int start = LetterRank(l);
                    for (int i = 0; i < bySignature.Count; i++)
                        foreach (var x in bySignature[i]) setCode(x, b + LettersOf(start + i));
                    continue;
                }

                // 従来どおり
                string baseCode = key.EndsWith("A") ? key[..^1] : key;
                if (bySignature.Count == 1)
                {
                    foreach (var x in list) setCode(x, baseCode);
                    continue;
                }
                bool hasRest = baseCode.Contains('+');
                for (int i = 0; i < bySignature.Count; i++)
                {
                    string code = baseCode + (hasRest ? JwExtend.GetSuffixK(i) : JwExtend.GetSuffix(i));
                    foreach (var x in bySignature[i]) setCode(x, code);
                }
            }
        }
    }
}
