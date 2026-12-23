using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jw.Cad.Export;
using Jw.Cad.Parsing;
using JwCore;
using JwShapeCommon;

/// <summary>
/// 新版与旧版基准（tools/Regression/WinFormsBaseline 的产物）逐项比较。
///   [設定]   自动解析采用的设定
///   [解析]   同一设定下解析结果的全部实体。梁按位置对应，与顺序无关
///   [出力]   把旧版的解析数据交给新版导出，逐文件比较（不受解析顺序影响，要求内容和顺序都相同）
///   [通し]   新版自己解析并导出的 CSV，与旧版 CSV 比较
/// 旧版同形状梁之间 A/B/C 后缀的分配每次运行都会变，所以梁番号只比较“基准相同、分组相同、使用的后缀相同”。
/// </summary>
static class RegressionCheck
{
    private static readonly List<(string Kind, string Item, bool Ok, string Detail)> Results = [];
    private static void Add(string kind, string item, bool ok, string detail = "") => Results.Add((kind, item, ok, detail));

    public static int Run(string baselineDir, string drawings, string outRoot, string name)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var baseDir = Path.Combine(baselineDir, name);
        var info = JsonSerializer.Deserialize<BaselineInfo>(File.ReadAllText(Path.Combine(baseDir, "case.json")), RegressionCase.Json);
        var c = info.Case;
        var outDir = Path.Combine(outRoot, name);
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        Directory.CreateDirectory(outDir);
        if (info.Error is not null) Add("基準", "旧版", false, info.Error.Split('\n')[0]);
        else
        {
            var options = CaseMapping.ToParseOptions(info.Used, c.Options, info.Auto);
            var export = CaseMapping.ToExportSettings(c.Options);
            var drawing = c.FindDrawing(drawings);
            var floorName = Path.GetFileNameWithoutExtension(drawing);
            using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(baseDir, "data.json")));

            Guard("設定", () => { if (info.Auto) CompareAutoSettings(drawing, floorName, info.Used, c.Options); });
            Guard("解析", () =>
            {
                var r = FloorParser.Parse(drawing, floorName, options);
                CompareEntities(data, Serialize(r));
                Guard("通し", () => CompareOwnCsv(r, export, options, Path.Combine(baseDir, "out", "beams.csv")));
            });
            Guard("出力", () => CompareExports(data, export, options, Path.Combine(baseDir, "out"), Path.Combine(outDir, "out")));
        }

        var sb = new StringBuilder();
        int bad = Results.Count(r => !r.Ok);
        sb.AppendLine($"### {name}：{(bad == 0 ? "すべて一致" : $"差異 {bad} 項目")}　{c.Note}");
        foreach (var r in Results) sb.AppendLine($"- {(r.Ok ? "一致" : "**差異**")} [{r.Kind}] {r.Item}{(r.Detail == "" ? "" : "：" + r.Detail)}");
        File.WriteAllText(Path.Combine(outDir, "report.md"), sb.ToString());
        Console.Write(sb);
        return bad == 0 ? 0 : 1;
    }

    private static void Guard(string kind, Action a)
    {
        try { a(); }
        catch (Exception ex) { Add(kind, "例外", false, string.Join(" ", ex.ToString().Split('\n').Take(6).Select(l => l.Trim()))); }
    }

    // ---------------- 設定 ----------------

    private static void CompareAutoSettings(string drawing, string floorName, RegressionSettings used, RegressionOptions o)
    {
        // 与旧版一样：没有顧客設定，近接距离用 5
        var none = CaseMapping.ToParseOptions(new RegressionSettings(), o, true);
        var chosen = AutoParser.Run(drawing, floorName, none).Chosen;
        var mine = CaseMapping.FromTrial(chosen);
        var diffs = new List<string>();
        void Eq(string n, int a, int b) { if (a != b) diffs.Add($"{n} 旧={a} 新={b}"); }
        Eq("梁", used.Beam, mine.Beam);
        Eq("柱", used.Pillar, mine.Pillar);
        if (used.Pillar >= 0) Eq("柱の識別方法", used.PillarMethod, mine.PillarMethod);
        Eq("継手", used.Split, mine.Split);
        if (used.Split >= 0) Eq("継手の識別方法", used.SplitMethod, mine.SplitMethod);
        Eq("下階柱", used.DownPillar, mine.DownPillar);
        Eq("ブレース", used.Brace, mine.Brace);
        if (used.Brace >= 0) Eq("ブレースの起点", used.BraceMethod, mine.BraceMethod);
        Eq("追加の穴", used.AddedHole, mine.AddedHole);
        Add("設定", "自動解析の採用設定", diffs.Count == 0, string.Join("、", diffs));
    }

    // ---------------- 解析結果 ----------------

    private static JsonDocument Serialize(FloorParseResult r) => JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["sub"] = r.Floor, ["beams"] = r.Beams, ["holes"] = r.Holes, ["verts"] = r.BeamVerticals, ["pillars"] = r.Pillars,
        ["links"] = r.LinkParts, ["lianjies"] = r.Lianjies, ["downs"] = r.DownPillars, ["cuts"] = r.Cuttings, ["adds"] = r.AddedHoleMarks,
    }, DataJson.Options));

    private sealed class Row
    {
        public Dictionary<string, string> F = [];
        public string Id = "";
        public string Anchor = "";
    }

    /// <summary>解析之后（保存时、使用中）才写入的字段，不属于解析结果。</summary>
    private static readonly HashSet<string> Ignore = ["CreationTime", "BeamXHName", "DefaultBeamXHName", "ExportCount", "BeamSignture", "BeamSignature",
        "IsDownPillar"]; // 新版独有的字段（B/BG 部材是否来自下階柱）

    private static List<Row> Rows(JsonElement root, string set, IReadOnlyDictionary<string, string> beamKeys)
    {
        var e = root.GetProperty(set);
        var items = e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().ToList() : [e];
        var rows = new List<Row>();
        foreach (var it in items)
        {
            var row = new Row();
            foreach (var p in it.EnumerateObject())
            {
                var v = p.Value.ValueKind switch
                {
                    JsonValueKind.Null => "",
                    JsonValueKind.Number => Num(p.Value.GetDouble()),
                    JsonValueKind.String => Text(p.Value.GetString()),
                    _ => p.Value.GetRawText(),
                };
                if (p.Name == "Id") { row.Id = p.Value.ToString(); continue; }
                if (Ignore.Contains(p.Name)) continue;
                if (beamKeys is not null && v != "" && beamKeys.TryGetValue(v, out var k)) v = "梁@" + k;
                else if (p.Name.EndsWith("Id") || p.Name.EndsWith("Ids")) continue;
                row.F[p.Name] = v;
            }
            rows.Add(row);
        }
        return rows;
    }

    private static string Num(double d) => (Math.Round(d, 6) + 0.0).ToString("R", CultureInfo.InvariantCulture);

    /// <summary>坐标以 "X,Y" 保存，按数值整理后再比较。</summary>
    private static string Text(string s)
    {
        var parts = s.Split(',');
        return parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
               && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ? $"{Num(x)},{Num(y)}" : s;
    }

    private static readonly string[] AnchorFields =
        ["JwBeamDataId", "BeamId", "Location", "CenterPoint", "LastLocation", "DirectionType", "Directed", "HoleCreateFrom", "CreateFrom", "GouJianType"];

    private static void SetAnchors(List<Row> rows, string[] fields)
    {
        foreach (var g in rows.GroupBy(r => string.Join("|", fields.Where(r.F.ContainsKey).Select(f => r.F[f]))))
        {
            int i = 0;
            foreach (var r in g.OrderBy(r => string.Join("|", r.F.Where(f => !IsCode(f.Key)).OrderBy(f => f.Key).Select(f => f.Value)), StringComparer.Ordinal))
                r.Anchor = g.Key + (i++ == 0 ? "" : $" [重複{i}]");
        }
    }

    private static bool IsCode(string field) => field.Contains("BeamCode") && field is not ("InitialBeamCode" or "RawInitialBeamCode");

    private static string StripSuffix(string code) => Regex.Replace(code, "[A-Z]+$", "");

    private static void CompareEntities(JsonDocument oldDoc, JsonDocument newDoc)
    {
        var oldBeams = Rows(oldDoc.RootElement, "beams", null);
        var newBeams = Rows(newDoc.RootElement, "beams", null);
        foreach (var b in (List<Row>[])[oldBeams, newBeams]) SetAnchors(b, ["DirectionType", "CenterPoint", "Location"]);
        CompareSet("梁", oldBeams, newBeams);
        CompareCodes(oldBeams, newBeams);

        var ok = oldBeams.ToDictionary(b => b.Id, b => b.Anchor);
        var nk = newBeams.ToDictionary(b => b.Id, b => b.Anchor);
        foreach (var (set, title) in new[] { ("sub", "階"), ("holes", "穴"), ("verts", "梁の接触"), ("pillars", "柱"), ("links", "B/BG 部材"),
                     ("lianjies", "連結"), ("downs", "下階柱"), ("cuts", "切断"), ("adds", "追加の穴の記号") })
        {
            var o = Rows(oldDoc.RootElement, set, ok);
            var n = Rows(newDoc.RootElement, set, nk);
            if (set != "sub") { SetAnchors(o, AnchorFields); SetAnchors(n, AnchorFields); }
            CompareSet(title, o, n);
        }
    }

    private static void CompareSet(string title, List<Row> o, List<Row> n)
    {
        var nm = n.ToDictionary(r => r.Anchor);
        var fields = new SortedDictionary<string, (int Count, string Example)>(StringComparer.Ordinal);
        var onlyOld = new List<Row>();
        foreach (var a in o)
        {
            if (!nm.Remove(a.Anchor, out var b)) { onlyOld.Add(a); continue; }
            foreach (var f in a.F.Keys.Union(b.F.Keys))
            {
                a.F.TryGetValue(f, out var x);
                b.F.TryGetValue(f, out var y);
                if (IsCode(f)) { x = x is null ? null : StripSuffix(x); y = y is null ? null : StripSuffix(y); }
                if (x == y) continue;
                fields.TryGetValue(f, out var e);
                fields[f] = (e.Count + 1, e.Example ?? $"旧={x ?? "(項目なし)"} 新={y ?? "(項目なし)"}");
            }
        }
        var detail = new List<string>();
        if (onlyOld.Count > 0) detail.Add($"旧のみ {onlyOld.Count}（例 {onlyOld[0].Anchor}）");
        if (nm.Count > 0) detail.Add($"新のみ {nm.Count}（例 {nm.Keys.First()}）");
        detail.AddRange(fields.Select(f => $"{f.Key} {f.Value.Count} 件（{f.Value.Example}）"));
        Add("解析", $"{title} 旧 {o.Count}・新 {n.Count}", detail.Count == 0, string.Join("、", detail));
    }

    /// <summary>梁番号：共用同一番号的梁的分组、每个基准使用的番号集合都要相同；只允许后缀在组之间互换。</summary>
    private static void CompareCodes(List<Row> o, List<Row> n)
    {
        static string Part(List<Row> rows) => string.Join("\n", rows.GroupBy(r => r.F["BeamCode"])
            .Select(g => StripSuffix(g.Key) + ":" + string.Join(";", g.Select(r => r.Anchor).Order(StringComparer.Ordinal))).Order(StringComparer.Ordinal));
        static List<string> Codes(List<Row> rows) => rows.Select(r => r.F["BeamCode"]).Distinct().Order(StringComparer.Ordinal).ToList();
        bool sameGroups = Part(o) == Part(n);
        var co = Codes(o);
        var cn = Codes(n);
        bool sameCodes = co.SequenceEqual(cn);
        Add("解析", $"梁番号 旧 {co.Count} 種・新 {cn.Count} 種", sameGroups && sameCodes,
            sameGroups && sameCodes ? "" : $"{(sameGroups ? "" : "同じ番号にまとめる梁が違う ")}旧のみ[{string.Join(",", co.Except(cn).Take(8))}] 新のみ[{string.Join(",", cn.Except(co).Take(8))}]");
    }

    // ---------------- 出力 ----------------

    public static JwProjectSubData LoadFloor(JsonDocument doc)
    {
        T One<T>(string k) => doc.RootElement.GetProperty(k).Deserialize<T>(DataJson.Options);
        return FloorDataBuilder.Build(One<JwProjectSubData>("sub"), One<List<JwBeamData>>("beams"), One<List<JwHoleData>>("holes"),
            One<List<JwBeamVerticalData>>("verts"), One<List<JwPillarData>>("pillars"), One<List<JwLinkPartData>>("links"),
            One<List<JwLianjieData>>("lianjies"), One<List<JwDownPillarData>>("downs"), One<List<JwCutting>>("cuts"),
            One<List<JwAddedHoleMarkData>>("adds"));
    }

    private static void CompareExports(JsonDocument data, ExportSettings export, ParseOptions options, string oldDir, string newDir)
    {
        Directory.CreateDirectory(Path.Combine(newDir, "beam"));
        Directory.CreateDirectory(Path.Combine(newDir, "single"));
        if (data.RootElement.GetProperty("beams").GetArrayLength() == 0) return;
        var settings = options.ToSettings();
        foreach (var (kind, file) in CaseMapping.ExportKinds)
        {
            var floor = LoadFloor(data); // 每种导出都从数据重新开始，与旧版相同
            if (file == "brace.jww" && floor.JwLianjieDatas.Count == 0) continue;
            try
            {
                foreach (var f in FloorExporter.Export(floor, kind, export, settings))
                    File.WriteAllBytes(Path.Combine(newDir, file ?? Path.Combine("beam", f.FileName)), f.Content);
            }
            catch (Exception ex) { File.WriteAllText(Path.Combine(newDir, kind + ".error"), ex.ToString()); }
        }
        var single = LoadFloor(data);
        int i = 0;
        foreach (var b in single.JwBeamDatas.ToList())
        {
            var name = Path.Combine(newDir, "single", $"{++i:000}");
            if (b.HasCsv) File.WriteAllBytes(name + ".csv", FloorExporter.ExportBeam(single, b.Id, BeamExportKind.Csv, export, settings).Content);
            try { File.WriteAllBytes(name + ".jww", FloorExporter.ExportBeam(single, b.Id, BeamExportKind.Jw, export, settings).Content); }
            catch (InvalidOperationException ex) { File.WriteAllText(name + ".error", ex.Message); }
        }

        CompareFiles("梁製造 CSV", oldDir, newDir, "beams.csv");
        CompareFiles("上F孔伏図", oldDir, newDir, "top.jww");
        CompareFiles("下F孔伏図", oldDir, newDir, "bottom.jww");
        CompareFiles("ブレース施工図", oldDir, newDir, "brace.jww");
        CompareFiles("金物伏図", oldDir, newDir, "kanamono.jww");
        CompareFiles("梁図 JW", oldDir, newDir, "beam/*.jww");
        CompareFiles("梁画面 JW", oldDir, newDir, "single/*.jww");
        CompareFiles("梁画面 CSV", oldDir, newDir, "single/*.csv");
        CompareFiles("梁画面 JW（図を作れない梁）", oldDir, newDir, "single/*.error");
        foreach (var e in Directory.GetFiles(newDir, "*.error")) Add("出力", Path.GetFileName(e), false, File.ReadLines(e).First());
        foreach (var e in Directory.GetFiles(oldDir, "*.error")) Add("出力", "旧版 " + Path.GetFileName(e), false, File.ReadLines(e).First());
    }

    private static void CompareFiles(string title, string oldDir, string newDir, string pattern)
    {
        List<string> Names(string d) => Directory.GetFiles(Path.Combine(d, Path.GetDirectoryName(pattern)!), Path.GetFileName(pattern))
            .Select(f => Path.GetRelativePath(d, f)).Order(StringComparer.Ordinal).ToList();
        var o = Names(oldDir);
        var n = Names(newDir);
        if (o.Count == 0 && n.Count == 0) return;
        var problems = new List<string>();
        var onlyOld = o.Except(n).ToList();
        var onlyNew = n.Except(o).ToList();
        if (onlyOld.Count > 0) problems.Add($"旧のみ {onlyOld.Count} ファイル（{onlyOld[0]}）");
        if (onlyNew.Count > 0) problems.Add($"新のみ {onlyNew.Count} ファイル（{onlyNew[0]}）");
        int bad = 0;
        string first = null;
        foreach (var f in o.Intersect(n))
        {
            var d = f.EndsWith(".error") ? (File.ReadAllText(Path.Combine(oldDir, f)) == File.ReadAllText(Path.Combine(newDir, f)) ? null : "エラーの内容が違う")
                : f.EndsWith(".csv") ? CsvDiff(File.ReadAllBytes(Path.Combine(oldDir, f)), File.ReadAllBytes(Path.Combine(newDir, f)))
                : JwwDiff(Path.Combine(oldDir, f), Path.Combine(newDir, f));
            if (d is null) continue;
            bad++;
            first ??= $"{f}：{d}";
        }
        if (bad > 0) problems.Add($"内容の違い {bad} ファイル（{first}）");
        Add("出力", $"{title} {o.Count} ファイル", problems.Count == 0, string.Join("、", problems));
    }

    private static string CsvDiff(byte[] a, byte[] b)
    {
        if (a.AsSpan().SequenceEqual(b)) return null;
        var x = Lines(a);
        var y = Lines(b);
        if (x.Length != y.Length) return $"行数 旧={x.Length} 新={y.Length}";
        var idx = Enumerable.Range(0, x.Length).Where(i => x[i] != y[i]).ToList();
        if (idx.Count == 0) return "改行・文字コードのみ違う";
        int heads = idx.Count(i => IsHead(x[i]));
        return $"見出し行 {heads}・その他 {idx.Count - heads} 行（旧「{x[idx[0]]}」新「{y[idx[0]]}」）";
    }

    private static string[] Lines(byte[] b) => CodePagesEncodingProvider.Instance.GetEncoding(932)!.GetString(b).Split("\r\n");
    private static bool IsHead(string line) => Regex.IsMatch(line, @"^\d{4},");

    /// <summary>JWW：用同一个读取器读回，逐图形比较全部项目（线色、线种、图层、坐标、文字等）。</summary>
    private static string JwwDiff(string a, string b)
    {
        var x = Entities(a);
        var y = Entities(b);
        if (x.SequenceEqual(y)) return null;
        var sx = x.Order(StringComparer.Ordinal).ToList();
        var sy = y.Order(StringComparer.Ordinal).ToList();
        if (sx.SequenceEqual(sy)) return "図形は同じで順序だけ違う";
        var (onlyX, onlyY) = (Minus(sx, sy), Minus(sy, sx));
        return $"図形 旧={x.Count} 新={y.Count}、旧のみ {onlyX.Count}{Ex(onlyX)}、新のみ {onlyY.Count}{Ex(onlyY)}";

        static string Ex(List<string> l) => l.Count == 0 ? "" : $"（{l[0]}）";
        static List<string> Minus(List<string> p, List<string> q)
        {
            var count = q.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
            var r = new List<string>();
            foreach (var s in p)
            {
                if (count.TryGetValue(s, out var c) && c > 0) count[s] = c - 1;
                else r.Add(s);
            }
            return r;
        }
    }

    private static List<string> Entities(string path)
    {
        var list = new List<string>();
        using var reader = new JwwHelper.JwwReader();
        reader.Read(path, rd =>
        {
            foreach (var d in rd.DataList) list.Add(Describe(d));
        });
        return list;
    }

    private static string Describe(object d)
    {
        var t = d.GetType();
        var members = t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Select(p => (p.Name, Get: (Func<object>)(() => p.GetValue(d))))
            .Concat(t.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => (f.Name, Get: (Func<object>)(() => f.GetValue(d)))))
            .Where(m => m.Name.StartsWith("m_")).OrderBy(m => m.Name, StringComparer.Ordinal);
        return t.Name + " " + string.Join(" ", members.Select(m => m.Name + "=" + m.Get() switch
        {
            double v => (Math.Round(v, 9) + 0.0).ToString("R", CultureInfo.InvariantCulture),
            string s => s,
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            null => "null",
            var o when o.GetType().Namespace == "JwwHelper" => "{" + Describe(o) + "}",
            var o => o.ToString(),
        }));
    }

    // ---------------- 通し ----------------

    private static void CompareOwnCsv(FloorParseResult r, ExportSettings export, ParseOptions options, string oldCsv)
    {
        if (!File.Exists(oldCsv)) return;
        var mine = FloorExporter.Export(FloorDataBuilder.FromResult(r), FloorExportKind.BeamCsv, export, options.ToSettings())[0].Content;
        var (o, n) = (Blocks(File.ReadAllBytes(oldCsv)), Blocks(mine));
        int body = o.Select(b => b.Body).Order(StringComparer.Ordinal).Except(n.Select(b => b.Body)).Count();
        bool sameBody = o.Select(b => b.Body).Order(StringComparer.Ordinal).SequenceEqual(n.Select(b => b.Body).Order(StringComparer.Ordinal));
        bool same = o.Select(b => b.Head + b.Body).Order(StringComparer.Ordinal).SequenceEqual(n.Select(b => b.Head + b.Body).Order(StringComparer.Ordinal));
        Add("通し", $"jww → CSV 梁 旧 {o.Count}・新 {n.Count}", same,
            same ? "" : sameBody ? "穴の内容は同じで見出し行が違う" : $"穴の内容が違う（旧にしかない内容 {body} 種）");
    }

    /// <summary>CSV 的每根梁：去掉连番和梁番号后缀的表头、孔行。</summary>
    private static List<(string Head, string Body)> Blocks(byte[] csv)
    {
        var list = new List<(string, string)>();
        string head = null;
        var body = new StringBuilder();
        foreach (var l in Lines(csv))
        {
            if (IsHead(l))
            {
                if (head is not null) list.Add((head, body.ToString()));
                head = Regex.Replace(l[4..], @"^(,[^,]*,[^,]*?)[A-Z]*(-?,)", "$1$2");
                body.Clear();
            }
            else if (l is not ("START" or "")) body.Append(l).Append('\n');
        }
        if (head is not null) list.Add((head, body.ToString()));
        return list;
    }
}
