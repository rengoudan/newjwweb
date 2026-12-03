namespace Jw.Domain.Projects;

/// <summary>
/// 画法の記憶：解析結果を保存した図面の「画法の指紋」と、そのとき使った解析設定（色と描き方）。
/// 次に似た図面を開いたとき、その設定を開始の基準にする（旧版 jwtest の style-profiles.json を DB に移したもの）。
/// Fingerprint は色ごとの指紋ベクトルの JSON。色は lc 番号（-1 ＝ 未設定）、描き方は PillarDrawingMethod / LianjieParsingMethod の値。
/// </summary>
public class DrawingStyle
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>顧客（無ければ null）。同じ顧客の画法を優先する。</summary>
    public Guid? CustomerId { get; set; }
    /// <summary>この画法を覚えた図面のファイル名（表示用）。</summary>
    public string Source { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime LastUsed { get; set; } = DateTime.UtcNow;
    /// <summary>同じ画法の図面で保存された回数。</summary>
    public int Uses { get; set; } = 1;
    public string Fingerprint { get; set; } = "[]";

    public int BeamColor { get; set; } = -1;
    public int PillarColor { get; set; } = -1;
    public int PillarMethod { get; set; }
    public int CuttingColor { get; set; } = -1;
    public int CuttingMethod { get; set; }
    public int DownPillarColor { get; set; } = -1;
    public int LianjieColor { get; set; } = -1;
    public int LianjieMethod { get; set; }
}
