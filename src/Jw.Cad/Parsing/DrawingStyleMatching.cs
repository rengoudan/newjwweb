using JwShapeCommon.ColorInference;

namespace Jw.Cad.Parsing;

/// <summary>画法の記憶 1 件（DB から読んだもの。指紋と、その図面で保存された解析設定）。</summary>
public sealed record StyleCandidate(Guid Id, Guid? CustomerId, string Source, DateTime LastUsed, double[] Fingerprint, TrialSettings Settings);

/// <summary>画法の記憶が見つかったときの結果（類似度つき）。</summary>
public sealed record StyleMatch(StyleCandidate Candidate, double Similarity);

/// <summary>
/// 画法の記憶の判定（旧版 jwtest の StyleProfileStore の規則を移植）。
///   ・開始の基準：指紋の類似度が MatchThreshold 以上の画法のうち最も似たもの（同じ顧客は SameCustomerBonus を足して比べる）
///   ・保存：同じ顧客で SameStyleThreshold 以上に似た画法があれば設定を更新、無ければ追加（上限 MaxProfiles）
/// </summary>
public static class DrawingStyleMatching
{
    /// <summary>これ以上似ていれば同じ画法とみなして、その設定を開始の基準にする（旧版の調整値）。</summary>
    public const double MatchThreshold = 0.94;
    /// <summary>保存のとき、これ以上似ている同じ顧客の画法があれば新しく足さずに更新する。</summary>
    public const double SameStyleThreshold = 0.985;
    /// <summary>同じ顧客の画法に足す類似度（顧客が同じなら少し優先）。</summary>
    public const double SameCustomerBonus = 0.01;
    /// <summary>覚える画法の上限（最後に使った日時が古いものから捨てる）。</summary>
    public const int MaxProfiles = 300;

    public static StyleMatch? FindBest(IReadOnlyList<StyleCandidate> styles, double[] fingerprint, Guid? customerId)
    {
        var best = styles
            .Select(p => (p, sim: DrawingFingerprint.Similarity(p.Fingerprint, fingerprint)))
            .Select(x => (x.p, x.sim, rank: x.sim + (customerId is { } c && x.p.CustomerId == c ? SameCustomerBonus : 0)))
            .OrderByDescending(x => x.rank).ThenByDescending(x => x.p.LastUsed).FirstOrDefault();
        if (best.p is null || best.sim < MatchThreshold) return null;
        return new StyleMatch(best.p, best.sim);
    }

    /// <summary>保存先：同じ顧客でほぼ同じ指紋の画法（無ければ null）。</summary>
    public static StyleCandidate? FindSame(IReadOnlyList<StyleCandidate> styles, double[] fingerprint, Guid? customerId) =>
        styles
            .Where(p => p.CustomerId == customerId)
            .Select(p => (p, sim: DrawingFingerprint.Similarity(p.Fingerprint, fingerprint)))
            .Where(x => x.sim >= SameStyleThreshold)
            .OrderByDescending(x => x.sim).Select(x => x.p).FirstOrDefault();
}
