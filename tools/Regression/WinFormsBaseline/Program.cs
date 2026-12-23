using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using JwCore;
using JwShapeCommon;
using JwShapeCommon.ColorInference;
using JwShapeCommon.Jwbase;

// 用旧版（WinForms）的代码处理一个用例，写出基准。
//   WinFormsBaseline <cases.json> <drawings 目录> <输出目录> <用例名>
// 旧版的设定全是进程级静态变量，所以一个进程只处理一个用例。
//
// 输出：case.json（条件与采用的设定）、data.json（解析结果全部实体）、out\（旧版各导出按钮的产物）
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
Console.OutputEncoding = Encoding.UTF8;
var c = RegressionCase.Load(args[0]).Single(x => x.Name == args[3]);
var drawing = c.FindDrawing(args[1]);
var dir = Path.Combine(args[2], c.Name);
if (Directory.Exists(dir)) Directory.Delete(dir, true); // 只会是本工具以前生成的同名用例
Directory.CreateDirectory(Path.Combine(dir, "out", "single"));
Directory.CreateDirectory(Path.Combine(dir, "out", "beam"));

var info = new BaselineInfo { Case = c, Auto = c.Settings is null };
try
{
    Baseline.Run(c, drawing, dir, info);
}
catch (Exception ex)
{
    info.Error = ex.ToString();
}
File.WriteAllText(Path.Combine(dir, "case.json"), JsonSerializer.Serialize(info, RegressionCase.Json));
Console.WriteLine($"{c.Name}: {info.Error?.Split('\n')[0] ?? "OK"}");
return info.Error is null ? 0 : 1;

static class Baseline
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run(RegressionCase c, string drawing, string dir, BaselineInfo info)
    {
        var model = new JwProjectPathModel
        {
            Path = drawing,
            FloorName = Path.GetFileNameWithoutExtension(drawing),
            MainData = new JwProjectMainData { Id = 1, ProjectName = "" },
            DodaiBeamCodes = c.Options.DodaiBeamCodes,
        };

        // SettingsApplier.ApplyAll 相当（未列出的都是旧版默认值）
        JwFileConsts.EllipseDiameter = c.Options.HoleDiameter;
        JwFileConsts.CsvYTiaozheng = c.Options.CsvYAdjust;
        JwFileConsts.CsvAllowDecimal = c.Options.CsvAllowDecimal;
        JwFileConsts.ExcludeDegenerateRectangles = c.Options.ExcludeDegenerateRectangles;

        if (c.Settings is { } s)
        {
            Confirm(s, c.Options, ktypeAuto: false);
        }
        else
        {
            // FileParseForm.PrepareAutoImportAsync：推定 → 開始設定 → 試行解析。
            // 没有顧客設定时，设定画面的初始值是各下拉框的第一项，近接距离为 5（AutoParseSettings.NewCustomerNearSpliteMax）
            var inference = JwwColorInference.Infer(drawing);
            var none = new TrialSettings(-1, -1, default, -1, default, -1, -1);
            var plan = ParseTrials.StartFrom(null, inference, none);
            Confirm(ToSettings(plan), c.Options, ktypeAuto: true);
            var start = ParseTrials.FromConsts();
            var trials = ParseTrials.Run(model, start, null, inference);
            Confirm(ToSettings(trials.Chosen), c.Options, ktypeAuto: true);
        }

        // FileParseForm.ParseAsync
        var h = new JwFileHandle(model) { IsAutoParse = info.Auto };
        h.ReadJwFile();
        h.FollowTheStep();
        h.BuildCanvas();
        h.CreateData();

        info.Used = ToSettings(ParseTrials.FromConsts());
        info.Used.BeamText = JwFileConsts.BeamSymbolTextColor.ColorNumber;
        info.Used.PillarPenStyle = JwFileConsts.PillarPenStyle.StyleNumber;
        info.Used.SplitPenStyle = JwFileConsts.SplitPenStyle.StyleNumber;
        info.Used.BraceComponent = (int)JwFileConsts.LjCompentType;
        info.Used.Near = JwFileConsts.NearSpliteMax;
        info.Used.KType = (int)JwFileConsts.Ktype;

        // SaveNewParseResultCore：保存时写入的型号
        var widths = h._beamdatas.Select(b => b.WidthType).Distinct().Order().ToList();
        if (widths.Count == 0) widths.Add(BeamWidthType.W100);
        h._subData.DefaultBeamXHName = string.Join("/", widths.Select(JwFileConsts.GenericBeamName));
        foreach (var b in h._beamdatas) b.BeamXHName = JwFileConsts.GenericBeamName(b.WidthType);

        File.WriteAllText(Path.Combine(dir, "data.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["sub"] = h._subData, ["beams"] = h._beamdatas, ["holes"] = h._holeDatas, ["verts"] = h._jwbvdatas,
            ["pillars"] = h._beampillarDatas, ["links"] = h._linkPartDatas, ["lianjies"] = h._lianjieDatas,
            ["downs"] = h._downPillarDatas, ["cuts"] = h._cuttingDatas, ["adds"] = h._addMarkDatas,
        }, DataJson.Options));

        Export(Assemble(h), Path.Combine(dir, "out"));
    }

    /// <summary>CustomerDesignSetting「確定」写入静态变量的内容。</summary>
    private static void Confirm(RegressionSettings s, RegressionOptions o, bool ktypeAuto)
    {
        JwColor Col(int n) => JwFileConsts.GetJwColors().Single(x => x.ColorNumber == n);
        JwPenStyle Pen(int n) => JwFileConsts.GetJwPenStyles().Single(x => x.StyleNumber == n);
        JwFileConsts.BeamParseColor = Col(s.Beam);
        JwFileConsts.BeamSymbolTextColor = Col(s.BeamText);
        JwFileConsts.BeamSplitParseColor = Col(s.Split);
        JwFileConsts.BeamPillarParseColor = Col(s.Pillar);
        JwFileConsts.PillarPenStyle = Pen(s.PillarPenStyle);
        JwFileConsts.SplitPenStyle = Pen(s.SplitPenStyle);
        JwFileConsts.BRParseColore = s.DownPillar;
        JwFileConsts.LianjieParseColor = Col(s.Brace);
        JwFileConsts.NearSpliteMax = s.Near;
        JwFileConsts.LianjieParsingMethod = (LianjieParsingMethod)s.BraceMethod;
        JwFileConsts.PillarDrawingMethod = (PillarDrawingMethod)s.PillarMethod;
        JwFileConsts.SpliteDrawingMethod = (PillarDrawingMethod)s.SplitMethod;
        JwFileConsts.Ktype = (KPillarType)s.KType;
        JwFileConsts.KtypeAuto = ktypeAuto;
        JwFileConsts.LjCompentType = (LianjieCompentType)s.BraceComponent;
        JwFileConsts.MinimalStrategy = o.MinimalStrategy;
        ParseTrials.ApplyAddedHole(s.AddedHole);
    }

    private static RegressionSettings ToSettings(TrialSettings t) => new()
    {
        Beam = t.Beam, Pillar = t.Pillar, PillarMethod = (int)t.PillarMethod, Split = t.Cutting, SplitMethod = (int)t.CuttingMethod,
        DownPillar = t.DownPillar, Brace = t.Lianjie, BraceMethod = (int)t.LianjieMethod, AddedHole = t.AddedHole,
    };

    /// <summary>数据库加载（LoadSubCollectionAsync / LoadBeamCollectionAsync）得到的结构。</summary>
    private static JwProjectSubData Assemble(JwFileHandle h)
    {
        var sub = h._subData;
        foreach (var b in h._beamdatas)
        {
            b.JwHoles.Clear();
            foreach (var x in h._holeDatas.Where(x => x.JwBeamDataId == b.Id)) b.JwHoles.Add(x);
            b.JwBeamVerticalDatas.Clear();
            foreach (var x in h._jwbvdatas.Where(x => x.JwBeamDataId == b.Id)) b.JwBeamVerticalDatas.Add(x);
            sub.JwBeamDatas.Add(b);
        }
        foreach (var x in h._beampillarDatas) sub.JwPillarDatas.Add(x);
        foreach (var x in h._linkPartDatas) sub.JwLinkPartDatas.Add(x);
        foreach (var x in h._lianjieDatas) sub.JwLianjieDatas.Add(x);
        foreach (var x in h._downPillarDatas) sub.JwDownPillarDatas.Add(x);
        foreach (var x in h._cuttingDatas) sub.JwCuttings.Add(x);
        foreach (var x in h._addMarkDatas) sub.JwAddedHoles.Add(x);
        return sub;
    }

    /// <summary>NewProjectMainPage 与 NewJwBeamForm 的各导出按钮。每种导出都从数据重新生成画布，与旧版相同。</summary>
    private static void Export(JwProjectSubData sub, string outDir)
    {
        if (sub.JwBeamDatas.Count == 0) return;
        var sjis = Encoding.GetEncoding(932);
        void Try(string name, Action a)
        {
            try { a(); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(outDir, name + ".error"), ex.ToString()); }
        }
        void Write(string name, IEnumerable<JwwHelper.JwwData> datas)
        {
            using var w = new JwwHelper.JwwWriter();
            w.InitHeader(Path.Combine(AppContext.BaseDirectory, $"template{sub.Biaochi}.jww"));
            foreach (var d in datas) w.AddData(d);
            w.Write(Path.Combine(outDir, name));
        }
        JwCanvas Bound()
        {
            var canvas = sub.DataToCanvas();
            canvas.BindDrawOtherEvent();
            return canvas;
        }

        Try("beam", () =>
        {
            foreach (var g in sub.DataToCanvas().Beams.GroupBy(t => t.BeamCode))
            {
                var draw = new NewJwBeamJwDraw(g.First());
                draw.CreateBeam();
                var n = g.Count();
                if (draw.Sens.Count > 0) Write(Path.Combine("beam", $"{g.Key}{(n > 1 ? $"({n})" : "")}.jww"), draw.Datas);
            }
        });
        Try("top", () => Write("top.jww", Bound().DrawShigong(true)));
        Try("bottom", () => Write("bottom.jww", Bound().DrawShigong(false)));
        if (sub.JwLianjieDatas.Count > 0) Try("brace", () => Write("brace.jww", Bound().DrawLinesToJww()));
        Try("kanamono", () => Write("kanamono.jww", sub.DataToCanvas().DrawKanamonoToJww()));
        Try("beams", () => File.WriteAllBytes(Path.Combine(outDir, "beams.csv"), sjis.GetBytes(sub.DataToCanvas().ToProcessCsv())));

        // 梁画面的「JW 図」「CSV」。旧版这里的模板固定取 template150（没有 template.jww 时），文件头与其他导出不同；这里只比较图形
        Try("single", () =>
        {
            int i = 0;
            foreach (var beam in sub.DataToCanvas().Beams)
            {
                var name = Path.Combine("single", $"{++i:000}");
                var csv = beam.ToProcessCsv(sub.FloorName, "", 1);
                if (!string.IsNullOrEmpty(csv)) File.WriteAllBytes(Path.Combine(outDir, name + ".csv"), sjis.GetBytes(csv));
                // 旧版对个别梁（端部应有孔而没有）会抛异常：记录下来，新版应当相同
                try { Write(name + ".jww", beam.DrawToJwwwSingle()); }
                catch (InvalidOperationException ex) { File.WriteAllText(Path.Combine(outDir, name + ".error"), ex.Message); }
            }
        });
    }
}
