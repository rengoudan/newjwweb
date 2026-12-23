using System.Text.Json;
using Jw.Application.Budgets;
using Jw.Application.Common;
using Jw.Application.Customers;
using Jw.Application.Floors;
using Jw.Application.Materials;
using Jw.Application.Projects;
using Jw.Application.Settings;
using Jw.Cad.Export;
using Jw.Cad.Parsing;
using Jw.Domain.Common;
using JwCore;
using JwShapeCommon;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jw.Tests;

/// <summary>旧版（WinForms）から同期した設定・土台梁符号・幅ごとの予算。</summary>
public class WinFormsSyncTests
{
    private static async Task<Guid> SeedProjectAsync(IServiceProvider sp, bool noDodai = true, int floors = 2)
    {
        var customer = await sp.GetRequiredService<CustomerService>().SaveAsync(new CustomerInput { CompanyName = "テスト建設" });
        await sp.GetRequiredService<CustomerParseSettingService>().SaveAsync(new ParseSettingInput
        {
            CustomerId = customer, BeamColor = 5, SplitColor = 10, PillarColor = 3, PillarPenStyle = 6, SplitPenStyle = 1,
            NearSplitMax = 5, BeamTextColor = 5, DownPillarColor = 3, BraceColor = 2, Gap200 = 7,
            PillarRecognition = ShapeRecognition.Shape, SplitRecognition = ShapeRecognition.Shape,
        });
        var project = await sp.GetRequiredService<ProjectService>().SaveAsync(new ProjectInput
        {
            Name = "A邸", SiteAddress = "東京", CustomerId = customer, FloorQuantity = floors,
        });
        if (noDodai) await sp.GetRequiredService<DodaiBeamCodeService>().SaveAsync(project, null, true);
        return project;
    }

    private static async Task<Guid> ImportAsync(IServiceProvider sp, Guid project, string file = "fuzu1.jww", string name = "1階")
    {
        var svc = sp.GetRequiredService<FloorImportService>();
        await using var stream = File.OpenRead(TestHost.TestData(file));
        var up = await svc.UploadAsync(stream, file);
        var jobId = await svc.StartAsync(new ImportInput { ProjectId = project, FileId = up.Id, FloorName = name });
        for (var i = 0; i < 600 && svc.GetJob(jobId).Status is ParseJobStatus.Queued or ParseJobStatus.Running; i++) await Task.Delay(100);
        return await svc.SaveAsync(jobId);
    }

    [Fact]
    public void Parse_options_with_rules_survive_json_and_old_json_gets_defaults()
    {
        var o = new ParseOptions
        {
            Gap200 = 8, DodaiBeamCodes = ["B12A"],
            Rules = new ParseRules
            {
                GExtraPillarMinGap = 30, LianjieSide = new(1, 2, 3, 4), LianjieOpposite200Always = false,
                HoleFlagOverrides = [new HoleFlagRule(true, HoleCreateFrom.Lianjie, true, false, true)],
            },
        };
        var back = JsonSerializer.Deserialize<ParseOptions>(JsonSerializer.Serialize(o))!;
        Assert.Equal(8, back.Gap200);
        Assert.Equal(["B12A"], back.DodaiBeamCodes);
        Assert.Equal(o.Rules.LianjieSide, back.Rules.LianjieSide);
        Assert.Equal(30, back.Rules.GExtraPillarMinGap);
        Assert.False(back.Rules.LianjieOpposite200Always);
        Assert.Equal((true, false, true), back.Rules.HoleFlags(true, HoleCreateFrom.Lianjie));

        // この同期より前に取り込んだ階の JSON（新しい項目が無い）
        var old = JsonSerializer.Deserialize<ParseOptions>("""{"BeamColor":5,"MinimalStrategy":true}""")!;
        Assert.Equal(5, old.Gap200);
        Assert.Equal(ParseRules.Default, old.Rules);
        Assert.Empty(old.DodaiBeamCodes);
    }

    [Fact]
    public async Task Hole_and_lianjie_rules_are_saved_and_kept_per_floor()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await SeedProjectAsync(sp);
        var before = await ImportAsync(sp, project, name: "1階");
        var exports = sp.GetRequiredService<ExportService>();
        var csvBefore = (await exports.ExportFloorAsync(before, FloorExportKind.BeamCsv)).Content;

        var svc = sp.GetRequiredService<ParseRuleService>();
        var holes = await svc.GetHoleRulesAsync();
        Assert.DoesNotContain(holes.Normal.Concat(holes.Minimal), r => r.IsChanged);
        foreach (var r in holes.Normal.Where(r => r.From == HoleCreateFrom.Pillar)) r.Top = false;
        holes.GExtraPillarMinGap = 0;
        await svc.SaveHoleRulesAsync(holes);
        var lianjie = await svc.GetLianjieRulesAsync();
        Assert.Equal((78, 134), (lianjie.W200L200Side, lianjie.W200L200Along));
        lianjie.W200L100Side = 80;
        await svc.SaveLianjieRulesAsync(lianjie);

        holes = await svc.GetHoleRulesAsync(); // 連結を保存しても穴の設定は消えない
        Assert.False(holes.Normal.Single(r => r.From == HoleCreateFrom.Pillar).Top);
        Assert.Equal(0, holes.GExtraPillarMinGap);
        Assert.Equal(80, (await svc.GetLianjieRulesAsync()).W200L100Side);

        // 取り込み済みの階は変わらず、新しく取り込んだ階から反映される
        Assert.Equal(csvBefore, (await exports.ExportFloorAsync(before, FloorExportKind.BeamCsv)).Content);
        var after = await ImportAsync(sp, project, name: "2階");
        await using var db = await host.RawDbAsync();
        var options = JsonSerializer.Deserialize<ParseOptions>((await db.Floors.SingleAsync(f => f.Id == after)).ParseOptionsJson!)!;
        Assert.Equal(7, options.Gap200);
        Assert.Equal(80, options.Rules.LianjieSide.Winner200Loser100);
        async Task<int> PillarTops(Guid floor)
        {
            var key = floor.ToString();
            return await db.FloorHoles.CountAsync(h => h.JwBeamData.JwProjectSubDataId == key && h.FirstCreateFrom == HoleCreateFrom.Pillar && h.HasTop);
        }
        Assert.True(await PillarTops(before) > await PillarTops(after));
    }

    [Fact]
    public async Task Invalid_rules_are_rejected()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var svc = scope.ServiceProvider.GetRequiredService<ParseRuleService>();
        async Task Rejects(Action<LianjieRulesInput> change)
        {
            var input = await svc.GetLianjieRulesAsync();
            change(input);
            await Assert.ThrowsAsync<AppException>(() => svc.SaveLianjieRulesAsync(input));
        }
        await Rejects(i => i.W100L100Side = 0);
        await Rejects(i => i.W100L100Along = double.NaN);
        await Rejects(i => i.CodeDeductionOneEnd = -1);
        await Rejects(i => { i.CsvManual = true; i.CsvHorizontalCount = 0; });
        var holes = await svc.GetHoleRulesAsync();
        holes.GExtraPillarMinGap = 201;
        await Assert.ThrowsAsync<AppException>(() => svc.SaveHoleRulesAsync(holes));

        var ok = await svc.GetLianjieRulesAsync();
        (ok.CsvManual, ok.CsvY, ok.CsvMark) = (true, -80, "M1");
        await svc.SaveLianjieRulesAsync(ok);
        Assert.Equal("-80.0,1,156.0,1,0.0,M1", (await svc.GetLianjieRulesAsync()).ToCsvTail().ToCsvTail());
    }

    [Fact]
    public async Task Dodai_codes_are_required_before_import_and_consolidated()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await SeedProjectAsync(sp, noDodai: false);
        var import = sp.GetRequiredService<FloorImportService>();
        var dodai = sp.GetRequiredService<DodaiBeamCodeService>();
        Assert.Contains("土台梁符号", (await import.PrepareAsync(project)).BlockedReason);

        await Assert.ThrowsAsync<AppException>(() => dodai.SaveAsync(project, "  ", false));
        await Assert.ThrowsAsync<AppException>(() => dodai.SaveAsync(project, "B12A 梁1", false));
        Assert.True((await dodai.SaveAsync(project, "b12a、Ｂ12Ｃ\nG5", false)).Changed);
        var s = await dodai.GetAsync(project);
        Assert.Equal(["B12C", "G5"], s.Codes);
        Assert.Null((await import.PrepareAsync(project)).BlockedReason);
        Assert.False((await dodai.SaveAsync(project, "G5 B12C", false)).Changed);

        // 入れ替え（残る符号と新しい符号が混ざる）→ 「なし」へ
        await dodai.SaveAsync(project, "B1\nG5", false);
        Assert.Equal(["B1", "G5"], (await dodai.GetAsync(project)).Codes);
        await dodai.SaveAsync(project, null, true);
        Assert.True((await dodai.GetAsync(project)) is { Codes.Count: 0, NoDodaiBeamCode: true });
    }

    [Fact]
    public async Task Renumbering_gives_the_same_codes_as_parsing_with_dodai_codes()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await SeedProjectAsync(sp);
        var floor = await ImportAsync(sp, project);
        var floors = sp.GetRequiredService<FloorService>();
        async Task<Dictionary<string, string>> Codes(Guid id) =>
            (await floors.GetWorkbenchAsync(id)).Beams.ToDictionary(b => $"{b.X:0.###},{b.Y:0.###},{b.Length:0.###}", b => b.BeamCode);
        var original = await Codes(floor);

        var dodai = sp.GetRequiredService<DodaiBeamCodeService>();
        Assert.Equal(0, await dodai.RenumberAsync(project)); // 何も変えなければ解析時の符号のまま

        // 図面に出てくる符号を土台で使ったことにする
        var used = original.Values.Distinct().Take(3).ToList();
        var saved = await dodai.SaveAsync(project, string.Join("\n", used), false);
        Assert.Equal((true, 1), (saved.Changed, saved.ParsedFloors));
        Assert.True(await dodai.RenumberAsync(project) > 0);
        var renumbered = await Codes(floor);
        Assert.DoesNotContain(renumbered.Values, c => used.Contains(c));

        // 土台梁符号を登録してから取り込んだ場合と同じ
        await floors.DeleteAsync(floor);
        Assert.Equal(renumbered, await Codes(await ImportAsync(sp, project, name: "やり直し")));

        // 元に戻せば元の符号に戻る
        await dodai.SaveAsync(project, null, true);
        await dodai.RenumberAsync(project);
        var again = (await floors.ListAsync(project)).Single();
        Assert.Equal(original, await Codes(again.Id));
    }

    [Fact]
    public async Task Budget_uses_a_beam_material_per_width()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var materials = sp.GetRequiredService<MaterialService>();
        var cat = await materials.SaveCategoryAsync(new CategoryInput { Name = "H形鋼", Kind = MaterialKind.Beam });
        var m100 = await materials.SaveMaterialAsync(new MaterialInput { CategoryId = cat, Name = "H100", GeneralTitle = "H-200x100", UnitName = "m", UnitPrice = 1000 });
        var m200 = await materials.SaveMaterialAsync(new MaterialInput
            { CategoryId = cat, Name = "H200", GeneralTitle = "H-200x200", UnitName = "m", UnitPrice = 2000, BeamWidth = BeamWidthClass.W200 });
        var project = await SeedProjectAsync(sp);
        var floor = await ImportAsync(sp, project);
        await using var db = await host.RawDbAsync();
        Assert.All(await db.FloorBeams.AsNoTracking().ToListAsync(), b => Assert.Equal(("", "H-200x100"), (b.BeamXHId, b.BeamXHName)));
        // 試験用の図面は幅 100 だけなので、2 本を幅 200 にする
        var ids = await db.FloorBeams.OrderBy(b => b.Id).Take(2).Select(b => b.Id).ToListAsync();
        await db.FloorBeams.Where(b => ids.Contains(b.Id)).ExecuteUpdateAsync(s => s.SetProperty(b => b.WidthType, BeamWidthType.W200));

        var budgets = sp.GetRequiredService<BudgetService>();
        var choices = await budgets.GetBeamMaterialChoicesAsync(project);
        Assert.Equal([(BeamWidthClass.W100, (Guid?)m100), (BeamWidthClass.W200, m200)], choices.Select(c => (c.Width, c.DefaultId)));
        Assert.Equal(2, choices[1].BeamCount);
        await Assert.ThrowsAsync<AppException>(() => budgets.GenerateAsync(project, new Dictionary<BeamWidthClass, Guid> { [BeamWidthClass.W200] = m100 }));

        var id = await budgets.GenerateAsync(project, choices.ToDictionary(c => c.Width, c => c.DefaultId!.Value));
        var lines = (await budgets.GetAsync(id)).Lines.Where(l => l.Kind == MaterialKind.Beam).ToDictionary(l => l.MaterialId!.Value, l => l.Quantity);
        Assert.Equal(Math.Round((decimal)choices[0].LengthMm / 1000, 3), Math.Round(lines[m100], 3));
        Assert.Equal(Math.Round((decimal)choices[1].LengthMm / 1000, 3), Math.Round(lines[m200], 3));
        Assert.Equal(2, await db.FloorBeams.AsNoTracking().CountAsync(b => b.BeamXHId == m200.ToString() && b.BeamXHName == "H-200x200"));

        // 予算で使っている材料は削除できない
        await Assert.ThrowsAsync<AppException>(() => materials.DeleteMaterialAsync(m200));
        await budgets.DeleteAsync(id);
        await materials.DeleteMaterialAsync(m200);
    }

    private static Dictionary<string, byte[]> Unzip(byte[] zip) =>
        new System.IO.Compression.ZipArchive(new MemoryStream(zip)).Entries.ToDictionary(e => e.FullName, e =>
        {
            using var ms = new MemoryStream();
            using var from = e.Open();
            from.CopyTo(ms);
            return ms.ToArray();
        });

    /// <summary>梁ブロックの頭「0001,H-,…」の連番。</summary>
    private static List<int> Sequence(byte[] csv) =>
        System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(csv), @"^(\d{4}),", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => int.Parse(m.Groups[1].Value)).ToList();

    [Fact]
    public async Task Csv_of_several_floors_can_be_numbered_on_or_merged_in_the_chosen_order()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await SeedProjectAsync(sp);
        var f1 = await ImportAsync(sp, project, "fuzu1.jww", "1階");
        var f2 = await ImportAsync(sp, project, "fuzu2.jww", "2階");
        var exports = sp.GetRequiredService<ExportService>();
        async Task<ExportedFile> Csv(CsvBatchMode mode, params Guid[] floors)
        {
            var r = await exports.ExportProjectAsync(project, new ProjectExportRequest([FloorExportKind.BeamCsv], floors, mode));
            Assert.Equal((floors.Length, 0, 0), (r.Succeeded, r.Skipped, r.Failed));
            return r.File!;
        }
        var one = (await exports.ExportFloorAsync(f1, FloorExportKind.BeamCsv)).Content;
        var two = (await exports.ExportFloorAsync(f2, FloorExportKind.BeamCsv)).Content;
        int n1 = Sequence(one).Count, n2 = Sequence(two).Count;
        Assert.True(n1 > 0 && n2 > 0);

        // 別ファイル：階ごとの出力と同じ内容
        var separate = Unzip((await Csv(CsvBatchMode.PerFloor, f1, f2)).Content);
        Assert.Equal(one, separate["1階/1階-3015-2.csv"]);
        Assert.Equal(two, separate["2階/2階-3015-2.csv"]);

        // 連番を続ける：選んだ順（2階 → 1階）
        var continued = Unzip((await Csv(CsvBatchMode.PerFloorContinue, f2, f1)).Content);
        Assert.Equal(two, continued["2階/2階-3015-2.csv"]);
        Assert.Equal(Enumerable.Range(n2 + 1, n1), Sequence(continued["1階/1階-3015-2.csv"]));

        // まとめる：1 ファイルで連番が通り、ファイル頭は 1 回だけ
        var single = await Csv(CsvBatchMode.Single, f1, f2);
        Assert.Equal("A邸-3015-2.csv", single.FileName);
        Assert.Equal(Enumerable.Range(1, n1 + n2), Sequence(single.Content));
        Assert.True(single.Content.AsSpan().StartsWith(one));

        // 1 階だけなら通常の CSV
        var alone = await Csv(CsvBatchMode.Single, f2);
        Assert.Equal(("2階-3015-2.csv", two.Length), (alone.FileName, alone.Content.Length));
    }

    [Fact]
    public async Task Batch_export_reports_what_could_not_be_exported()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await SeedProjectAsync(sp);
        var f1 = await ImportAsync(sp, project, "fuzu1.jww", "1階");
        var f2 = await ImportAsync(sp, project, "fuzu2.jww", "2階");
        await using var db = await host.RawDbAsync();
        var key = f2.ToString();
        await db.FloorBeams.Where(b => b.JwProjectSubDataId == key).ExecuteDeleteAsync();
        var exports = sp.GetRequiredService<ExportService>();
        var r = await exports.ExportProjectAsync(project, new ProjectExportRequest([FloorExportKind.BeamCsv, FloorExportKind.KanamonoPlan], [f1, f2]));
        Assert.Equal(2, r.Succeeded);
        Assert.Equal(2, r.Skipped + r.Failed);
        var files = Unzip(r.File!.Content);
        Assert.Contains("1階/1階_金物伏図.jww", files.Keys);
        Assert.Contains("出力できなかった項目.txt", files.Keys);
        await Assert.ThrowsAsync<AppException>(() => exports.ExportProjectAsync(project, new ProjectExportRequest([], [f1])));
        await Assert.ThrowsAsync<AppException>(() => exports.ExportProjectAsync(project, new ProjectExportRequest([FloorExportKind.BeamCsv], [Guid.NewGuid()])));
    }

    [Fact]
    public async Task Beam_stats_group_by_code_and_match_floor_lengths()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await SeedProjectAsync(sp);
        await ImportAsync(sp, project, "fuzu1.jww", "1階");
        var f2 = await ImportAsync(sp, project, "fuzu2.jww", "2階");
        await using var db = await host.RawDbAsync();
        var key = f2.ToString();
        var id = await db.FloorBeams.Where(b => b.JwProjectSubDataId == key).Select(b => b.Id).FirstAsync();
        await db.FloorBeams.Where(b => b.Id == id).ExecuteUpdateAsync(s => s.SetProperty(b => b.WidthType, BeamWidthType.W200).SetProperty(b => b.HasCsv, false));

        var svc = sp.GetRequiredService<BeamStatsService>();
        var stats = await svc.GetAsync(project);
        var beams = await db.FloorBeams.AsNoTracking().ToListAsync();
        Assert.Equal(beams.Count, stats.BeamCount);
        Assert.Equal(["1階", "2階"], stats.Floors.Select(f => f.Name));
        Assert.Equal(beams.Sum(b => b.Length) / 1000, stats.TotalMeters, 6);
        Assert.Equal(beams.Single(b => b.Id == id).Length, stats.Floors[1].Length.W200, 6);
        Assert.All(stats.Rows, r => Assert.Equal(r.BeamCount, r.FloorCounts.Sum()));
        Assert.Equal(1, stats.Rows.Sum(r => r.NoCsv));
        Assert.Contains("CSV対象外 1", stats.Rows.Single(r => r.NoCsv == 1).Status);

        // 階の一覧の梁全長と同じ
        var floors = await sp.GetRequiredService<FloorService>().ListAsync(project);
        foreach (var (a, b) in floors.OrderBy(f => f.Name, StringComparer.Ordinal).Zip(stats.Floors))
            Assert.Equal((Math.Round(b.Length.W100, 4), Math.Round(b.Length.W200, 4)), (Math.Round(a.BeamLength.W100, 4), Math.Round(a.BeamLength.W200, 4)));

        var file = await svc.ExportExcelAsync(project);
        Assert.Equal("A邸_梁リスト.xlsx", file.FileName);
        using var wb = new NPOI.XSSF.UserModel.XSSFWorkbook(new MemoryStream(file.Content));
        var sheet = wb.GetSheet("梁リスト");
        Assert.Equal("梁番号", sheet.GetRow(3).GetCell(0).StringCellValue);
        Assert.Equal(stats.Rows[0].BeamCode, sheet.GetRow(4).GetCell(0).StringCellValue);
        Assert.Equal(stats.BeamCount, sheet.GetRow(4 + stats.Rows.Count).GetCell(2).NumericCellValue);
        Assert.Equal(Math.Round(stats.Floors[1].Length.W200 / 1000, 3), wb.GetSheet("階別合計").GetRow(4).GetCell(4).NumericCellValue);
    }

    [Fact]
    public async Task Project_can_be_saved_with_a_new_customer_name()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var projects = sp.GetRequiredService<ProjectService>();
        await projects.SaveAsync(new ProjectInput { Name = "A", SiteAddress = "東京", NewCustomerName = " 新しい会社 " });
        await projects.SaveAsync(new ProjectInput { Name = "B", SiteAddress = "東京", NewCustomerName = "新しい会社" });
        var customer = Assert.Single(await sp.GetRequiredService<CustomerService>().ListAsync());
        Assert.Equal("新しい会社", customer.CompanyName);
        Assert.All(await projects.ListAsync(), p => Assert.Equal(customer.Id, p.CustomerId));

        var empty = new ProjectInput { Name = "C", SiteAddress = "東京" };
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(empty, new(empty), [], true));
    }

    [Theory]
    [InlineData("fuzu1.jww")]
    [InlineData("fuzu2.jww")]
    public void Every_beam_gets_a_preview_with_matching_csv_dimensions_and_fittings(string file)
    {
        var options = new ParseOptions
        {
            BeamColor = 5, SplitColor = 10, PillarColor = 3, PillarPenStyle = 6, SplitPenStyle = 1, NearSplitMax = 5,
            BeamTextColor = 5, DownPillarColor = 3, BraceColor = 2, BraceOrigin = LianjieParsingMethod.OnBeam,
            PillarRecognition = PillarDrawingMethod.Shape, SplitRecognition = PillarDrawingMethod.Shape,
        };
        var floor = FloorDataBuilder.FromResult(FloorParser.Parse(TestHost.TestData(file), "1階", options));
        var settings = new ExportSettings { HoleDiameter = 17.5 };
        var fittings = 0;
        foreach (var beam in floor.JwBeamDatas.Where(b => !b.IsParentBeam))
        {
            var d = BeamPreviewBuilder.Build(floor, beam.Id, settings, options.ToSettings())!;
            if (d.IsPaper)
            {
                Assert.Contains(d.Texts, t => t.Text == Math.Round(beam.Length, 1).ToString("0.#"));
                Assert.All(d.Circles, c => Assert.InRange(c.X, 0, d.MaxX));
                Assert.All(d.Circles, c => Assert.InRange(c.Y, d.MinY, d.MaxY));
                // 寸法値どうしは重ならない
                var dims = d.Texts.Where(t => t.BackWidth > 0).ToList();
                for (var i = 0; i < dims.Count; i++)
                    for (var j = i + 1; j < dims.Count; j++)
                        Assert.False(Math.Abs(dims[i].X - dims[j].X) < (dims[i].BackWidth + dims[j].BackWidth) / 2 - 0.01
                                     && Math.Abs(dims[i].Y - dims[j].Y) < dims[i].BackHeight - 0.01, $"{beam.BeamCode}: {dims[i].Text} と {dims[j].Text} が重なる");
                // 穴の位置は CSV の X と一致する
                if (d.Csv is not null)
                {
                    var model = Beam3DModel.FromCsv(d.BeamCode, d.Csv, 56);
                    var csvX = model.Holes.Select(h => Math.Round(h.X, 1)).Distinct().ToHashSet();
                    foreach (var tip in d.Tips)
                        Assert.Contains(double.Parse(System.Text.RegularExpressions.Regex.Match(tip.Text, @"先端から ([\d.]+)").Groups[1].Value), csvX);
                }
            }
            var fit = Jw.Cad.Beam3D.BeamFittingBuilder.Build(floor, beam.Id, 200);
            Assert.NotNull(fit);
            fittings += fit!.BCount;
            Assert.All(fit.Joints, j => Assert.True(j.BoltCount >= 4));
        }
        // B 金物は勝方の梁に 1 回ずつ出る。梁の分割位置の B だけは、継ぎ目の両側の梁に出ることがある（旧版と同じ探し方）
        var bs = floor.JwLinkPartDatas.Where(l => l.GouJianType == GouJianType.B && l.Location != null).ToList();
        Assert.InRange(fittings, bs.Count, bs.Count + bs.Count(l => l.IsLianjie));
    }

    [Fact]
    public async Task Customer_without_parse_settings_can_import_and_gets_the_settings_that_were_used()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await sp.GetRequiredService<ProjectService>().SaveAsync(new ProjectInput { Name = "新", SiteAddress = "東京", NewCustomerName = "新規", FloorQuantity = 2 });
        await sp.GetRequiredService<DodaiBeamCodeService>().SaveAsync(project, null, true);
        Assert.Null((await sp.GetRequiredService<FloorImportService>().PrepareAsync(project)).BlockedReason);
        var floor = await ImportAsync(sp, project);

        await using var db = await host.RawDbAsync();
        var setting = await db.CustomerParseSettings.SingleAsync();
        var used = JsonSerializer.Deserialize<ParseOptions>((await db.Floors.SingleAsync(f => f.Id == floor)).ParseOptionsJson!)!;
        Assert.True(setting.BeamColor >= 0 && setting.PillarColor >= 0);
        Assert.Equal((used.BeamColor, used.PillarColor, used.SplitColor, 5.0), (setting.BeamColor, setting.PillarColor, setting.SplitColor, setting.NearSplitMax));

        // 2 枚目からは登録された設定を使い、登録済みの設定は変えない
        var stamp = setting.ConcurrencyStamp;
        await ImportAsync(sp, project, "fuzu2.jww", "2階");
        db.ChangeTracker.Clear();
        Assert.Equal(stamp, (await db.CustomerParseSettings.SingleAsync()).ConcurrencyStamp);

        // 設定を登録済みの顧客で取り込んだ場合と、同じ梁になる
        var known = await SeedProjectAsync(sp);
        var other = await ImportAsync(sp, known);
        async Task<List<string>> Beams(Guid id) { var k = id.ToString(); return (await db.FloorBeams.AsNoTracking().Where(b => b.JwProjectSubDataId == k).ToListAsync())
            .Select(b => $"{b.BeamCode} {b.Length:0.###} {b.StartTelosType} {b.EndTelosType}").Order().ToList(); }
        Assert.Equal(await Beams(other), await Beams(floor));
    }
}
