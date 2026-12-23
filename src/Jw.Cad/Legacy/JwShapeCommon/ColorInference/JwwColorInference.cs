namespace JwShapeCommon.ColorInference;

/// <summary>推定する用途の名前（Role.Name）。</summary>
public static class ColorRoles
{
    public const string Beam = "梁", Pillar = "柱", Cutting = "切断", DownPillar = "下階柱", Lianjie = "連結", PillarText = "柱符号";

    /// <summary>2026年12月4日 追加の穴（解析設定画面では「追加の穴」）。下階柱と同じ × の形なので、梁の中心線上の × の色の組で区別する。</summary>
    public const string AddedHole = "追加の穴";
}

/// <summary>
/// 2026年11月29日 色設定なしで「色 → 用途」を推定する（解析設定画面の「色を自動推定」で使用。結果は利用者が確認してから設定に反映する）。
/// 検証用の開発ツール：Tools/JwColorInference。
///
/// 方針：色は「同じ用途の図元をまとめるグループ」としてだけ使い、各グループが何であるかは幾何特徴で判定する。
///   1) 梁    ：水平・垂直線が「平行な 2 本・間隔 = 梁幅・長さ ≫ 幅」の組（細長い矩形）を最も多く作る色
///   2) 以降はすべて梁を基準に判定する
///      柱    ：梁の上にある小さな正方形（solid、三角形 2 枚の正方形、または線で囲んだ正方形）
///      切断  ：梁の上にある、正方形にならない単独の三角形（solid または 3 本線）
///      下階柱：梁の上にある、等長の短い斜線 2 本が中点で交わる「×」（2026年12月4日 梁中心線上の × が 2 色のとき多い方）
///      追加の穴：梁中心線上の × の色が 2 色のとき、少ない方（下階柱と同じ形のため、色の組の数で区別する）
///      連結  ：両端が梁に載っている長い斜線
///      柱符号：柱の近くにある短い文字
///   3) 各用途で得点の最も高い色を採用。根拠が少なければ「なし」。
/// 座標は図面上の mm（実寸 = 図面 mm × 縮尺の分母）。
/// </summary>
public sealed partial class JwwColorInference
{
    /// <param name="Name">用途（ColorRoles の値）</param>
    /// <param name="Color">推定した線色。-1 ＝ 該当する図元が見つからない</param>
    /// <param name="Method">描き方（PillarDrawingMethod の名前 "Line" / "Shape"）。柱・切断のみ</param>
    /// <param name="Purity">この色の純度（PurityOf）。低いとハッチングなどを拾っている可能性がある</param>
    public sealed record Role(string Name, int Color, double Score, double Runner, string Evidence, string? Method = null, double Purity = 1)
    {
        /// <summary>
        /// 確信度（0～1）：2 位との差 × 純度（純度 0.5 以上で割り引きなし）。
        /// 2026年11月29日 純度を掛ける：候補が 1 色しか無いと 2 位との差だけでは 1.00 になり、ハッチングの × でも「確信度 高」になっていた。
        /// </summary>
        public double Confidence => Color < 0 ? 0 : Score <= 0 ? 0 : (1 - Runner / Score) * Math.Min(1, Purity * 2);
    }

    /// <summary>解析設定で選べる線色の範囲（lc0～lc14）。範囲外の色（SXF 拡張色など）は候補にしない。</summary>
    public const int MinColor = 0, MaxColor = 14;

    readonly InferenceDrawing _d;
    readonly double _s;           // 実寸 mm → 図面 mm 係数（1/縮尺）
    public List<Rect> Beams = new();
    public List<CPoint> PillarCenters = new();
    public List<Role> Roles = new();

    /// <summary>梁の中心線上にある × の色ごとの個数（2026年12月4日）。多い順。</summary>
    public sealed record CrossGroup(int Color, int Count);

    /// <summary>
    /// 2026年12月4日 交叉線（×）の中心が梁の中心線上にある図形を色ごとに分組した結果（多い順）。
    /// 下階柱と追加の穴は同じ形なので、ちょうど 2 組なら多い方を下階柱、少ない方を追加の穴とする（Run）。
    /// 解析後に利用者が組ごとの役割を変えられるよう、解析画面にも渡す。
    /// </summary>
    public List<CrossGroup> CenterCrossGroups = new();

    /// <summary>候補 1 件（色と描き方）。Score は推定の得点（大きいほど有力）。</summary>
    public sealed record Candidate(int Color, string? Method, double Score, string Evidence);

    /// <summary>
    /// 2026年11月29日 用途ごとの候補（得点順）。推定は「どれが一番それらしいか」を決めきれないことがある
    /// （例：柱の箱すべてに × とソリッドがある図面で、線／ソリッドのどちらで描いたか）ので、
    /// 決めるのは実際に解析してみた結果（ParseTrials）に任せ、ここでは試す候補を挙げる。
    /// 柱・切断は、同じ色に線とソリッドの両方があれば両方の描き方を候補にする。
    /// </summary>
    public Dictionary<string, List<Candidate>> Candidates = new();

    /// <summary>候補の上限（用途ごと）。試行解析の回数を抑える。</summary>
    public const int MaxCandidates = 3;

    /// <summary>
    /// 2026年11月29日 用途ごと・色ごとの「この図面での根拠の数」（梁＝梁幅の細長い矩形、柱＝梁上の正方形、切断＝梁に接する三角形、
    /// 下階柱＝梁上の ×、連結＝両端が梁上の斜線）。候補の上限で切らずに全色を記録し、顧客設定の色がこの図面で
    /// 通用するかの確認（ParseTrials.StartFrom）に使う。
    /// </summary>
    public Dictionary<string, Dictionary<int, double>> Support = new();

    /// <summary>用途 role で色 color の根拠の数（記録が無ければ 0）。</summary>
    public double SupportOf(string role, int color) =>
        Support.TryGetValue(role, out var d) && d.TryGetValue(color, out var v) ? v : 0;

    void AddSupport(string role, int color, double v)
    {
        if (!Support.TryGetValue(role, out var d)) Support[role] = d = new();
        d[color] = d.GetValueOrDefault(color) + v;
    }

    /// <summary>
    /// 2026年11月29日 用途ごと・色ごとの純度（0～1）：その色の該当形状（正方形・三角形・×・斜線）のうち梁に関係する位置にある割合。
    /// 用途の図形だけに使われている色は 1 に近く、ハッチング・凡例・矢印などにも使われている色は小さい。
    /// 推定の得点と試行解析の評価に掛ける（件数が多いだけの色を選ばない）。
    /// </summary>
    public Dictionary<string, Dictionary<int, double>> Purities = new();

    /// <summary>用途 role で色 color の純度。梁は常に 1、記録の無い色は 0。</summary>
    public double PurityOf(string role, int color) =>
        role == ColorRoles.Beam ? 1 : Purities.TryGetValue(role, out var d) && d.TryGetValue(color, out var v) ? v : 0;

    void SetPurity(string role, int color, double v)
    {
        if (!Purities.TryGetValue(role, out var d)) Purities[role] = d = new();
        d[color] = v;
    }

    static double Purity(int on, int total) => total <= 0 ? 0 : Math.Min(1, on / (double)total);

    void AddCandidates(string role, IEnumerable<Candidate> cands) =>
        Candidates[role] = cands.Where(c => c.Score > 0).OrderByDescending(c => c.Score)
            .DistinctBy(c => (c.Color, c.Method)).Take(MaxCandidates).ToList();

    public JwwColorInference(InferenceDrawing d) { _d = d; _s = 1.0 / (d.Scale <= 0 ? 100 : d.Scale); }

    /// <summary>図面を読んで推定する（大きな図面では十数秒かかるので UI スレッド外で呼ぶ）。</summary>
    public static JwwColorInference Infer(string path) => Infer(path, null);

    /// <summary>
    /// 2026年12月1日 進捗つきの推定（自動解析の過程の表示用）。図面を読み終えたら DrawingRead、用途を 1 つ決めるたびに RoleDecided を
    /// 推定のスレッドから呼ぶ（UI へは呼び出し側が戻す）。events が null なら Infer(path) と同じ。
    /// </summary>
    public static JwwColorInference Infer(string path, IProgress<AutoParseEvent>? events)
    {
        var d = InferenceDrawing.Read(path);
        events?.Report(AutoParseEvent.DrawingRead(d));
        var inf = new JwwColorInference(d) { _events = events };
        inf.Run();
        return inf;
    }

    IProgress<AutoParseEvent>? _events;

    /// <summary>用途を決めた（未設定も含む）。</summary>
    void AddRole(Role r)
    {
        Roles.Add(r);
        if (_events == null) return;
        // 梁は推定の時点で梁幅の矩形が分かるので、識別した図形として渡す
        RecognizedShapes? shapes = null;
        if (r.Name == ColorRoles.Beam && r.Color >= 0 && Beams.Count > 0)
        {
            shapes = new RecognizedShapes();
            shapes.Beams.AddRange(Beams.Select(b => new ShapeRect(b.X1, b.Y1, b.X2, b.Y2)));
        }
        _events.Report(new AutoParseEvent(AutoParsePhase.Infer, r.Color >= 0 ? AutoParseState.Adopted : AutoParseState.NotFound,
            r.Name, r.Color, r.Method,
            r.Color >= 0 ? $"推定：{r.Name} = lc{r.Color}{(r.Method == null ? "" : "/" + (r.Method == "Line" ? "線" : "ソリッド"))}（{r.Evidence}・確信度 {r.Confidence:0.00}）"
                         : $"推定：{r.Name} は見つかりません（{r.Evidence}）") { Shapes = shapes });
    }

    public Role? this[string name] => Roles.FirstOrDefault(r => r.Name == name);

    /// <summary>推定に使った図面（設定済みの色に図形があるかの確認にも使う）。</summary>
    public InferenceDrawing Drawing => _d;

    /// <summary>その線色の図形（線・ソリッド）の数。texts=true なら文字の数。</summary>
    public int CountOf(int color, bool texts = false) =>
        texts ? _d.Mojis.Count(m => m.Color == color) : _d.Sens.Count(s => s.Color == color) + _d.Solids.Count(s => s.Color == color);

    public static double Pct(IEnumerable<double> xs, double p)
    {
        var a = xs.OrderBy(x => x).ToArray();
        return a.Length == 0 ? 0 : a[(int)Math.Min(a.Length - 1, Math.Floor(p * a.Length))];
    }

    double Real(double mm) => mm * _s;

    // ============================================================ 梁

    public readonly record struct Rect(double X1, double Y1, double X2, double Y2, bool Horizontal)
    {
        public double W => Horizontal ? Y2 - Y1 : X2 - X1;
        public double L => Horizontal ? X2 - X1 : Y2 - Y1;
        public bool Contains(CPoint p, double tol) => p.X >= X1 - tol && p.X <= X2 + tol && p.Y >= Y1 - tol && p.Y <= Y2 + tol;
    }

    /// <summary>同一直線上で重なる/接する線分を結合（水平は y、垂直は x でまとめる）。</summary>
    static List<(double c, double a, double b)> Merge(IEnumerable<(double c, double a, double b)> segs, double eps)
    {
        var res = new List<(double c, double a, double b)>();
        foreach (var g in segs.GroupBy(s => Math.Round(s.c / eps)))
        {
            var list = g.OrderBy(s => s.a).ToList();
            var cur = list[0];
            foreach (var s in list.Skip(1))
            {
                if (s.a <= cur.b + eps) cur.b = Math.Max(cur.b, s.b);
                else { res.Add(cur); cur = s; }
            }
            res.Add(cur);
        }
        return res;
    }

    /// <summary>平行な 2 本（間隔が梁幅の範囲、重なりが幅の 4 倍以上）を細長い矩形として拾う。各線は最も近い相手とだけ組む。</summary>
    List<Rect> FindThinRects(IEnumerable<CSegment> sens)
    {
        const double eps = 1e-3;
        double wMin = Real(50), wMax = Real(400);
        var res = new List<Rect>();
        foreach (bool horizontal in new[] { true, false })
        {
            var lines = Merge(sens.Where(s => horizontal ? s.IsH && !s.IsV : s.IsV && !s.IsH)
                    .Select(s => horizontal
                        ? (s.A.Y, Math.Min(s.A.X, s.B.X), Math.Max(s.A.X, s.B.X))
                        : (s.A.X, Math.Min(s.A.Y, s.B.Y), Math.Max(s.A.Y, s.B.Y))), eps)
                .Where(l => l.b - l.a > wMin * 3).OrderBy(l => l.c).ToList();
            for (int i = 0; i < lines.Count; i++)
            {
                var a = lines[i];
                (double c, double a, double b)? best = null; double bestGap = double.MaxValue;
                for (int j = i + 1; j < lines.Count && lines[j].c - a.c <= wMax; j++)
                {
                    var b = lines[j];
                    double gap = b.c - a.c;
                    if (gap < wMin) continue;
                    double lo = Math.Max(a.a, b.a), hi = Math.Min(a.b, b.b);
                    if (hi - lo < gap * 4) continue;
                    if (gap < bestGap) { bestGap = gap; best = b; }
                }
                if (best is { } m)
                {
                    double lo = Math.Max(a.a, m.a), hi = Math.Min(a.b, m.b);
                    res.Add(horizontal ? new Rect(lo, a.c, hi, m.c, true) : new Rect(a.c, lo, m.c, hi, false));
                }
            }
        }
        return res;
    }

    // ============================================================ 推定本体

    public void Run()
    {
        var colors = _d.Sens.Select(s => s.Color).Concat(_d.Solids.Select(s => s.Color)).Distinct().Where(c => c >= MinColor && c <= MaxColor).ToList();

        // ---- 1) 梁：細長い矩形の総延長が最大の色。幅のばらつきが小さいほど梁らしい。
        var beamCand = colors.Select(c =>
        {
            var rects = FindThinRects(_d.Sens.Where(s => s.Color == c));
            double total = rects.Sum(r => r.L);
            // 幅の最頻値に揃っている割合（梁幅は図面内でほぼ一定）
            double modeShare = rects.Count == 0 ? 0 : rects.GroupBy(r => Math.Round(r.W / Real(25))).Max(g => g.Count()) / (double)rects.Count;
            // 鉄骨梁の平面上の幅は 75～200mm 程度。最頻幅がこの範囲外（壁・通路など）の色は大きく割り引く
            double modeW = rects.Count == 0 ? 0 : rects.GroupBy(r => Math.Round(r.W / Real(25))).OrderByDescending(g => g.Count()).First().Average(r => r.W) / _s;
            double widthPrior = modeW is >= 75 and <= 200 ? 1 : 0.2;
            return (c, rects, score: total * modeShare * widthPrior, prior: widthPrior);
        }).OrderByDescending(x => x.score).ToList();
        // 梁幅が梁らしい色だけ根拠として数える（壁・通路などの細長い矩形は数えない）
        foreach (var b in beamCand) AddSupport(ColorRoles.Beam, b.c, b.prior >= 1 ? b.rects.Count : 0);
        // 試行の候補は梁幅の矩形が 2 個以上ある色だけ（梁らしくない色を梁として解析すると、解析が終わらないことがある：
        // 2伏図.jww で三角形の線の色 lc1 を梁にすると JwFileHandle が止まった）
        AddCandidates(ColorRoles.Beam, beamCand.Where(b => b.prior >= 1 && b.rects.Count >= 2)
            .Select(b => new Candidate(b.c, null, b.score, $"矩形 {b.rects.Count} 個")));
        var beam = beamCand.FirstOrDefault();
        if (beam.score <= 0) { AddRole(new Role("梁", -1, 0, 0, "細長い矩形なし")); return; }
        Beams = beam.rects;
        AddRole(new Role("梁", beam.c, beam.score, beamCand.Skip(1).FirstOrDefault().score,
            $"矩形 {Beams.Count} 個、幅 ≈ {Median(Beams.Select(r => r.W)) / _s:0}mm"));
        double bw = Median(Beams.Select(r => r.W));
        double tol = bw * 0.6;
        bool OnBeam(CPoint p) => Beams.Any(r => r.Contains(p, tol));
        // 切断の三角形は梁の横に置かれ、頂点が梁に接する：重心から三角形の大きさ分以内に梁があればよい
        bool TouchesBeam(CPoint p, double size) => Beams.Any(r => r.Contains(p, tol + size));

        // ---- 2) 柱
        //   solid：小さな正方形 solid、または三角形 2 枚で正方形になるもの
        //   線   ：小さな閉じた正方形（4 辺）を作る線
        //   色ごとに「梁上の柱らしい正方形の数」で競わせ、同じ色で両方ある場合の描き方は次で決める：
        //   塗りの無い線の正方形（solid と位置が重ならないもの）があれば「線」（解析側の線モードは
        //   一辺 100mm・対角線なしの正方形だけを柱とするので、それに合わせて数える）、無ければ「solid」。
        var pillarCand = new List<(int c, double score, int raw, string ev, string method, List<CPoint> centers)>();
        var pillarTrials = new List<Candidate>();
        foreach (var c in colors.Where(c => c != beam.c))
        {
            var sol = _d.Solids.Where(s => s.Color == c && s.Size <= Real(1200) && s.Size >= Real(30)).ToList();
            var solidAll = SquaresFromSolids(sol, out _);
            var lineAll = SquaresFromLines(_d.Sens.Where(s => s.Color == c && s.Len <= Real(1200)).ToList(), dropCrossed: true);
            var solidSq = solidAll.Where(OnBeam).ToList();
            var lineSq = lineAll.Where(OnBeam).ToList();
            // 純度：この色の正方形のうち梁の上にある割合（凡例・詳細図・仕上げ記号などの正方形が多い色は割り引く）
            int rawP = lineSq.Count + solidSq.Count;
            double purP = Purity(rawP, lineAll.Count + solidAll.Count);
            SetPurity(ColorRoles.Pillar, c, purP);
            double wP = rawP * purP;
            string purEv = purP < 1 ? $"（梁上 {rawP}/{lineAll.Count + solidAll.Count}）" : "";
            var unfilled = lineSq.Where(p => !solidSq.Any(q => (q - p).Len < Real(30))).ToList();
            // 一部の箱にだけ × が入っている＝× で「柱ではない箱」を区別している描き方 → 線モード（× 入りを除外）
            AddSupport(ColorRoles.Pillar, c, lineSq.Count + solidSq.Count);
            var xBoxes = Crosses(_d.Sens.Where(s => s.Color == c && !s.IsH && !s.IsV && s.Len <= Real(1700)).ToList())
                .Count(x => solidSq.Concat(lineSq).Any(q => (q - x).Len < Real(30)));
            if (unfilled.Count >= 2)
                pillarCand.Add((c, wP, rawP, $"梁上の線の正方形 {lineSq.Count}（塗りなし {unfilled.Count}）・solid の正方形 {solidSq.Count}{purEv}", "Line", lineSq));
            else if (xBoxes > 0 && lineSq.Count >= 2)
                pillarCand.Add((c, wP, rawP, $"梁上の正方形 {solidSq.Count}、× と重なる位置 {xBoxes}、対角線なしの線の正方形 {lineSq.Count}（× で区別する描き方と判断）{purEv}", "Line", lineSq));
            else if (solidSq.Count > 0)
                pillarCand.Add((c, wP, rawP, $"梁上の solid の正方形 {solidSq.Count}{purEv}", "Shape", solidSq));
            // 試行用の候補：描き方の判定に頼らず、ある方をすべて挙げる
            if (lineSq.Count > 0) pillarTrials.Add(new Candidate(c, "Line", wP, $"梁上の線の正方形 {lineSq.Count}・solid の正方形 {solidSq.Count}・× {xBoxes}{purEv}"));
            if (solidSq.Count > 0) pillarTrials.Add(new Candidate(c, "Shape", wP, $"梁上の solid の正方形 {solidSq.Count}・線の正方形 {lineSq.Count}・× {xBoxes}{purEv}"));
        }
        AddCandidates(ColorRoles.Pillar, pillarTrials);
        pillarCand = pillarCand.OrderByDescending(p => p.score).ToList();
        int pillarColor = -1;
        if (pillarCand.Count > 0 && pillarCand[0].raw >= 2)
        {
            var p = pillarCand[0];
            pillarColor = p.c; PillarCenters = p.centers;
            AddRole(new Role("柱", p.c, p.score, pillarCand.Skip(1).Select(x => x.score).DefaultIfEmpty(0).Max(), p.ev, p.method, PurityOf(ColorRoles.Pillar, p.c)));
        }
        else AddRole(new Role("柱", -1, 0, 0, "梁上の小さな正方形なし"));

        // ---- 3) 切断：梁上の単独三角形（柱の正方形に使われなかったもの）
        var cutCand = new List<(int c, double score, string ev, string method)>();
        foreach (var c in colors)
        {
            // 切断の三角形は柱（約 100～200mm）より大きい：一辺 150～800mm
            // 切断の三角形は単独で置かれる。同色の他の solid と頂点を共有する三角形は柱などの部品とみなして除く
            var all = _d.Solids.Where(s => s.Color == c).ToList();
            var sol = all.Where(s => s.Size >= Real(150) && s.Size <= Real(800)).ToList();
            SquaresFromSolids(sol, out var tris);
            var isolated = tris.Where(t => !all.Any(o => !ReferenceEquals(o, t) && o.Pts.Any(p => t.Pts.Any(q => (p - q).Len < Real(5))))).ToList();
            int n = isolated.Count(t => TouchesBeam(t.Center, t.Size));
            AddSupport(ColorRoles.Cutting, c, n);
            // 純度：単独三角形のうち梁に接する割合（矢印・方位記号などの三角形が多い色は割り引く）
            double purS = Purity(n, isolated.Count);
            if (n > 0) cutCand.Add((c, n * purS, $"梁上の単独三角形 solid {n}（単独 {isolated.Count}・候補 {tris.Count}）", "Shape"));

            var lineTris = TrianglesFromLines(_d.Sens.Where(s => s.Color == c && s.Len <= Real(1100)).ToList())
                .Where(t => t.size >= Real(150) && t.size <= Real(800)).ToList();
            int nl = lineTris.Count(t => TouchesBeam(t.c, t.size));
            double purL = Purity(nl, lineTris.Count);
            if (c != beam.c) AddSupport(ColorRoles.Cutting, c, nl);
            if (nl > 0 && c != beam.c) cutCand.Add((c, nl * purL, $"梁上の 3 本線の三角形 {nl}/{lineTris.Count}", "Line"));
            SetPurity(ColorRoles.Cutting, c, Math.Max(n > 0 ? purS : 0, nl > 0 && c != beam.c ? purL : 0));
        }
        cutCand = cutCand.OrderByDescending(x => x.score).ToList();
        AddCandidates(ColorRoles.Cutting, cutCand.Select(x => new Candidate(x.c, x.method, x.score, x.ev)));
        if (cutCand.Count > 0)
        {
            var x = cutCand[0];
            AddRole(new Role("切断", x.c, x.score, cutCand.Where(y => y.c != x.c).Select(y => y.score).DefaultIfEmpty(0).Max(), x.ev, x.method, PurityOf(ColorRoles.Cutting, x.c)));
        }
        else AddRole(new Role("切断", -1, 0, 0, "梁上の三角形なし"));

        // ---- 4) 下階柱（BR）：梁上の「×」
        //   × は柱の位置に描かれるのが普通なので位置では除外しない。柱色の × は「柱の正方形の対角線」なので候補から外す
        // 2026年12月4日 梁の中心線上の × は色ごとに数える（下階柱と追加の穴は同じ形。CenterCrossGroups）。
        // 中心線との差は梁幅の数％（作図の誤差）まで許す。
        double ctol = Math.Max(bw * 0.03, Real(2));
        bool OnCenter(CPoint p) => Beams.Any(r => r.Contains(p, tol) &&
            Math.Abs(r.Horizontal ? p.Y - (r.Y1 + r.Y2) / 2 : p.X - (r.X1 + r.X2) / 2) <= ctol);
        var crossInfo = colors.Where(c => c != beam.c && c != pillarColor).Select(c =>
        {
            var crosses = Crosses(_d.Sens.Where(s => s.Color == c && !s.IsH && !s.IsV && s.Len <= Real(800)).ToList());
            int on = crosses.Count(OnBeam);
            AddSupport(ColorRoles.DownPillar, c, on);
            // 純度：× のうち梁の上にある割合（ハッチング・網掛けの × が多い色は大きく割り引く）
            double pur = Purity(on, crosses.Count);
            SetPurity(ColorRoles.DownPillar, c, pur);
            return (c, score: on * pur, on, total: crosses.Count, center: crosses.Count(OnCenter));
        }).ToList();
        var crossCand = crossInfo.Where(x => x.on > 0).OrderByDescending(x => x.score).ToList();
        AddCandidates(ColorRoles.DownPillar, crossCand.Select(x => new Candidate(x.c, null, x.score, $"梁上の × {x.on}（全 × {x.total}）")));
        CenterCrossGroups = crossInfo.Where(x => x.center > 0).Select(x => new CrossGroup(x.c, x.center))
            .OrderByDescending(g => g.Count).ToList();
        // 2 組のときだけ判定：多い方が下階柱、少ない方が追加の穴（同数なら決められないので従来の判定に任せる）
        if (CenterCrossGroups.Count == 2 && CenterCrossGroups[0].Count != CenterCrossGroups[1].Count)
        {
            var big = CenterCrossGroups[0]; var small = CenterCrossGroups[1];
            AddRole(new Role(ColorRoles.DownPillar, big.Color, big.Count, small.Count,
                $"梁中心線上の × の色 2 組の多い方（{big.Count} 個。少ない方は追加の穴 lc{small.Color}）", null, PurityOf(ColorRoles.DownPillar, big.Color)));
            AddRole(new Role(ColorRoles.AddedHole, small.Color, small.Count, 0,
                $"梁中心線上の × の色 2 組の少ない方（{small.Count} 個。多い方は下階柱 lc{big.Color}）"));
        }
        else
        {
            if (crossCand.Count > 0 && crossCand[0].on >= 2)
            {
                var x = crossCand[0];
                AddRole(new Role("下階柱", x.c, x.score, crossCand.Skip(1).FirstOrDefault().score, $"梁上の × {x.on}（全 × {x.total}）", null, PurityOf(ColorRoles.DownPillar, x.c)));
            }
            else AddRole(new Role("下階柱", -1, 0, 0, "梁上の × なし"));
            AddRole(new Role(ColorRoles.AddedHole, -1, 0, 0,
                CenterCrossGroups.Count == 0 ? "梁中心線上の × なし" : $"梁中心線上の × の色が {CenterCrossGroups.Count} 組（2 組のときだけ判定）"));
        }

        // ---- 5) 連結：両端が梁に載る長い斜線（1m 以上）
        var ljCand = colors.Where(c => c != beam.c).Select(c =>
        {
            var diag = _d.Sens.Where(s => s.Color == c && !s.IsH && !s.IsV && s.Len >= Real(1000)).ToList();
            int both = diag.Count(s => OnBeam(s.A) && OnBeam(s.B));
            AddSupport(ColorRoles.Lianjie, c, both);
            // 斜線全体のうち両端が梁上の割合（寸法線・階段などの斜線を多く含む色は割り引く）
            double share = Purity(both, diag.Count);
            SetPurity(ColorRoles.Lianjie, c, share);
            return (c, score: both * share, both, total: diag.Count);
        }).Where(x => x.both >= 2).OrderByDescending(x => x.score).ToList();
        AddCandidates(ColorRoles.Lianjie, ljCand.Select(x => new Candidate(x.c, null, x.score, $"両端が梁上の斜線 {x.both}/{x.total}")));
        if (ljCand.Count > 0)
        {
            var x = ljCand[0];
            AddRole(new Role("連結", x.c, x.score, ljCand.Skip(1).FirstOrDefault().score, $"両端が梁上の斜線 {x.both}/{x.total}", null, PurityOf(ColorRoles.Lianjie, x.c)));
        }
        else AddRole(new Role("連結", -1, 0, 0, "両端が梁上の長い斜線なし"));

        // ---- 6) 柱符号文字：柱の近く（梁幅の数倍以内）にある短い文字が多い色
        if (PillarCenters.Count > 0)
        {
            double near = Real(1500);
            // 2026年11月29日 C1・C3-280 などの柱符号の書式に合う文字があれば、それだけで色を決める（解析もこの書式で文字を選ぶ）
            var mojis = _d.Mojis.Where(m => m.Text.Length is > 0 and <= 12 && m.Color >= MinColor && m.Color <= MaxColor).ToList();
            var labelMojis = mojis.Where(m => JwPillarLabel.IsPillarLabel(m.Text)).ToList();
            if (labelMojis.Count > 0) mojis = labelMojis;
            var txtCand = mojis.GroupBy(m => m.Color).Select(g =>
            {
                int n = g.Count(m => PillarCenters.Any(p => (p - m.At).Len <= near));
                return (c: g.Key, score: n * (n / (double)g.Count()), n, total: g.Count(), sample: string.Join(" ", g.Where(m => PillarCenters.Any(p => (p - m.At).Len <= near)).Select(m => m.Text).Distinct().Take(5)));
            }).Where(x => x.n >= 2).OrderByDescending(x => x.score).ToList();
            if (txtCand.Count > 0)
            {
                var x = txtCand[0];
                AddRole(new Role("柱符号", x.c, x.score, txtCand.Skip(1).FirstOrDefault().score, $"柱付近の文字 {x.n}/{x.total} 例: {x.sample}"));
            }
            else AddRole(new Role("柱符号", -1, 0, 0, "柱付近の文字なし"));
        }
        else AddRole(new Role("柱符号", -1, 0, 0, "柱なし"));
    }

    static double Median(IEnumerable<double> xs) => Pct(xs, 0.5);
}
