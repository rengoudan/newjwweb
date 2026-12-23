using JwCore;

namespace JwShapeCommon
{
    /// <summary>穴の由来ごとの、上・中・下の穴の有無。</summary>
    public sealed record HoleFlagRule(bool Minimal, HoleCreateFrom From, bool Top, bool Center, bool Bottom);

    /// <summary>勝方・敗方の梁の幅の組み合わせごとの値（mm）。</summary>
    public sealed record WidthPairValues(double Winner100Loser100, double Winner100Loser200, double Winner200Loser100, double Winner200Loser200)
    {
        public double Get(BeamWidthType? winner, BeamWidthType? loser) => (winner == BeamWidthType.W200, loser == BeamWidthType.W200) switch
        {
            (false, false) => Winner100Loser100,
            (false, true) => Winner100Loser200,
            (true, false) => Winner200Loser100,
            _ => Winner200Loser200,
        };
    }

    /// <summary>
    /// 穴あけ・連結・幅判定の共通規則（不変）。旧版の「穴の設定」「連結の設定」（appconfig.json の HoleRules / LianjieOffsets）と
    /// 静的変数 JwFileConsts / HoleFlagRules にあたる。既定値は旧版と同じ。
    /// システム設定に保存し、図面の導入時に使った値を階にも保存する（後で設定を変えても導入済みの階の出力は変わらない）。
    /// </summary>
    public sealed record ParseRules
    {
        public static ParseRules Default { get; } = new();

        /// <summary>幅が 100 / 200 のどちらでもない矩形（隣り合う梁の線で囲まれた矩形など）を梁から除外する。</summary>
        public bool ExcludeUnknownWidthBeams { get; init; } = true;

        /// <summary>
        /// G 端上下（フランジ）の追加孔列と K 柱・下階柱のフランジ孔列の最小中心距離（mm）。
        /// これ未満なら G 端の追加孔列を削除し（柱の穴を優先）、その梁を「要確認」とする。0 = 削除しない。
        /// </summary>
        public double GExtraPillarMinGap { get; init; } = 45;

        /// <summary>連結（BR8）取付点：勝方の中心線 → 取付点（勝方の幅方向、mm）。</summary>
        public WidthPairValues LianjieSide { get; init; } = new(28, 28, 78, 78);

        /// <summary>連結（BR8）取付点：敗方の孔組中心（G 孔）→ 連結孔・取付点（勝方の長さ方向、mm）。</summary>
        public WidthPairValues LianjieAlong { get; init; } = new(84, 134, 84, 134);

        public double LianjieSideMm(BeamWidthType? winner, BeamWidthType? loser) => LianjieSide.Get(winner, loser);
        public double LianjieAlongMm(BeamWidthType? winner, BeamWidthType? loser) => LianjieAlong.Get(winner, loser);

        /// <summary>
        /// 同じ位置の両側に敗方があり幅が 100 と 200 のとき、連結孔は敗方 200 の LianjieAlong を優先する。
        /// 100 側にしか連結がない場合の扱い：true = 敗方 200 の値、false = 敗方 100 の値。
        /// </summary>
        public bool LianjieOpposite200Always { get; init; } = true;

        /// <summary>両側の敗方を「同じ位置」とみなす中心線の差（mm、この値未満）。0 = 同じ位置とみなさない。</summary>
        public double LianjieSamePositionTolerance { get; init; } = 10;

        /// <summary>敗方の G 端が 200×200 の勝方に接するとき、梁符号用の芯長から差し引く量（mm）。片端だけ該当。</summary>
        public double Winner200CodeDeductionOneEnd { get; init; } = 50;
        /// <summary>同上、両端とも該当。</summary>
        public double Winner200CodeDeductionBothEnds { get; init; } = 100;

        /// <summary>穴の有無の規則のうち、既定値から変更したもの。</summary>
        public IReadOnlyList<HoleFlagRule> HoleFlagOverrides { get; init; } = [];

        /// <summary>由来 → 上（HasTop）・中（HasCenter）・下（HasBottom）。変更が無ければ既定値。</summary>
        public (bool top, bool center, bool bottom) HoleFlags(bool minimal, HoleCreateFrom from)
        {
            var o = HoleFlagOverrides.FirstOrDefault(r => r.Minimal == minimal && r.From == from);
            return o is null ? DefaultHoleFlags(minimal, from) : (o.Top, o.Center, o.Bottom);
        }

        /// <summary>設定できる由来。これ以外は穴を開けない。</summary>
        public static IReadOnlyList<HoleCreateFrom> ConfigurableHoleSources { get; } =
            [HoleCreateFrom.Pillar, HoleCreateFrom.DownPillar, HoleCreateFrom.JieChu, HoleCreateFrom.JieChuG, HoleCreateFrom.FengeJ, HoleCreateFrom.AddedHole, HoleCreateFrom.Lianjie];

        public static (bool top, bool center, bool bottom) DefaultHoleFlags(bool minimal, HoleCreateFrom from) => from switch
        {
            HoleCreateFrom.Pillar => (true, true, false),
            HoleCreateFrom.DownPillar => (false, true, true),
            HoleCreateFrom.JieChu => minimal ? (false, true, false) : (true, true, true),
            HoleCreateFrom.JieChuG => (false, true, false),
            HoleCreateFrom.FengeJ => (false, true, false),
            HoleCreateFrom.AddedHole => (true, false, false),
            _ => (false, false, false),
        };
    }
}
