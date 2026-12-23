using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using JwBeam3D.Building;
using JwCore;
using JwShapeCommon;
using RGBControls.Classes;

// 把几个用例的解析结果（WinFormsBaseline 的 data.json）当作一个工事的各层，用旧版的代码生成建筑整体 3D，
// 导出画面上每个部件的说明文字、范围、颜色，以及楼层顺序和位置。
//   Building3DBaseline <基准目录> <输出文件> <用例名>...
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Console.OutputEncoding = Encoding.UTF8;
        var floors = new List<(JwProjectSubData Sub, BuildingFloor Floor)>();
        foreach (var name in args.Skip(2))
        {
            var dir = Path.Combine(args[0], name);
            var o = JsonSerializer.Deserialize<BaselineInfo>(File.ReadAllText(Path.Combine(dir, "case.json")), RegressionCase.Json).Case.Options;
            JwFileConsts.EllipseDiameter = o.HoleDiameter;
            JwFileConsts.CsvYTiaozheng = o.CsvYAdjust;
            JwFileConsts.CsvAllowDecimal = o.CsvAllowDecimal;
            var sub = Load(Path.Combine(dir, "data.json"));
            sub.CreationTime = new DateTime(2026, 1, 1).AddDays(floors.Count);
            floors.Add((sub, Building3DMapper.ToFloor(sub)));
        }
        var ordered = Building3DMapper.OrderFloors(floors).Select(x => x.Floor).ToList();
        var offsets = new List<FloorOffset>();
        for (int i = 0; i < ordered.Count; i++)
            offsets.Add(i == 0 ? new FloorOffset() : FloorAligner.Align(ordered[i - 1], offsets[i - 1], ordered[i]));

        var view = new Building3DView();
        view.Show(ordered, offsets, new BuildingViewOptions(), resetCamera: false);
        T Field<T>(string n) => (T)typeof(Building3DView).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view);
        var parts = Field<Dictionary<GeometryModel3D, string>>("_tips").Select(p => new
        {
            tip = p.Value, bounds = Bounds(p.Key), color = Diffuse(p.Key.Material)?.ToString() ?? "",
        }).ToList();
        File.WriteAllText(args[1], JsonSerializer.Serialize(new
        {
            floors = ordered.Select((f, i) => new { f.Id, f.Name, offsets[i].Dx, offsets[i].Dy, offsets[i].Method }),
            summary = Field<string>("_summary"),
            parts,
        }, RegressionCase.Json));
        Console.WriteLine($"{parts.Count} 部材");
        return 0;
    }

    static double[] Bounds(GeometryModel3D m)
    {
        var b = m.Geometry.Bounds;
        return new[] { b.X, b.Y, b.Z, b.X + b.SizeX, b.Y + b.SizeY, b.Z + b.SizeZ };
    }

    static Color? Diffuse(Material m) => m switch
    {
        DiffuseMaterial { Brush: SolidColorBrush s } => s.Color,
        MaterialGroup g => g.Children.Select(Diffuse).FirstOrDefault(x => x != null),
        _ => null,
    };

    static JwProjectSubData Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        T One<T>(string k) => doc.RootElement.GetProperty(k).Deserialize<T>(DataJson.Options);
        var sub = One<JwProjectSubData>("sub");
        var holes = One<List<JwHoleData>>("holes").ToLookup(h => h.JwBeamDataId);
        var verts = One<List<JwBeamVerticalData>>("verts").ToLookup(h => h.JwBeamDataId);
        foreach (var b in One<List<JwBeamData>>("beams"))
        {
            b.JwHoles.Clear();
            foreach (var h in holes[b.Id]) b.JwHoles.Add(h);
            b.JwBeamVerticalDatas.Clear();
            foreach (var v in verts[b.Id]) b.JwBeamVerticalDatas.Add(v);
            sub.JwBeamDatas.Add(b);
        }
        foreach (var x in One<List<JwPillarData>>("pillars")) sub.JwPillarDatas.Add(x);
        foreach (var x in One<List<JwLinkPartData>>("links")) sub.JwLinkPartDatas.Add(x);
        foreach (var x in One<List<JwLianjieData>>("lianjies")) sub.JwLianjieDatas.Add(x);
        foreach (var x in One<List<JwDownPillarData>>("downs")) sub.JwDownPillarDatas.Add(x);
        return sub;
    }
}

// Building3DMapper.LoadAsync 需要的数据库服务。这里不从数据库读，只为了能编译。
namespace JwServices
{
    public sealed class JwProjectMainService
    {
        public Task<List<JwProjectSubData>> GetSubDatasAsync(Expression<Func<JwProjectSubData, bool>> where) => throw new NotSupportedException();
        public Task LoadSubCollectionAsync(JwProjectSubData sub) => throw new NotSupportedException();
        public Task LoadBeamCollectionAsync(JwBeamData beam) => throw new NotSupportedException();
    }
}
