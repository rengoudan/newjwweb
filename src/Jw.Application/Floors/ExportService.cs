using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Jw.Application.Abstractions;
using Jw.Application.Auditing;
using Jw.Application.Budgets;
using Jw.Application.Common;
using Jw.Cad.Export;
using Jw.Cad.Parsing;
using Jw.Domain.Auditing;
using Jw.Domain.Authorization;
using Jw.Domain.Common;
using Jw.Domain.Projects;
using JwCore;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Floors;

public sealed class ExportSettingsInput
{
    [Range(0.1, 100, ErrorMessage = "孔径は 0.1～100 mm で入力してください。")]
    public double HoleDiameter { get; set; } = 17.5;

    [Range(-100, 100, ErrorMessage = "-100～100 mm で入力してください。")]
    public double CsvYAdjust { get; set; }

    /// <summary>梁製造 CSV の穴位置（先端からの距離）に小数を許可する。オフなら整数に四捨五入する。</summary>
    public bool CsvAllowDecimal { get; set; } = true;
}

/// <summary>複数の階の梁製造 CSV の出し方。</summary>
public enum CsvBatchMode
{
    /// <summary>階ごとに別ファイル（連番は階ごとに 0001 から）。</summary>
    PerFloor,
    /// <summary>階ごとに別ファイルで、連番を前の階のファイルから続ける。</summary>
    PerFloorContinue,
    /// <summary>1 つのファイルにまとめる（連番は階をまたいで続く）。</summary>
    Single,
}

/// <summary>工事の一括出力の指定（旧版 BatchExportForm）。FloorIds の順に出力する（CSV の連番もこの順）。</summary>
public sealed record ProjectExportRequest(IReadOnlyList<FloorExportKind> Kinds, IReadOnlyList<Guid> FloorIds, CsvBatchMode CsvMode = CsvBatchMode.PerFloor);

/// <summary>一括出力の結果。Log＝階・種類ごとの 1 行。File＝出力できたものが無ければ null。</summary>
public sealed record ProjectExportResult(ExportedFile? File, int Succeeded, int Skipped, int Failed, IReadOnlyList<string> Log);

/// <summary>
/// 出力（JW 図面・梁製造 CSV）。旧版は工事一覧の右クリックメニューから階ごとに出力していた。
/// 新版は階のデータと「その階を取り込んだときの解析設定」から作り、ブラウザにダウンロードさせる。
/// </summary>
public sealed class ExportService(IAppDbContextFactory dbFactory, ICurrentUser currentUser, IAuditLogger audit)
{
    private const string Zip = "application/zip";

    public static string KindName(FloorExportKind kind) => kind switch
    {
        FloorExportKind.BeamJw => "梁JW出力",
        FloorExportKind.TopPlan => "番付図上JW出力",
        FloorExportKind.BottomPlan => "番付図下JW出力",
        FloorExportKind.BracePlan => "ブレース施工図",
        FloorExportKind.KanamonoPlan => "金物伏図",
        _ => "梁製造CSV",
    };

    // ---------------- 出力設定 ----------------

    public async Task<ExportSettingsInput> GetSettingsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateAsync(ct);
        var s = await LoadSettingsAsync(db, ct);
        return new ExportSettingsInput { HoleDiameter = s.HoleDiameter, CsvYAdjust = s.CsvYAdjust, CsvAllowDecimal = s.CsvAllowDecimal };
    }

    public async Task SaveSettingsAsync(ExportSettingsInput input, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Admin.Settings);
        await using var db = await dbFactory.CreateAsync(ct);
        await UpsertAsync(db, SystemSetting.Keys.HoleDiameter, Text(input.HoleDiameter), ct);
        await UpsertAsync(db, SystemSetting.Keys.CsvYAdjust, Text(input.CsvYAdjust), ct);
        await UpsertAsync(db, SystemSetting.Keys.CsvAllowDecimal, input.CsvAllowDecimal ? "true" : "false", ct);
        await db.SaveChangesAsync(ct);
    }

    private static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    internal static async Task UpsertAsync(IAppDbContext db, string key, string text, CancellationToken ct)
    {
        var s = await db.SystemSettings.FirstOrDefaultAsync(x => x.Key == key, ct);
        if (s is null) db.SystemSettings.Add(new SystemSetting { Key = key, Value = text });
        else if (s.Value != text) s.Value = text;
    }

    /// <summary>未設定のときは旧版の実際の設定値（孔径 17.5、調整 0）。</summary>
    internal static async Task<ExportSettings> LoadSettingsAsync(IAppDbContext db, CancellationToken ct)
    {
        var map = await db.SystemSettings.AsNoTracking().Where(s => s.Key.StartsWith("Export."))
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        double Get(string k, double d) => map.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : d;
        return new ExportSettings
        {
            HoleDiameter = Get(SystemSetting.Keys.HoleDiameter, 17.5),
            CsvYAdjust = Get(SystemSetting.Keys.CsvYAdjust, 0),
            CsvAllowDecimal = !map.TryGetValue(SystemSetting.Keys.CsvAllowDecimal, out var dec) || dec != "false",
            Winner200LianjieCsv = map.TryGetValue(SystemSetting.Keys.Winner200LianjieCsv, out var tail)
                ? JsonSerializer.Deserialize<LianjieCsvTail>(tail) ?? new() : new(),
        };
    }

    // ---------------- 出力 ----------------

    /// <summary>1 階の出力。ファイルが複数（梁 JW 図）のときは zip にまとめる。</summary>
    public async Task<ExportedFile> ExportFloorAsync(Guid floorId, FloorExportKind kind, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Export);
        await using var db = await dbFactory.CreateAsync(ct);
        var floor = await db.Floors.Include(f => f.Project).FirstOrDefaultAsync(f => f.Id == floorId, ct) ?? throw new NotFoundException("階");
        var settings = await LoadSettingsAsync(db, ct);
        var data = await LoadFloorDataAsync(db, floor, ct);

        IReadOnlyList<ExportFile> files;
        try { files = FloorExporter.Export(data, kind, settings, ParseSettingsOf(floor)); }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException) { throw new AppException(FloorExporter.ErrorText(data, ex)); }
        if (files.Count == 0) throw new AppException("出力する図面がありません。");

        if (kind == FloorExportKind.BeamCsv) floor.ExportCount++;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(new AuditEntry(AuditCategory.Action, "Export", $"{KindName(kind)}：{floor.Project.Name} {floor.Name}")
        {
            EntityType = nameof(Floor), EntityId = floor.Id.ToString(),
            Detail = new { Kind = kind.ToString(), Files = files.Select(f => f.FileName).ToList(), settings.HoleDiameter, settings.CsvYAdjust, settings.CsvAllowDecimal },
        }, ct);

        if (files.Count == 1)
        {
            var f = files[0];
            var type = f.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? "text/csv" : "application/octet-stream";
            return new ExportedFile(f.FileName, type, f.Content);
        }
        return new ExportedFile($"{floor.Project.Name}_{floor.Name}_{KindName(kind)}.zip", Zip,
            ZipOf(files.Select(f => ($"{floor.Name}/{f.FileName}", f.Content))));
    }

    /// <summary>
    /// 工事の一括出力（旧版 BatchExport）：選んだ階・種類を 1 つの zip にする。1 つの CSV だけなら、そのまま CSV で返す。
    /// 1 件の失敗で全体を止めず、階・種類ごとの結果を返す（zip にも「出力できなかった項目.txt」を入れる）。
    /// </summary>
    public async Task<ProjectExportResult> ExportProjectAsync(Guid projectId, ProjectExportRequest request, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Export);
        if (request.Kinds.Count == 0) throw new AppException("出力する種類を選んでください。");
        if (request.FloorIds.Count == 0) throw new AppException("出力する階を選んでください。");
        await using var db = await dbFactory.CreateAsync(ct);
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("工事");
        var ids = request.FloorIds.Distinct().ToList();
        var found = await db.Floors.Where(f => f.ProjectId == projectId && ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, ct);
        if (found.Count < ids.Count) throw new AppException("選んだ階が削除されています。画面を開き直してください。");
        var floors = ids.Select(id => found[id]).ToList();
        var settings = await LoadSettingsAsync(db, ct);

        // 階が 1 つなら「まとめる・続ける」は意味が無いので、通常の出力にする（旧版と同じ）
        var csvMode = floors.Count >= 2 ? request.CsvMode : CsvBatchMode.PerFloor;
        var kinds = request.Kinds.Distinct().Order().ToList();
        var entries = new List<(string Path, byte[] Content)>();
        var log = new List<string>();
        var problems = new List<string>();
        int ok = 0, skipped = 0, failed = 0;
        var csvNext = 1;
        var singleCsv = new System.Text.StringBuilder();
        var csvFloors = new List<Floor>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Skip(string what, string why) { skipped++; log.Add($"－ {what}：{why}"); problems.Add($"{what}：{why}"); }

        foreach (var floor in floors)
        {
            ct.ThrowIfCancellationRequested();
            var data = await LoadFloorDataAsync(db, floor, ct);
            var parse = ParseSettingsOf(floor);
            var folder = UniqueFolder(floor.Name, used);
            foreach (var kind in kinds)
            {
                var what = $"{floor.Name}　{KindName(kind)}";
                try
                {
                    if (kind == FloorExportKind.BracePlan && data.JwLianjieDatas.Count == 0) { Skip(what, "ブレースデータがありません"); continue; }
                    if (kind == FloorExportKind.BeamCsv)
                    {
                        if (data.JwBeamDatas.Count == 0) { Skip(what, "梁がありません"); continue; }
                        var single = csvMode == CsvBatchMode.Single;
                        var start = csvMode == CsvBatchMode.PerFloor ? 1 : csvNext;
                        // まとめるときのファイル頭は最初の 1 回だけ。連番は実際に出力した梁の分だけ進む
                        var text = FloorExporter.BeamCsvText(data, settings, parse, start, !single || singleCsv.Length == 0, out var next);
                        if (next == start) { Skip(what, "CSV の内容がありません"); continue; }
                        if (single) singleCsv.Append(text);
                        else entries.Add(($"{folder}/{SafeName(floor.Name)}-3015-2.csv", FloorExporter.CsvBytes(text)));
                        if (csvMode != CsvBatchMode.PerFloor) csvNext = next;
                        csvFloors.Add(floor);
                        ok++;
                        log.Add($"○ {what}　{start:D4}～{next - 1:D4}");
                        continue;
                    }
                    var files = FloorExporter.Export(data, kind, settings, parse);
                    if (files.Count == 0) { Skip(what, "出力する図面がありません"); continue; }
                    foreach (var f in files) entries.Add(($"{(kind == FloorExportKind.BeamJw ? folder + "/梁JW" : folder)}/{f.FileName}", f.Content));
                    ok++;
                    log.Add($"○ {what}");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed++;
                    var why = FloorExporter.ErrorText(data, ex);
                    log.Add($"✗ {what}：{why}");
                    problems.Add($"{what}：{why}");
                }
            }
        }
        if (singleCsv.Length > 0) entries.Insert(0, ($"{SafeName(project.Name)}-3015-2.csv", FloorExporter.CsvBytes(singleCsv.ToString())));
        if (entries.Count == 0) return new ProjectExportResult(null, ok, skipped, failed, log);

        foreach (var f in csvFloors) f.ExportCount++;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(new AuditEntry(AuditCategory.Action, "Export", $"一括出力：{project.Name}（{floors.Count} 階・{entries.Count} ファイル）")
        {
            EntityType = nameof(Project), EntityId = project.Id.ToString(),
            Detail = new { Floors = floors.Select(f => f.Name), Kinds = kinds.Select(KindName), CsvMode = csvMode.ToString(), Files = entries.Count, Problems = problems },
        }, ct);

        var csvOnly = kinds is [FloorExportKind.BeamCsv];
        if (csvOnly && entries.Count == 1)
            return new ProjectExportResult(new ExportedFile(Path.GetFileName(entries[0].Path), "text/csv", entries[0].Content), ok, skipped, failed, log);
        if (problems.Count > 0) entries.Add(("出力できなかった項目.txt", System.Text.Encoding.UTF8.GetBytes(string.Join("\r\n", problems))));
        return new ProjectExportResult(new ExportedFile($"{SafeName(project.Name)}_{(csvOnly ? "梁製造CSV" : "一括出力")}.zip", Zip, ZipOf(entries)), ok, skipped, failed, log);
    }

    internal static string SafeName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    /// <summary>zip の中の階のフォルダ名（使えない文字を置き換えた結果が重なったら番号を付ける）。</summary>
    private static string UniqueFolder(string floorName, HashSet<string> used)
    {
        var name = SafeName(floorName);
        for (var i = 2; !used.Add(name); i++) name = $"{SafeName(floorName)}({i})";
        return name;
    }

    /// <summary>DB の階データを旧版と同じ構造（JwProjectSubData と子コレクション）に組み立てる。</summary>
    internal static async Task<JwProjectSubData> LoadFloorDataAsync(IAppDbContext db, Floor f, CancellationToken ct)
    {
        var key = f.Id.ToString();
        var beams = await db.FloorBeams.AsNoTracking().Where(x => x.JwProjectSubDataId == key).InOrder().ToListAsync(ct);
        var beamIds = beams.Select(b => b.Id).ToList();
        var sub = new JwProjectSubData
        {
            Id = key, FloorName = f.Name, Biaochi = f.ScaleText, Scale = f.Scale, MarkBeam = f.MarkBeam,
            Location = new NetTopologySuite.Geometries.Point(f.LocationX, f.LocationY), Width = f.Width, Height = f.Height,
            DirectionType = (BeamDirectionType)f.DirectionType,
            BeamCount = f.BeamCount, HorizontalBeamsCount = f.HorizontalBeamsCount, VerticalBeamsCount = f.VerticalBeamsCount,
            PillarCount = f.PillarCount, KPillarCount = f.KPillarCount, SinglePillarCount = f.SinglePillarCount,
            BCount = f.BCount, BGCount = f.BGCount, ExportCount = f.ExportCount,
            KPillarType = (KPillarType)f.KPillarType, LianjieCompentType = (LianjieCompentType)f.BraceComponent, MinimalStrategy = f.MinimalStrategy,
        };
        return FloorDataBuilder.Build(sub, beams,
            await db.FloorHoles.AsNoTracking().Where(h => beamIds.Contains(h.JwBeamDataId)).InOrder().ToListAsync(ct),
            await db.FloorBeamVerticals.AsNoTracking().Where(v => beamIds.Contains(v.JwBeamDataId)).InOrder().ToListAsync(ct),
            await db.FloorPillars.AsNoTracking().Where(x => x.JwProjectSubDataId == key).InOrder().ToListAsync(ct),
            await db.FloorLinkParts.AsNoTracking().Where(x => x.JwProjectSubDataId == key).InOrder().ToListAsync(ct),
            await db.FloorLianjies.AsNoTracking().Where(x => x.JwProjectSubDataId == key).InOrder().ToListAsync(ct),
            await db.FloorDownPillars.AsNoTracking().Where(x => x.JwProjectSubDataId == key).InOrder().ToListAsync(ct),
            await db.FloorCuttings.AsNoTracking().Where(x => x.JwProjectSubDataId == key).InOrder().ToListAsync(ct),
            await db.FloorAddedHoleMarks.AsNoTracking().Where(x => x.JwProjectSubDataId == key).InOrder().ToListAsync(ct));
    }

    // ---------------- 3D 表示 ----------------

    /// <summary>梁 1 本の 3D 表示データ。旧版の梁画面の「3D」と同じく、その梁の加工 CSV から作る。</summary>
    public async Task<Beam3DModel> GetBeam3DAsync(Guid floorId, string beamId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var f = await db.Floors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == floorId, ct) ?? throw new NotFoundException("階");
        var code = await db.FloorBeams.AsNoTracking().Where(b => b.Id == beamId && b.JwProjectSubDataId == f.Id.ToString())
            .Select(b => b.BeamCode).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("梁");
        var settings = await LoadSettingsAsync(db, ct);
        var data = await LoadFloorDataAsync(db, f, ct);
        try
        {
            var csv = FloorExporter.BeamProcessCsv(data, beamId, settings, ParseSettingsOf(f));
            var model = Beam3DModel.FromCsv(code, csv, JwConstants.EllipseSpacing);
            if (model.Message is not null) return model;
            try
            {
                return model with { Fittings = Jw.Cad.Beam3D.BeamFittingBuilder.Build(data, beamId, model.H) };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return model with { FittingNote = "金物を表示できません: " + ex.Message }; // 梁と穴の表示は続ける
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 3D 表示の失敗で画面全体を止めない（旧版と同じ）
            return Beam3DModel.Error(code, "3D 表示に失敗しました: " + FloorExporter.ErrorText(data, ex));
        }
    }

    /// <summary>梁 1 本の JW 図・CSV を出す（旧版 NewJwBeamForm の出力ボタン）。</summary>
    public async Task<ExportedFile> ExportBeamAsync(Guid floorId, string beamId, BeamExportKind kind, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Export);
        await using var db = await dbFactory.CreateAsync(ct);
        var f = await db.Floors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == floorId, ct) ?? throw new NotFoundException("階");
        var settings = await LoadSettingsAsync(db, ct);
        var data = await LoadFloorDataAsync(db, f, ct);
        ExportFile? file;
        try
        {
            file = FloorExporter.ExportBeam(data, beamId, kind, settings, ParseSettingsOf(f));
        }
        catch (InvalidOperationException ex)
        {
            throw new AppException(ex.Message);
        }
        if (file is null) throw new NotFoundException("梁");
        var type = kind == BeamExportKind.Csv ? "text/csv" : "application/octet-stream";
        return new ExportedFile(file.FileName, type, file.Content);
    }

    /// <summary>
    /// 梁 1 本の単体図と情報（旧版 NewJwBeamForm「梁閲覧」）。図の作成に失敗したら例外にする（画面に出す）。
    /// </summary>
    public async Task<BeamPreviewDrawing?> GetBeamPreviewAsync(Guid floorId, string beamId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.View);
        await using var db = await dbFactory.CreateAsync(ct);
        var f = await db.Floors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == floorId, ct) ?? throw new NotFoundException("階");
        var settings = await LoadSettingsAsync(db, ct);
        var data = await LoadFloorDataAsync(db, f, ct);
        try
        {
            return BeamPreviewBuilder.Build(data, beamId, settings, ParseSettingsOf(f));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new AppException("梁の図の作成に失敗しました: " + FloorExporter.ErrorText(data, ex));
        }
    }

    /// <summary>その階を取り込んだときの解析設定（旧版は「最後に解析したときの設定」が残った静的変数を使っていた）。</summary>
    internal static ParseSettings? ParseSettingsOf(Floor f) =>
        string.IsNullOrEmpty(f.ParseOptionsJson) ? null : JsonSerializer.Deserialize<ParseOptions>(f.ParseOptionsJson)?.ToSettings();

    private static byte[] ZipOf(IEnumerable<(string Path, byte[] Content)> entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var e = zip.CreateEntry(path, CompressionLevel.Optimal);
                using var s = e.Open();
                s.Write(content);
            }
        }
        return ms.ToArray();
    }
}
