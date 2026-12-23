using Jw.Application.Common;
using Jw.Application.Customers;
using Jw.Application.Floors;
using Jw.Application.Projects;
using Jw.Cad.Beam3D;
using Jw.Domain.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace Jw.Tests;

/// <summary>建物全体の 3D 表示（部材の形は tools/Regression/run-3d.ps1 で旧版と比べている）。</summary>
public class Building3DTests
{
    private static async Task<Guid> ImportAsync(IServiceProvider sp, Guid project, string file, string name)
    {
        var svc = sp.GetRequiredService<FloorImportService>();
        await using var stream = File.OpenRead(TestHost.TestData(file));
        var up = await svc.UploadAsync(stream, file);
        var jobId = await svc.StartAsync(new ImportInput { ProjectId = project, FileId = up.Id, FloorName = name });
        for (var i = 0; i < 600 && svc.GetJob(jobId).Status is ParseJobStatus.Queued or ParseJobStatus.Running; i++) await Task.Delay(100);
        return await svc.SaveAsync(jobId);
    }

    private static async Task<Guid> SeedAsync(IServiceProvider sp)
    {
        var customer = await sp.GetRequiredService<CustomerService>().SaveAsync(new CustomerInput { CompanyName = "テスト建設" });
        var project = await sp.GetRequiredService<ProjectService>().SaveAsync(new ProjectInput { Name = "A邸", CustomerId = customer, FloorQuantity = 2 });
        await sp.GetRequiredService<DodaiBeamCodeService>().SaveAsync(project, null, true);
        await ImportAsync(sp, project, "fuzu2.jww", "2階"); // 上の階を先に取り込む
        await ImportAsync(sp, project, "fuzu1.jww", "1階");
        return project;
    }

    [Fact]
    public async Task Floors_are_ordered_aligned_and_use_the_same_parts_as_the_beam_view()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var sp = scope.ServiceProvider;
        var project = await SeedAsync(sp);

        var m = await sp.GetRequiredService<Building3DService>().GetAsync(project);
        Assert.Equal(2000, m.FloorHeight);
        Assert.Equal(["1階", "2階"], m.Floors.Select(f => f.Name));
        var layout = BuildingLayout.Compute(m.Floors, m.Offsets);
        Assert.False(layout[1].Offset.IsManual);
        Assert.NotEqual("梁の外形（左下）", layout[1].Offset.Method);
        Assert.Equal(m.Floors[0].Pillars.Count, layout[0].PillarStates.Count);
        Assert.All(layout[1].PillarStates, s => Assert.Equal(PillarState.NoUpper, s));

        var f = m.Floors[0];
        Assert.All(f.Beams, b => Assert.Null(b.HoleError));
        Assert.NotEmpty(f.Joints);
        Assert.All(f.Joints, j => Assert.Contains(f.Beams, b => j.BeamIds.Contains(b.Id)));
        // 穴の数は、その梁の画面の 3D と同じ
        var beam = f.Beams.First(b => b.Holes.Count > 0);
        var single = await sp.GetRequiredService<ExportService>().GetBeam3DAsync(Guid.Parse(f.Id), beam.Id);
        Assert.Equal(single.Holes.Count, beam.Holes.Count);
        Assert.All(beam.Holes, h => Assert.Equal(8, h.Length));
    }

    [Fact]
    public async Task View_settings_are_shared_and_need_edit_permission()
    {
        await using var host = await TestHost.CreateAsync();
        await using var scope = await host.ScopeAsAdminAsync();
        var project = await SeedAsync(scope.ServiceProvider);
        var svc = scope.ServiceProvider.GetRequiredService<Building3DService>();
        var ids = (await svc.GetAsync(project)).Floors.Select(f => f.Id).ToList();

        await svc.SaveFloorHeightAsync(project, 2800);
        await svc.SaveOffsetAsync(project, ids[1], [100, -50]);
        await svc.SaveOffsetAsync(project, ids[0], [1, 2]);
        await svc.SaveOffsetAsync(project, ids[0], null);
        await svc.SaveFloorOrderAsync(project, [ids[1], ids[0]]);
        await Assert.ThrowsAsync<AppException>(() => svc.SaveFloorHeightAsync(project, 100));
        await Assert.ThrowsAsync<AppException>(() => svc.SaveOffsetAsync(project, ids[0], [double.NaN, 0]));

        // ほかの人（閲覧のみ）にも同じ見え方。保存はできない
        await using var viewer = host.ScopeAs("viewer", Permissions.Projects.View);
        var other = viewer.ServiceProvider.GetRequiredService<Building3DService>();
        var m = await other.GetAsync(project);
        Assert.Equal(2800, m.FloorHeight);
        Assert.Equal([ids[1], ids[0]], m.Floors.Select(f => f.Id));
        Assert.Equal([100, -50], Assert.Single(m.Offsets).Value);
        Assert.True(BuildingLayout.Compute(m.Floors, m.Offsets)[0].Offset.IsManual);
        await Assert.ThrowsAnyAsync<Exception>(() => other.SaveFloorHeightAsync(project, 3000));

        await using var none = host.ScopeAs("none");
        await Assert.ThrowsAnyAsync<Exception>(() => none.ServiceProvider.GetRequiredService<Building3DService>().GetAsync(project));
    }

    [Theory]
    [InlineData("A邸 1階", 1)]
    [InlineData("２F", 2)]
    [InlineData("12345 3階", 3)]
    [InlineData("B1", -1)]
    [InlineData("地下2階", -2)]
    [InlineData("RF", 10000)]
    [InlineData("屋上", 10000)]
    [InlineData("伏図", null)]
    public void Floor_number_is_read_from_the_name(string name, int? expected) => Assert.Equal(expected, FloorOrder.FloorNumber(name));

    [Fact]
    public void Floors_without_numbers_keep_the_import_order_and_new_floors_go_on_top_of_the_saved_order()
    {
        Assert.Equal(["2階", "伏図", "1階"], FloorOrder.Sort(["2階", "伏図", "1階"], x => x, x => x, []));
        Assert.Equal(["3階", "1階", "2階"], FloorOrder.Sort(["2階", "3階", "1階"], x => x, x => x, ["3階", "消えた階", "1階"]));
    }
}
