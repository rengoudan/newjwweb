using System.Text;
using System.Text.Json;
using Jw.Cad.Beam3D;
using JwCore;

/// <summary>
/// 建筑整体 3D 与旧版逐个部件比较（基准由 tools/Regression/Building3DBaseline 生成）。
/// 两边都从同一份解析结果出发，比较楼层顺序、位置，以及每个部件的说明文字和范围（0.1 mm 以内，圆柱另加多边形近似的误差）。
/// 部件的画法与 wwwroot/js/building3d.js 相同，画法改了这里也要改。
/// </summary>
static class Building3DCheck
{
    /// <param name="Slack">円柱は多角形で描かれるので、円の範囲との差として許す量。</param>
    private sealed record Part(string Tip, double[] Bounds, double Slack = 0);

    public static int Run(string baselineDir, string legacyFile, string[] cases)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var floors = new List<BuildingFloor>();
        foreach (var name in cases)
        {
            var dir = Path.Combine(baselineDir, name);
            var info = JsonSerializer.Deserialize<BaselineInfo>(File.ReadAllText(Path.Combine(dir, "case.json")), RegressionCase.Json);
            using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "data.json")));
            floors.Add(BuildingBuilder.Build(RegressionCheck.LoadFloor(data), CaseMapping.ToExportSettings(info.Case.Options),
                CaseMapping.ToParseOptions(info.Used, info.Case.Options, info.Auto).ToSettings()));
        }
        floors = FloorOrder.Sort(floors, f => f.Name, f => f.Id, []);
        var layout = BuildingLayout.Compute(floors, new Dictionary<string, double[]>());

        using var legacy = JsonDocument.Parse(File.ReadAllText(legacyFile));
        var diffs = new List<string>();
        var old = legacy.RootElement.GetProperty("floors").EnumerateArray().ToList();
        for (var i = 0; i < Math.Max(old.Count, floors.Count); i++)
        {
            var (id, dx, dy, method) = (old[i].GetProperty("id").GetString(), old[i].GetProperty("dx").GetDouble(), old[i].GetProperty("dy").GetDouble(), old[i].GetProperty("method").GetString());
            var o = layout[i].Offset;
            if (id != floors[i].Id) diffs.Add($"階の順 {i}：旧={old[i].GetProperty("name")} 新={floors[i].Name}");
            if (Math.Abs(dx - o.Dx) > 0.1 || Math.Abs(dy - o.Dy) > 0.1 || i > 0 && method != o.Method)
                diffs.Add($"位置 {floors[i].Name}：旧=({dx:0.##},{dy:0.##} {method}) 新=({o.Dx:0.##},{o.Dy:0.##} {o.Method})");
        }

        var mine = Parts(floors, layout);
        var theirs = legacy.RootElement.GetProperty("parts").EnumerateArray()
            .Select(p => new Part(p.GetProperty("tip").GetString(), p.GetProperty("bounds").EnumerateArray().Select(v => v.GetDouble()).ToArray())).ToList();
        // 说明文字相同的部件里，按范围最接近的配对
        var pool = mine.GroupBy(p => p.Tip).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var t in theirs)
        {
            var hit = pool.GetValueOrDefault(t.Tip)?.MinBy(m => Gap(m, t));
            if (hit is null) { diffs.Add($"新版に無い：{Line(t)}"); continue; }
            pool[t.Tip].Remove(hit);
            if (Gap(hit, t) > 0.1 + hit.Slack) diffs.Add($"範囲が違う（{Gap(hit, t):0.##} mm）：{Line(t)} ／ 新 {Box(hit)}");
        }
        diffs.AddRange(pool.Values.SelectMany(x => x).Select(m => $"旧版に無い：{Line(m)}"));

        var kinds = string.Join("・", new[] { "梁", "柱", "連接線", "金物", "叉線" }.Select(k => $"{k} {theirs.Count(t => Kind(t.Tip) == k)}"));
        Console.WriteLine($"### 3D {string.Join("＋", cases)}：{(diffs.Count == 0 ? "すべて一致" : $"差異 {diffs.Count}")}　階 {floors.Count}・部材 {theirs.Count}（{kinds}）");
        foreach (var l in layout.Skip(1)) Console.WriteLine($"  位置合わせ {floors.First(f => f.Id == l.Id).Name}：{l.Offset.Method}");
        foreach (var d in diffs.Take(12)) Console.WriteLine("  差異 " + d);
        return diffs.Count == 0 ? 0 : 1;
    }

    private static string Kind(string tip) => tip.Contains("金物") ? "金物" : tip.Contains("連接線") ? "連接線" : tip.Contains("下端 Z=") ? "柱" : tip.Contains("対応する柱がありません") ? "叉線" : "梁";
    private static double Gap(Part a, Part b) => a.Bounds.Zip(b.Bounds, (x, y) => Math.Abs(x - y)).Max();
    private static string Box(Part p) => "[" + string.Join(",", p.Bounds.Select(v => v.ToString("0.#"))) + "]";
    private static string Line(Part p) => p.Tip.Replace("\n", " ") + " " + Box(p);

    /// <summary>building3d.js の rebuild と同じ部材を、旧版の 1 モデルの単位（梁・穴・柱・斜材・金物・ボルト）で作る。</summary>
    private static List<Part> Parts(List<BuildingFloor> floors, List<BuildingFloorLayout> layout)
    {
        var parts = new List<Part>();
        for (var i = 0; i < floors.Count; i++)
        {
            var f = floors[i];
            var up = i + 1 < floors.Count ? floors[i + 1] : null;
            double dx = layout[i].Offset.Dx, dy = layout[i].Offset.Dy, z = i * BuildingBuilder.DefaultFloorHeight;
            var ext = new Extent();
            void Flush(string tip) { if (ext.Any) parts.Add(new Part(tip, ext.Shift(dx, dy, z), ext.Slack)); ext = new Extent(); }

            foreach (var b in f.Beams.Where(b => b.Length >= 1))
            {
                var tip = $"{f.Name}　梁 {b.Code}　{b.Size}　長さ {b.Length:0}　穴 {b.Holes.Count}" + (b.BadHoles > 0 ? $"（⚠ 位置に問題 {b.BadHoles}）" : "")
                    + (b.HoleError is null ? "" : "\n⚠ 穴を表示できません：CSV を読めません");
                double cx = (b.X0 + b.X1) / 2, cy = (b.Y0 + b.Y1) / 2;
                ext.Box(cx, cy, -b.H / 2, b.Horizontal ? b.Length : b.B, b.Horizontal ? b.B : b.Length, b.H);
                Flush(tip);
                foreach (var bad in new[] { 0, 1 })
                {
                    foreach (var h in b.Holes.Where(h => h[7] == bad)) ext.Rod(h[..3], h[3..6], h[6] / 2, 16);
                    Flush(tip);
                }
            }

            var beamH = f.Beams.FirstOrDefault()?.H ?? 200;
            foreach (var l in f.Links)
            {
                double[] p = [l.X0, l.Y0, -beamH - 14], q = [l.X1, l.Y1, -beamH - 14];
                var len = Math.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]));
                if (len < 1) continue;
                foreach (var e in new[] { p, q }) ext.Box(e[0], e[1], e[2], 70, 70, 70);
                Flush($"{f.Name}　連接線　長さ {(l.Length > 0 ? l.Length : len):0}\n始点 ({l.X0:0}, {l.Y0:0})　終点 ({l.X1:0}, {l.Y1:0})　Z={z - beamH:0}（梁左面）");
            }

            foreach (var j in f.Joints)
            {
                foreach (var p in j.Parts)
                {
                    foreach (var b in p.Boxes) ext.Box(b.X, b.Y, b.Z, b.Sx, b.Sy, b.Sz);
                    Flush($"{f.Name}　{p.Tip}");
                }
                foreach (var b in j.Bolts.Where(b => !b.DemoOnly))
                    ext.Rod(b.Seat, [.. b.Seat.Zip(b.Out, (s, o) => s + o * b.HeadH)], b.HeadR, 6);
                Flush(j.BoltTip);
            }

            double upperH = up?.Beams.FirstOrDefault()?.H ?? 200, top = BuildingBuilder.DefaultFloorHeight - upperH;
            for (var k = 0; k < f.Pillars.Count; k++)
            {
                var p = f.Pillars[k];
                var state = layout[i].PillarStates[k] switch
                {
                    PillarState.Matched => "上の階の叉線と一致", PillarState.NoMarks => "上の階に叉線なし",
                    PillarState.NoUpper => "上の階なし（階高で仮表示）", _ => "⚠ 上の階の叉線と一致しません",
                };
                var tip = $"{f.Name}　{(p.IsK ? "K 柱" : "単柱")} {p.Code}　{state}\n下端 Z={z:0}（梁右面）　上端 Z={z + top:0}（上階梁左面）　柱長 {top:0}";
                ext.Box(p.Ax, p.Ay, top / 2, 100, 100, top);
                if (p.IsK) ext.Box(p.Bx, p.By, top / 2, 100, 100, top);
                Flush(tip);
                var d = Math.Sqrt((p.Bx - p.Ax) * (p.Bx - p.Ax) + (p.By - p.Ay) * (p.By - p.Ay));
                if (!p.IsK || d <= 100) continue;
                double ux = (p.Bx - p.Ax) / d * 50, uy = (p.By - p.Ay) / d * 50;
                double[] mid = [p.Ax + ux, p.Ay + uy, top / 2];
                foreach (var ez in new[] { top - 50, 50 }) ext.Rod([p.Bx - ux, p.By - uy, ez], mid, 50 / Math.Sqrt(2), 4);
                Flush(tip);
            }
            foreach (var m in layout[i].MissMarks)
            {
                ext.Box(m[0] - dx, m[1] - dy, top - 40, 160, 160, 80);
                Flush($"{up!.Name}　叉線（下の階 {f.Name} に対応する柱がありません）");
            }
        }
        return parts;
    }

    private sealed class Extent
    {
        private readonly double[] _b = [double.MaxValue, double.MaxValue, double.MaxValue, double.MinValue, double.MinValue, double.MinValue];
        public double Slack;
        public bool Any => _b[0] <= _b[3];
        public void Point(double[] p) { for (var i = 0; i < 3; i++) { _b[i] = Math.Min(_b[i], p[i]); _b[i + 3] = Math.Max(_b[i + 3], p[i]); } }
        public void Box(double x, double y, double z, double sx, double sy, double sz)
        {
            Point([x - sx / 2, y - sy / 2, z - sz / 2]);
            Point([x + sx / 2, y + sy / 2, z + sz / 2]);
        }

        /// <summary>円柱の両端の円（実際の円の範囲）。</summary>
        public void Rod(double[] p, double[] q, double r, int sides)
        {
            Slack = Math.Max(Slack, r * (1 - Math.Cos(Math.PI / sides)));
            var d = p.Zip(q, (a, b) => b - a).ToArray();
            var len = Math.Sqrt(d.Sum(v => v * v));
            var e = d.Select(v => r * Math.Sqrt(Math.Max(0, 1 - v / len * (v / len)))).ToArray();
            foreach (var c in new[] { p, q }) { Point([.. c.Zip(e, (a, b) => a - b)]); Point([.. c.Zip(e, (a, b) => a + b)]); }
        }

        public double[] Shift(double x, double y, double z) => [_b[0] + x, _b[1] + y, _b[2] + z, _b[3] + x, _b[4] + y, _b[5] + z];
    }
}
