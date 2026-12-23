using JwCore;
using JwShapeCommon;
using JwShapeCommon.Model;
using JwwHelper;

namespace Jw.Cad.Export;

/// <summary>
/// 梁プレビュー（2D 図）に表示する内容（旧版 BeamPreviewModel の移植）。表示専用で、JWW 出力（DrawToJwwwSingle）・CSV・解析には影響しない。
/// 寸法は用途ごとに分ける：
///   ・芯（設計）：始芯 → 柱・取り合い梁の芯 → 終芯 の間隔と、芯々の全長。図面との照合用。
///   ・穴組芯：面ごとに、先端 → 各穴組の中心 → 尾端 の間隔。中心は実際に開ける穴から求める
///     （4 穴なら 4 穴の中心、2 穴なら 2 穴の中心）。G 端のようにフランジ 4 穴・ウェブ 2 穴で中心が違うことがあるので面ごとに出す。
///   ・穴（加工）：面ごとに、先端 → その面の穴の列 → 尾端 の間隔。値は CSV の X 座標から作るので CSV と一致する。
///   ・部材長と、端部の逃げ（部材の端 ～ 芯）。
/// 連結・手動追加の穴は取り合いの芯ではないので、芯の寸法には入れない。
/// </summary>
public sealed class BeamPreviewModel
{
    public enum RowKind { Core, Group, Hole, Length }

    public sealed record Dim(double X1, double X2, string Text);

    public sealed class Row
    {
        public double Y;
        public RowKind Kind;
        public string Label = "";
        public List<Dim> Dims = [];
    }

    /// <summary>穴の列（面の幅方向の 1 対）。CsvX は CSV の X 座標（先端からの mm）。</summary>
    public sealed record Column(double X, double CsvX, double PairPitch);

    /// <summary>1 つの面の穴組。中心は列の真ん中（CenterMm は先端からの mm）。HoleId は元の JwHole の Id。</summary>
    public sealed record Group(IReadOnlyList<Column> Columns, string? HoleId = null)
    {
        public double X => Columns.Average(c => c.X);
        public double CenterMm => Math.Round(Columns.Average(c => c.CsvX), 1);
    }

    public sealed class Face
    {
        public string Name = "";
        public string CsvName = "";
        public double Lo, Hi;
        /// <summary>かくれ線（板厚）の Y</summary>
        public double[] HiddenYs = [];
        public List<Column> Columns = [];
        /// <summary>穴組（1 列＝2 穴、2 列＝4 穴）</summary>
        public List<Group> Groups = [];
        public double Center => (Lo + Hi) / 2;
        public string Label => $"{Name}（CSV {CsvName}）{Columns.Count}列";
    }

    /// <summary>寸法の補助線（縦線）。色と線種は寸法の種類に合わせる。</summary>
    public sealed record Guide(double X, double Y1, double Y2, RowKind Kind);

    /// <summary>図の単位での部材長（図の X は先端が 0）</summary>
    public double BeamEndX;
    public double StartCoreX, EndCoreX;
    public double MinY, MaxY;
    public List<Face> Faces = [];
    public List<Row> Rows = [];
    public List<Guide> Guides = [];
    public List<JwwEnko> Holes = [];

    /// <summary>梁から表示内容を作る（holeorder 済みであること）。斜めの梁は対象外で null。</summary>
    public static BeamPreviewModel? Create(JwBeam beam)
    {
        if (beam.DirectionType == BeamDirectionType.QingXie) return null;

        double unit = Unit(beam);
        double origin = BeamManualHoles.OriginX(beam);
        double fw = (int)beam.WidthType / 100d;
        double thick = JwConstants.Lianghoudu / unit;
        var (topC, webC, bottomC) = BeamManualHoles.FaceY(beam);
        var m = new BeamPreviewModel
        {
            BeamEndX = beam.Length / unit,
            StartCoreX = beam.StartCenter - origin,
            EndCoreX = beam.EndCenter - origin,
        };

        Face AddFace(string name, string csvName, double center, double half, double[] hidden, Func<JwHoleMachining, bool> on, Func<JwHoleMachining, bool> manual)
        {
            var face = new Face { Name = name, CsvName = csvName, Lo = center - half, Hi = center + half, HiddenYs = hidden };
            foreach (var h in beam.JwHoleMachinings.Where(on).OrderBy(h => h.RealLocation))
            {
                m.Holes.AddRange(h.DrawToJww(origin, center, manual(h)).OfType<JwwEnko>());
                double x = CsvX(h);
                // CSV と同じく、同じ位置・同じ間距の列は 1 つとして数える
                if (!face.Columns.Any(c => Math.Abs(c.CsvX - x) < 0.05 && Math.Abs(c.PairPitch - h.PairPitch) < 0.05))
                    face.Columns.Add(new Column(h.RealLocation - origin, x, h.PairPitch));
            }
            m.Faces.Add(face);
            return face;
        }

        var top = AddFace("上フランジ", "右面", topC, fw / 2, [topC - thick / 2, topC + thick / 2], h => h.HasRight, h => h.ManualRight);
        var web = AddFace("ウェブ", "上面", webC, 1, [webC + 1 - thick, webC - 1 + thick], h => h.HasTop, h => h.ManualTop);
        var bottom = AddFace("下フランジ", "左面", bottomC, fw / 2, [bottomC - thick / 2, bottomC + thick / 2], h => h.HasLeft, h => h.ManualLeft);

        // 面のすぐ上に穴の寸法、その上に穴組の中心の寸法
        var specs = GroupSpecs(beam, origin);
        foreach (var f in new[] { top, web, bottom })
        {
            BuildGroups(f, specs, unit);
            m.AddHoleRow(f, beam.Length);
            m.AddGroupRow(f, beam.Length);
        }

        // 芯の寸法：一番上
        var cores = m.CorePositions(beam, origin);
        double y = m.Rows.Where(r => r.Y > top.Hi).Select(r => r.Y).DefaultIfEmpty(top.Hi).Max();
        if (cores.Count > 2)
            m.Rows.Add(new Row { Y = y += 1, Kind = RowKind.Core, Label = "芯間隔", Dims = Chain(cores) });
        m.Rows.Add(new Row { Y = y += 1, Kind = RowKind.Core, Label = "芯々", Dims = Chain([cores[0], cores[^1]]) });
        m.MaxY = y + 1;

        // 部材長と端部の逃げ：一番下。逃げは内外とも「端 ～ 芯」の行、部材長はその下の 1 行だけにする
        double z = bottom.Lo - 1;
        var length = new Row { Kind = RowKind.Length, Label = $"部材長（端部 {EndName(beam.HasStartSide, beam.StartTelosType)}・{EndName(beam.HasEndSide, beam.EndTelosType)}）" };
        length.Dims.Add(new Dim(0, m.BeamEndX, Mm(beam.Length)));
        var inside = new Row { Kind = RowKind.Length, Label = "端 ～ 芯" };
        void AddEnd(double edge, double core)
        {
            double mm = Math.Round(Math.Abs(core - edge) * unit);
            if (mm < 0.5) return;
            inside.Dims.Add(new Dim(Math.Min(edge, core), Math.Max(edge, core), Mm(mm)));
        }
        AddEnd(0, m.StartCoreX);
        AddEnd(m.BeamEndX, m.EndCoreX);
        if (inside.Dims.Count > 0) { inside.Y = z; m.Rows.Add(inside); z -= 1; }
        length.Y = z;
        m.Rows.Add(length);
        m.MinY = z - 0.5;

        m.Guides.Add(new Guide(0, bottom.Lo, length.Y, RowKind.Length));
        m.Guides.Add(new Guide(m.BeamEndX, bottom.Lo, length.Y, RowKind.Length));
        foreach (var c in cores)
        {
            bool end = c.Equals(cores[0]) || c.Equals(cores[^1]);
            // 芯は全部の面を通す。始芯・終芯は「端 ～ 芯」の行まで（部材長の行には下ろさない）
            double endY = inside.Dims.Count > 0 ? inside.Y : bottom.Lo;
            m.Guides.Add(new Guide(c.X, y, end ? endY : bottom.Lo, RowKind.Core));
        }
        return m;
    }

    private static double Unit(JwBeam beam) => beam.Drawing.Scale > 0 ? beam.Drawing.Scale : 1;

    private void AddHoleRow(Face f, double lengthMm)
    {
        if (f.Columns.Count == 0) return;
        double y = f.Hi + 1;
        var pts = new List<(double X, double Mm)> { (0, 0) };
        foreach (var c in f.Columns.OrderBy(c => c.CsvX))
            if (c.CsvX - pts[^1].Mm >= 0.05) pts.Add((c.X, c.CsvX));
        if (lengthMm - pts[^1].Mm >= 0.05) pts.Add((BeamEndX, lengthMm));
        Rows.Add(new Row { Y = y, Kind = RowKind.Hole, Dims = Chain(pts) });
        foreach (var p in pts)
        {
            bool edge = p.Mm == 0 || p.X == BeamEndX;
            Guides.Add(new Guide(p.X, y, edge ? f.Hi : f.Center, RowKind.Hole));
        }
    }

    /// <summary>始芯・柱や取り合い梁の芯・終芯（図の X と、始芯からの mm）。</summary>
    private List<(double X, double Mm)> CorePositions(JwBeam beam, double origin)
    {
        double unit = Unit(beam);
        double total = Math.Round((EndCoreX - StartCoreX) * unit); // 図面の誤差（0.3mm など）を出さないよう整数。累計で丸めるので合計は合う
        var list = new List<(double X, double Mm)> { (StartCoreX, 0) };
        foreach (var mark in beam.jwBeamMarks.Where(t => t.IsCenter && !t.IsCenterStart && !t.IsCenterEnd).OrderBy(t => t.Coordinate))
        {
            if (mark.AppendHole?.FirstCreateFrom is HoleCreateFrom.Lianjie or HoleCreateFrom.Manual or HoleCreateFrom.AddedHole) continue;
            double x = mark.Coordinate - origin;
            double mm = Math.Round((x - StartCoreX) * unit);
            if (mm - list[^1].Mm < 1 || total - mm < 1) continue; // 同じ芯
            list.Add((x, mm));
        }
        list.Add((EndCoreX, total));
        return list;
    }

    private void AddGroupRow(Face f, double lengthMm)
    {
        if (f.Groups.All(g => g.Columns.Count == 1)) return; // すべて 2 穴なら穴の寸法と同じになる
        double y = f.Hi + 2;
        var pts = new List<(double X, double Mm)> { (0, 0) };
        foreach (var g in f.Groups.OrderBy(g => g.CenterMm))
        {
            if (g.CenterMm - pts[^1].Mm < 0.05) continue;
            pts.Add((g.X, g.CenterMm));
            Guides.Add(new Guide(g.X, y, f.Lo, RowKind.Group));
        }
        if (lengthMm - pts[^1].Mm >= 0.05) pts.Add((BeamEndX, lengthMm));
        Rows.Add(new Row { Y = y, Kind = RowKind.Group, Label = "穴組芯間隔", Dims = Chain(pts) });
        Guides.Add(new Guide(0, y, f.Hi, RowKind.Hole));
        Guides.Add(new Guide(BeamEndX, y, f.Hi, RowKind.Hole));
    }

    /// <summary>穴組ごとの列の位置（図の X）。Flange と Web で列が違うのは G 端だけ。</summary>
    private sealed record GroupSpec(double[] Flange, double[] Web, string? HoleId);

    /// <summary>
    /// 穴組ごとに、開けるはずの列の位置を求める（JwBeam.addMachining の種類ごとの列と同じ）。
    /// 実際に開くかどうかは面の列（加工点）と突き合わせて決める（BuildGroups）。
    /// </summary>
    private static List<GroupSpec> GroupSpecs(JwBeam beam, double origin)
    {
        double unit = Unit(beam);
        bool horizontal = beam.DirectionType == BeamDirectionType.Horizontal;
        double pitch = JwConstants.Kongjing / unit, half = pitch / 2;
        var specs = new List<GroupSpec>();

        void Add(JwHole? h, bool start, bool end)
        {
            if (h?.Location is null) return; // JWPoint の == / != は null を渡すと例外になる
            double x = (horizontal ? h.Location.X : h.Location.Y) - origin;
            if (h.FirstCreateFrom == HoleCreateFrom.Lianjie) { specs.Add(new([x], [], h.Id)); return; }
            switch (h.HoleType)
            {
                case KongzuType.BP: // B 端の 2 穴：外側の列だけ
                    double[] one = start ? [x - half] : end ? [x + half] : [];
                    specs.Add(new(one, one, h.Id));
                    break;
                case KongzuType.J:
                case KongzuType.AddedHole:
                    specs.Add(new([x], [x], h.Id));
                    break;
                case KongzuType.G: // ウェブは 1 列、フランジは梁の内側へ 1 列追加（29 のときは 6mm 端寄り）
                    double dir = start ? 1 : end ? -1 : 0;
                    double f = beam.BaiFangGTBDistance == BaiFangGTBDistanceType.A29 ? x - dir * 6 / unit : x;
                    specs.Add(new(dir == 0 ? [] : [f, f + dir * pitch], [x], h.Id));
                    break;
                default:
                    specs.Add(new([x - half, x + half], [x - half, x + half], h.Id));
                    break;
            }
        }

        // 加工に使った穴組は標点が持つ。終点は他の穴組と芯が重なると標点から落ちるので Holes から補う
        foreach (var t in beam.jwBeamMarks) Add(t.AppendHole, t.IsCenterStart, t.IsCenterEnd);
        foreach (var h in beam.Holes.Where(h => h != null && h.IsEnd && !beam.jwBeamMarks.Any(t => ReferenceEquals(t.AppendHole, h))))
            Add(h, false, true);
        return specs;
    }

    /// <summary>面の列を穴組にまとめる。どの穴組にも当たらない列は 1 列（2 穴）の穴組とする。</summary>
    private static void BuildGroups(Face f, List<GroupSpec> specs, double unit)
    {
        double tol = 1.5 / unit;
        bool web = f.CsvName == "上面";
        var used = new HashSet<Column>();
        // 4 穴の組を先に取る（B 端の 2 穴の列が柱の 4 穴の片側と重なるときは、4 穴の組だけにする）
        var candidates = specs
            .Select(spec => (Cols: (web ? spec.Web : spec.Flange)
                .Select(x => f.Columns.Where(c => Math.Abs(c.X - x) <= tol).MinBy(c => Math.Abs(c.X - x)))
                .OfType<Column>().Distinct().ToList(), spec.HoleId))
            .OrderByDescending(t => t.Cols.Count);
        foreach (var (cols, holeId) in candidates)
        {
            if (cols.Count == 0 || cols.All(used.Contains)) continue;
            foreach (var c in cols) used.Add(c);
            f.Groups.Add(new Group(cols, holeId));
        }
        foreach (var c in f.Columns.Where(c => !used.Contains(c))) f.Groups.Add(new Group([c]));
    }

    private static List<Dim> Chain(List<(double X, double Mm)> pts)
    {
        var dims = new List<Dim>();
        for (int i = 1; i < pts.Count; i++)
            dims.Add(new Dim(pts[i - 1].X, pts[i].X, Mm(pts[i].Mm - pts[i - 1].Mm)));
        return dims;
    }

    /// <summary>CSV に出力される X 座標（JwHoleMachining.ToCsvString と同じ丸め）。</summary>
    private static double CsvX(JwHoleMachining h) => h.Drawing.Export.CsvAllowDecimal
        ? Math.Round(h.RelativeStartDistance, 1)
        : Math.Round(h.RelativeStartDistance, 0, MidpointRounding.AwayFromZero);

    private static string EndName(bool hasSide, KongzuType type) => hasSide ? type.ToString() : "B";

    internal static string Mm(double v) => Math.Round(v, 1).ToString("0.#");
}
