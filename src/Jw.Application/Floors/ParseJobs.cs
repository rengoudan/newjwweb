using Jw.Cad.Parsing;
using JwShapeCommon.ColorInference;

namespace Jw.Application.Floors;

public enum ParseJobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
}

/// <summary>
/// 図面解析ジョブ（メモリ上）。解析はバックグラウンドで実行し、結果はユーザーが「保存」か「破棄」を選ぶまで保持する
/// （旧版の「解析 → 内容確認 → 保存」と同じ流れ）。一定時間たつと自動的に破棄する。
/// </summary>
public sealed class ParseJob
{
    private readonly object _lock = new();
    private readonly List<ParseStepInfo> _steps = [];

    public required Guid Id { get; init; }
    public required Guid ProjectId { get; init; }
    public required string FloorName { get; init; }
    public required Guid FileId { get; init; }
    public required string FileName { get; init; }
    public required string FilePath { get; init; }
    public required ParseOptions Options { get; init; }
    public required Guid? OwnerUserId { get; init; }
    public required string? OwnerUserName { get; init; }
    public DateTime CreatedAt { get; } = DateTime.UtcNow;
    /// <summary>自動解析（色の推定・試行解析で解析設定を決めてから解析する）。</summary>
    public bool AutoParse { get; init; }
    /// <summary>自動解析で参照する画法の記憶と、顧客（保存時に画法を覚える先）。</summary>
    public IReadOnlyList<StyleCandidate> StyleCandidates { get; init; } = [];
    public Guid? CustomerId { get; init; }
    /// <summary>顧客の解析設定が登録済みか。未登録なら図面の推定だけから解析し、保存時に使った設定を顧客の解析設定として登録する。</summary>
    public bool HasCustomerSettings { get; init; } = true;

    /// <summary>自動解析の結果：画法の指紋・採用した設定・試行結果（保存時に画法の記憶へ覚える。試行していなければ null）。</summary>
    public double[]? Fingerprint { get; private set; }
    public TrialSettings? Chosen { get; private set; }
    public ParseTrials? Trials { get; private set; }

    public ParseJobStatus Status { get; private set; } = ParseJobStatus.Queued;
    public string? Error { get; private set; }
    public FloorParseResult? Result { get; private set; }
    /// <summary>自動解析で採用した解析設定の説明（自動解析でなければ null）。</summary>
    public string? AutoSummary { get; private set; }
    /// <summary>自動解析の注意（推定・試行の一部が使えなかったなど）。</summary>
    public bool AutoWarn { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    /// <summary>保存済み（同じ結果を二重に保存しない）。</summary>
    public bool Saved { get; private set; }

    /// <summary>状態が変わったとき（画面の更新用）。</summary>
    public event Action? Changed;

    public IReadOnlyList<ParseStepInfo> Steps
    {
        get { lock (_lock) return _steps.ToList(); }
    }

    public void MarkRunning() => Update(() => Status = ParseJobStatus.Running);

    public void ReportStep(ParseStepInfo step) => Update(() =>
    {
        var i = _steps.FindIndex(s => s.Index == step.Index);
        if (i >= 0) _steps[i] = step; else _steps.Add(step);
    });

    /// <summary>自動解析の過程（推定・試行の 1 行ずつ）。</summary>
    public IReadOnlyList<string> Log
    {
        get { lock (_lock) return _log.ToList(); }
    }
    private readonly List<string> _log = [];

    public void AddLog(string message) => Update(() => _log.Add(message));

    private readonly Dictionary<string, string> _roleStates = new();

    /// <summary>用途ごとの今の状態（推定・試行中・採用・なし）。未着手の用途は含まない。</summary>
    public IReadOnlyDictionary<string, string> RoleStates
    {
        get { lock (_lock) return new Dictionary<string, string>(_roleStates); }
    }

    /// <summary>今試している線色（試行中のみ。無ければ -1）。過程の表示で縮図を強調する色。</summary>
    public int LiveColor { get; private set; } = -1;

    /// <summary>自動解析の 1 件の進捗：過程の記録と、用途ごとの状態・今試している色を更新する。</summary>
    public void ReportAutoEvent(AutoParseEvent e) => Update(() =>
    {
        if (!string.IsNullOrEmpty(e.Message)) _log.Add(e.Message);
        if (e.Role is null) return;
        bool infer = e.Phase == AutoParsePhase.Infer;
        string Label() => e.Color < 0 ? "—" : $"lc{e.Color}" + (e.Method == null ? "" : e.Method == "Line" ? "/線" : "/ソリッド");
        switch (e.State)
        {
            case AutoParseState.Trying:
                _roleStates[e.Role] = "試行中 " + Label();
                LiveColor = e.Color;
                break;
            case AutoParseState.Adopted:
                _roleStates[e.Role] = (infer ? "推定 " : "採用 ") + Label();
                LiveColor = -1;
                break;
            case AutoParseState.NotFound:
                _roleStates[e.Role] = (infer ? "推定" : "採用") + "：なし";
                LiveColor = -1;
                break;
        }
    });

    public void SetAutoResult(string summary, bool warn, double[]? fingerprint = null, TrialSettings? chosen = null, ParseTrials? trials = null) => Update(() =>
    {
        AutoSummary = summary;
        AutoWarn = warn;
        Fingerprint = fingerprint;
        Chosen = chosen;
        Trials = trials;
    });

    public void Complete(FloorParseResult result) => Update(() =>
    {
        Result = result;
        Status = ParseJobStatus.Succeeded;
        CompletedAt = DateTime.UtcNow;
    });

    public void Fail(string error) => Update(() =>
    {
        Error = error;
        Status = ParseJobStatus.Failed;
        CompletedAt = DateTime.UtcNow;
    });

    public bool TryMarkSaved()
    {
        lock (_lock)
        {
            if (Saved || Status != ParseJobStatus.Succeeded) return false;
            Saved = true;
            return true;
        }
    }

    /// <summary>保存に失敗したときに「保存済み」を取り消す（やり直せるように）。</summary>
    public void UndoSaved()
    {
        lock (_lock) Saved = false;
    }

    private void Update(Action change)
    {
        lock (_lock) change();
        Changed?.Invoke();
    }
}

/// <summary>解析ジョブの受付と保持（実装は Infrastructure のバックグラウンドサービス）。</summary>
public interface IParseJobs
{
    void Enqueue(ParseJob job);
    ParseJob? Get(Guid jobId);
    void Remove(Guid jobId);
}
