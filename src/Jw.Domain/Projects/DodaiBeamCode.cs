namespace Jw.Domain.Projects;

/// <summary>
/// 工事の土台梁符号（旧版 JwDodaiBeamCodeData）。土台の図面は人手で処理するため、使った梁符号をここに登録し、
/// 建方図面の解析で付ける梁符号が重ならないようにする。同じ基準は尾字母が最大の 1 つだけを持つ。
/// 保存は工事ごとの全件入れ替えなので、変更は操作としてまとめて監査に記録する。
/// </summary>
public class DodaiBeamCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string BeamCode { get; set; } = "";
    /// <summary>入力した順。</summary>
    public int SortNo { get; set; }
}
