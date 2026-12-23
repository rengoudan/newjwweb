namespace Jw.Domain.Projects;

/// <summary>
/// 工事ごとの建物 3D の見せ方（旧版は各パソコンの appconfig.json）。表示だけの設定で、解析結果や出力には関係しない。
/// </summary>
public class ProjectView3D
{
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    /// <summary>階高 mm（梁天端～上の階の梁天端）。null＝既定。</summary>
    public double? FloorHeight { get; set; }
    /// <summary>手で並べ替えた階の順（下から、階 Id の JSON 配列）。null＝自動の順。</summary>
    public string? FloorOrderJson { get; set; }
    /// <summary>手で調整した位置（階 Id → [dx, dy] mm の JSON）。無い階は自動で合わせる。</summary>
    public string? OffsetsJson { get; set; }
    public DateTimeOffset ModifiedAt { get; set; }
    public string? ModifiedByName { get; set; }
}
