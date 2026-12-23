namespace Jw.Cad.Export;

/// <summary>
/// 梁プレビューの寸法表示の配置（旧版 SingleBeamShow.DimLayout の移植。表示のみ）。
/// ・寸法値は寸法線の上・区間の中央に置き、隣と重なるものは上の段へずらして引出線で結ぶ。
/// ・面（上・中・下）は縦横同じ縮尺のまま、面と面の間だけを必要な段数に応じて広げる（縦方向は区分線形の写像）。
/// 決まった大きさの紙（PaperWidth × PaperHeight）に配置し、画面では SVG がその比率のまま拡大縮小する。
/// 返す図の座標は Y が上向き（紙の上端 0、下端 -PaperHeight）。
/// </summary>
internal sealed class BeamPreviewLayout
{
    private const double PaperWidth = 1280, PaperHeight = 560;
    private const double DimLineGap = 4;      // 寸法線と文字の間（端点の丸の半径より大きく）
    private const double DimRowPad = 3;       // 一番上の段と次の線の間
    private const double DimLabelSpace = 4;   // 同じ段の文字どうしの間隔
    private const double SidePad = 22;        // 図の左右の余白（端の寸法値がはみ出す分）
    private const double CaptionSize = 12;

    private readonly BeamPreviewModel _model;
    private readonly double _minX, _gutter;
    private double _scale, _fontPx;
    private double[] _modelYs = [], _screenYs = [];

    private BeamPreviewLayout(BeamPreviewModel model)
    {
        _model = model;
        _minX = Math.Min(0, model.StartCoreX);
        var maxX = Math.Max(model.BeamEndX, model.EndCoreX);
        _gutter = model.Faces.Select(f => f.Label).Concat(model.Rows.Select(r => r.Label)).Max(CaptionWidth) + 8;

        var bands = model.Faces.Select(f => (f.Lo, f.Hi)).ToList();
        // 縦の節点：図の下端・面の上下端・寸法線・図の上端
        var ys = new[] { model.MinY, model.MaxY }
            .Concat(model.Faces.SelectMany(f => new[] { f.Lo, f.Hi }))
            .Concat(model.Rows.Select(r => r.Y))
            .Distinct().Order().ToArray();
        double widthScale = Math.Max(50, PaperWidth - _gutter - SidePad * 2) / (maxX - _minX);
        // 面が大きくなりすぎないように（短い梁）
        double maxScale = Math.Min(widthScale, PaperHeight * 0.45 / bands.Sum(b => b.Hi - b.Lo));

        // 文字は大きい方を優先し、入らなければ縮尺を少し下げる → 文字を小さくする、の順に試す
        foreach (var px in new[] { 14d, 13, 12, 11 })
            for (var k = 1d; k >= 0.69; k -= 0.1)
                if (TryStack(ys, bands, maxScale * k, px)) return;
        // 入りきらない：最後の配置（面の間を詰めたもの）で表示する
    }

    private double X(double x) => _gutter + SidePad + (x - _minX) * _scale;

    /// <summary>図の Y → 紙の Y（上向き）。</summary>
    private double Y(double y)
    {
        var i = 0;
        while (i < _modelYs.Length - 2 && y > _modelYs[i + 1]) i++;
        double d = _modelYs[i + 1] - _modelYs[i];
        double t = d > 0 ? (y - _modelYs[i]) / d : 0;
        return _screenYs[i] + t * (_screenYs[i + 1] - _screenYs[i]);
    }

    /// <summary>数字だけの寸法値の幅（等幅）。</summary>
    private static double TextWidth(string text, double px) => Math.Ceiling(text.Length * px * 0.61) + 1;

    /// <summary>見出しの幅（全角は 1 文字分、半角は 0.6 文字分とみなす）。</summary>
    private static double CaptionWidth(string text) => text.Sum(c => c < 0x100 ? 0.6 : 1.0) * CaptionSize;

    private static double LineHeight(double px) => Math.Ceiling(px * 0.95);

    private bool TryStack(double[] ys, List<(double Lo, double Hi)> bands, double scale, double fontPx)
    {
        (_scale, _fontPx) = (scale, fontPx);
        var lineH = LineHeight(fontPx);
        var lanes = _model.Rows.ToDictionary(r => r.Y, r => AssignLanes(r).Max(l => l.Lane) + 1);

        // 節点の間ごとの高さ：最低限必要な高さ（need）と、図の縮尺どおりの高さ（natural）
        var n = ys.Length - 1;
        var need = new double[n];
        var natural = new double[n];
        var isBand = new bool[n];
        for (var i = 0; i < n; i++)
        {
            natural[i] = (ys[i + 1] - ys[i]) * scale;
            isBand[i] = bands.Any(b => ys[i] >= b.Lo - 1e-6 && ys[i + 1] <= b.Hi + 1e-6);
            if (isBand[i]) need[i] = natural[i];
            else if (lanes.TryGetValue(ys[i], out var count)) need[i] = DimLineGap + count * lineH + DimRowPad; // 下が寸法線：その上に文字の段が入る
            else need[i] = i == 0 ? 12 : 8; // 下端は見出しの文字の下半分が入るように
        }

        double bandH = 0, gapNeed = 0, extra = 0;
        for (var i = 0; i < n; i++)
        {
            if (isBand[i]) { bandH += need[i]; continue; }
            gapNeed += need[i];
            extra += Math.Max(0, natural[i] - need[i]);
        }
        var slack = PaperHeight - bandH - gapNeed;
        var fits = slack >= 0;
        var grow = fits && extra > 0 ? Math.Min(1, slack / extra) : 0;
        var shrink = fits ? 1 : Math.Max(0.1, (PaperHeight - bandH) / gapNeed);

        var heights = Enumerable.Range(0, n)
            .Select(i => isBand[i] ? need[i] : need[i] * shrink + Math.Max(0, natural[i] - need[i]) * grow).ToArray();
        var screen = new double[ys.Length];
        screen[0] = -PaperHeight + Math.Max(0, (PaperHeight - heights.Sum()) / 2); // 上下中央
        for (var i = 0; i < n; i++) screen[i + 1] = screen[i] + heights[i];
        (_modelYs, _screenYs) = (ys, screen);
        return fits;
    }

    /// <summary>1 行の寸法値を段に割り当てる。区間に収まるものを先に下の段へ、残りは左から順に空いている一番下の段へ。</summary>
    private List<(string Text, double Left, double Width, int Lane, double Mid)> AssignLanes(BeamPreviewModel.Row row)
    {
        var result = new List<(string Text, double Left, double Width, int Lane, double Mid)>();
        var items = row.Dims.Select(s =>
        {
            var mid = X((s.X1 + s.X2) / 2);
            var width = TextWidth(s.Text, _fontPx);
            var left = Math.Max(_gutter, Math.Min(PaperWidth - width, mid - width / 2));
            return (s.Text, Left: left, Width: width, Mid: mid, Inside: width <= (s.X2 - s.X1) * _scale);
        }).OrderByDescending(t => t.Inside).ThenBy(t => t.Mid);
        foreach (var t in items)
        {
            var lane = 0;
            while (result.Any(r => r.Lane == lane && t.Left < r.Left + r.Width + DimLabelSpace && r.Left < t.Left + t.Width + DimLabelSpace)) lane++;
            result.Add((t.Text, t.Left, t.Width, lane, t.Mid));
        }
        return result;
    }

    private static string ColorOf(BeamPreviewModel.RowKind kind) => kind switch
    {
        BeamPreviewModel.RowKind.Core => "core",
        BeamPreviewModel.RowKind.Group => "group",
        BeamPreviewModel.RowKind.Hole => "cyan",
        _ => "white",
    };

    /// <summary>表示内容を紙に配置して、線・円・文字にする。geometry は穴の位置決め用の寸法（図の座標 → 紙の座標に直して返す）。</summary>
    public static BeamPreviewDrawing Apply(BeamPreviewDrawing drawing, BeamPreviewModel model, BeamHoleGeometry geometry)
    {
        var l = new BeamPreviewLayout(model);
        var lines = new List<BeamPreviewLine>();
        var circles = new List<BeamPreviewCircle>();
        var texts = new List<BeamPreviewText>();
        var tips = new List<BeamPreviewTip>();
        void Line(double x1, double y1, double x2, double y2, string color, bool dashed = false) => lines.Add(new(x1, y1, x2, y2, dashed, color));
        void Caption(string text, double y, string color) => texts.Add(new(4, y, text) { Color = color, Size = CaptionSize, Anchor = "start" });

        // 芯・穴組の線が穴の補助線の下になるように、芯から描く（RowKind の順）
        foreach (var g in model.Guides.OrderBy(g => g.Kind))
            Line(l.X(g.X), l.Y(g.Y1), l.X(g.X), l.Y(g.Y2), g.Kind switch
            {
                BeamPreviewModel.RowKind.Core => "core-guide",
                BeamPreviewModel.RowKind.Group => "group-guide",
                _ => "hole-guide",
            }, g.Kind is BeamPreviewModel.RowKind.Core or BeamPreviewModel.RowKind.Group);

        double left = l.X(0), right = l.X(model.BeamEndX);
        foreach (var f in model.Faces)
        {
            double lo = l.Y(f.Lo), hi = l.Y(f.Hi);
            foreach (var y in f.HiddenYs) Line(left, l.Y(y), right, l.Y(y), "hidden", true);
            Line(left, lo, right, lo, "white");
            Line(left, hi, right, hi, "white");
            Line(left, lo, left, hi, "white");
            Line(right, lo, right, hi, "white");
            Caption(f.Label, l.Y(f.Center), "white");

            var sorted = f.Columns.OrderBy(c => c.CsvX).ToList();
            for (var i = 0; i < sorted.Count; i++)
            {
                var c = sorted[i];
                var prev = sorted.Where(t => t.CsvX < c.CsvX - 0.05).Select(t => (double?)t.CsvX).Max();
                var half = Math.Max(5, 0.1 * l._scale);
                tips.Add(new BeamPreviewTip(l.X(c.X) - half, l.X(c.X) + half, lo, hi,
                    $"{f.Name}（CSV {f.CsvName}）\n先端から {BeamPreviewModel.Mm(c.CsvX)} mm（CSV の X）\n"
                    + (prev is { } v ? $"前の列から {BeamPreviewModel.Mm(c.CsvX - v)} mm\n" : "")
                    + $"対の間隔 {BeamPreviewModel.Mm(c.PairPitch)} mm"));
            }
        }

        var lineH = LineHeight(l._fontPx);
        foreach (var row in model.Rows)
        {
            var color = ColorOf(row.Kind);
            var y = l.Y(row.Y);
            foreach (var d in row.Dims)
            {
                Line(l.X(d.X1), y, l.X(d.X2), y, color);
                circles.Add(new(l.X(d.X1), y, 2, color) { Filled = true });
                circles.Add(new(l.X(d.X2), y, 2, color) { Filled = true });
            }
            if (row.Label.Length > 0) Caption(row.Label, y, color);
            foreach (var t in l.AssignLanes(row))
            {
                var bottom = y + DimLineGap + t.Lane * lineH;
                if (t.Lane > 0) Line(t.Mid, y, t.Mid, bottom, "leader", true);
                texts.Add(new(t.Left + t.Width / 2, bottom + lineH / 2, t.Text)
                {
                    Color = row.Kind == BeamPreviewModel.RowKind.Hole ? "white" : color, Size = l._fontPx, BackWidth = t.Width, BackHeight = lineH,
                });
            }
        }

        foreach (var h in model.Holes)
            circles.Add(new(l.X(h.m_start_x), l.Y(h.m_start_y), h.m_dHankei * l._scale,
                h.m_nPenColor == JwShapeCommon.Model.JwHoleMachining.ManualPenColor ? "magenta" : "yellow"));

        return drawing with
        {
            Lines = lines, Circles = circles, Texts = texts, Tips = tips, IsPaper = true,
            MinX = 0, MaxX = PaperWidth, MinY = -PaperHeight, MaxY = 0,
            HoleGeometry = geometry with
            {
                StartCenterX = l.X(geometry.StartCenterX), EndCenterX = l.X(geometry.EndCenterX),
                FaceTopY = l.Y(geometry.FaceTopY), FaceCenterY = l.Y(geometry.FaceCenterY), FaceBottomY = l.Y(geometry.FaceBottomY),
                MmPerUnit = geometry.MmPerUnit / l._scale, HoleRadius = geometry.HoleRadius * l._scale,
                HalfSpacing = geometry.HalfSpacing * l._scale, ColumnHalf = geometry.ColumnHalf * l._scale,
                Holes = geometry.Holes.Select(h => h with { X = l.X(h.X) }).ToList(),
            },
        };
    }
}
