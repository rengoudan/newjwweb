namespace JwCore
{
    /// <summary>
    /// 2026年12月10日 土台梁符号。
    /// 工事の図面は「土台」（先に設計・1 つだけ・人手で処理）と「建方」（土台の後）に分かれ、本ソフトは建方の図面だけを取り込む。
    /// 土台で使った梁符号を工事ごとに登録しておき、建方の梁符号を作るときに重ならないように顺延（後ろの文字へずらす）する。
    /// 同じ基準（例：B12）の符号は尾字母が最大の 1 つだけを保存する（BeamCodeParts.Normalize 参照）。
    /// </summary>
    public class JwDodaiBeamCodeData : BaseGuidEntityData
    {
        public long JwProjectMainDataId { get; set; }

        public virtual JwProjectMainData JwProjectMainData { get; set; } = null!;

        /// <summary>土台梁符号（半角・大文字に正規化済み）</summary>
        public string BeamCode { get; set; } = string.Empty;

        /// <summary>表示順</summary>
        public int SortNo { get; set; }

        public string? Remark { get; set; }
    }
}
