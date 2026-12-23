using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 连结（斜撑：BR8 或 VPL）的识别。
    ///
    /// 业务规则：
    ///   · 连结色的线两两配对成交叉的一组（×），一组两条线各生成一个连结（JwLianjieSingle），共用 GroupId。
    ///   · 连结线两端须落在梁与梁的接触点上，按「连结的识别方式」找接触：
    ///       CenterPoint：线端点与接触点重合（误差内）
    ///       OnBeam     ：线端点落在败方梁内，且与败方端部（延伸前）距离 ≤ 0.05
    ///   · 两端在胜方梁上确定连结孔/取付位置，长度 = 两端距离 × 比例 − 220（部件长度）。
    ///       BR8 中心法：一组两条长度差 ≤ 30 时取较短者；VPL 中心法：一组取较长者；OnBeam：同 BR8。
    ///   · 连结间隔判定：同一梁上相邻两个连结孔间距小于连结间隔时视为成对，前一个连结改用后一个孔。
    /// </summary>
    public partial class JwFileHandle
    {
        public List<JwLianjieSingle> LianjieSingles = new List<JwLianjieSingle>();

        /// <summary>连结孔 → 使用该孔的连结（及是起点还是终点），间隔判定时替换孔用</summary>
        private readonly Dictionary<JwHole, HoleOwnerInfo> _holeOwners = new Dictionary<JwHole, HoleOwnerInfo>();

        /// <summary>连结一端：取付点信息、孔、取付点坐标</summary>
        private readonly record struct LinkEnd(JwPointBeam? Pb, JwHole? Hole, double X, double Y)
        {
            public static readonly LinkEnd None = new LinkEnd(null, null, 0, 0);
            public bool IsComplete => Pb != null && Hole != null;
        }

        /// <summary>部件长度（连结长度 = 两端距离 − 部件长度）</summary>
        private const double LianjieFittingLength = 220;

        private JwLianjieSingle FailedLianjie() => new JwLianjieSingle(Drawing) { IsCreateSuccess = false };

        #region 连结的识别

        /// <summary>
        /// 2026年12月1日 実際に連結を識別できた解析方式（連結の線が無い・どちらの方式でも 0 件なら null）。
        /// </summary>
        public LianjieParsingMethod? LianjieMethodUsed { get; private set; }

        /// <summary>
        /// 2026年12月1日 連結の端点の描き方は図面によって 2 通り（梁端部／通り芯交点）ある。設定の方式で 1 件も
        /// 識別できなければ、もう一方の方式で識別し直す。どちらでも 0 件なら連結の識別を終える。
        /// </summary>
        private void ParseLianjie()
        {
            LianjieMethodUsed = null;
            _lianjieShiftBlocked.Clear();
            _lianjieShiftBlockedBeams.Clear();
            var pairs = CrossingLinePairFinder.Find(_lianjieSens.Select(ToXian).ToList())
                .Select(p => new JwChengduiXian { XianOne = p.First, XianTwo = p.Second, Xians = new List<JwXian> { p.First, p.Second } })
                .ToList();
            if (pairs.Count == 0) return;

            var configured = Drawing.Settings.LianjieParsingMethod;
            var other = configured == LianjieParsingMethod.CenterPoint ? LianjieParsingMethod.OnBeam : LianjieParsingMethod.CenterPoint;
            if (ParseLianjieBy(configured, pairs) > 0)
            {
                LianjieMethodUsed = configured;
                return;
            }

            ResetLianjieResults();
            int n = ParseLianjieBy(other, pairs);
            if (n > 0)
            {
                LianjieMethodUsed = other;
                SendMsg($"連結の線 {pairs.Count}組を「{LianjieMethodLabel(configured)}」では識別できないため、「{LianjieMethodLabel(other)}」で識別しました（連結 {n}件）");
                Log.Info("連結：{Configured} で 0 件のため {Other} で識別 → {Count}件 file={File}", configured, other, n, LogFileName);
                return;
            }

            ResetLianjieResults();
            SendMsg($"連結の線 {pairs.Count}組が見つかりましたが、どちらの解析方式（梁端部・通り芯交点）でも連結を識別できません");
            Log.Warn("連結：線 {Pairs}組をどちらの方式でも識別できない file={File}", pairs.Count, LogFileName);
        }

        private static string LianjieMethodLabel(LianjieParsingMethod m) => m == LianjieParsingMethod.CenterPoint ? "通り芯交点" : "梁端部";

        /// <summary>
        /// 0 件だった方式の途中結果を取り消す（梁端部方式では片側だけ作った連結穴が梁に残ることがある）。
        /// </summary>
        private void ResetLianjieResults()
        {
            LianjieSingles.Clear();
            _holeOwners.Clear();
            _lianjieShiftBlocked.Clear();
            _lianjieShiftBlockedBeams.Clear();
            foreach (var beam in _tempBeams.Concat(Beams).Distinct())
                beam.Holes?.RemoveAll(h => h != null && h.FirstCreateFrom == HoleCreateFrom.Lianjie);
        }

        /// <summary>方式 method で連結を識別し、識別できた件数を返す。</summary>
        private int ParseLianjieBy(LianjieParsingMethod method, List<JwChengduiXian> pairs)
        {
            bool isBr8 = Drawing.Settings.LjCompentType == LianjieCompentType.BR8;
            Func<JwXian, JwLianjieSingle>? build;
            bool useLongerOfPair = false;
            switch (method)
            {
                case LianjieParsingMethod.CenterPoint when isBr8:
                    build = BuildBr8CenterLianjie;
                    break;
                case LianjieParsingMethod.CenterPoint:
                    build = BuildVplCenterLianjie;
                    useLongerOfPair = true;
                    break;
                case LianjieParsingMethod.OnBeam:
                    build = BuildOnBeamLianjie;
                    break;
                default:
                    return 0;
            }

            CollectLinkedTouches(method, pairs);
            foreach (var pair in pairs)
            {
                pair.GroupId = Guid.NewGuid().ToString();
                AddLianjiePair(pair, build, useLongerOfPair);
            }
            return LianjieSingles.Count;
        }

        private void AddLianjiePair(JwChengduiXian pair, Func<JwXian, JwLianjieSingle> build, bool useLongerOfPair)
        {
            var first = build(pair.XianOne);
            if (first.IsCreateSuccess)
            {
                first.GroupId = pair.GroupId;
                LianjieSingles.Add(first);
            }
            var second = build(pair.XianTwo);
            if (second.IsCreateSuccess)
            {
                second.GroupId = pair.GroupId;
                LianjieSingles.Add(second);
            }

            if (useLongerOfPair)
            {
                double max = 0;
                if (first.IsCreateSuccess) max = Math.Max(max, first.Length);
                if (second.IsCreateSuccess) max = Math.Max(max, second.Length);
                first.Length = max;
                second.Length = max;
            }
            else if (Math.Abs(second.Length - first.Length) <= 30)
            {
                var min = Math.Min(second.Length, first.Length);
                second.Length = min;
                first.Length = min;
            }
        }

        private double LianjieLength(JWPoint a, JWPoint b) =>
            Math.Round(Math.Round(JwExtend.Distance(a, b), 1) * Drawing.Scale - LianjieFittingLength, 0);

        #endregion

        #region 中心法（端点 = 接触点）

        /// <summary>
        /// BR8 中心法：在两端接触点的 G 孔旁追加连结孔。
        /// 暂时缺少对 *4*2 的判断。
        /// </summary>
        private JwLianjieSingle BuildBr8CenterLianjie(JwXian xian)
        {
            xian.Reorder(); // 按照 x 排序
            var result = new JwLianjieSingle(Drawing) { IsCreateSuccess = false };
            var startTouch = Touchs.FirstOrDefault(t => xian.Pone.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
            if (startTouch == null) return result;
            var endTouch = Touchs.FirstOrDefault(t => xian.Ptwo.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
            if (endTouch == null) return result;

            // 2026年12月10日 取付点离胜方中心线的距离（halfSpacing）、离败方孔组中心的距离（shift）按两端各自的胜方・败方宽度取值。
            // 100/100 时与原来相同（EllipseSpacing/2、84）。
            double halfSpacing = SideOffsetOf(startTouch);
            // 2026年12月16日 基准（anchor）：两侧败方 100／200 时为 200 侧的接触，从它的中心线量起
            var (anchor, alongMm, other) = ResolveAlong(startTouch, CenterLineTouch(startTouch, xian.Ptwo));
            double shift = alongMm / Drawing.Scale;
            double offset84 = shift;

            // 起点
            double startX, startY;
            JwHole startHole;
            var startWinner = startTouch.WinnerBeam;
            if (startWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                bool above = xian.Ptwo.Y > startWinner.Center;
                startX = anchor.JieChuPoint.X + shift;
                startY = above ? startWinner.Center + halfSpacing : startWinner.Center - halfSpacing;
                result.StartPosition = above ? LianjiePosition.Up : LianjiePosition.Down;
                startHole = AppendLianjieHole(startTouch, anchor, other != null, alongMm, before: false, resetPaired: true, out double moved);
                startX += moved;
            }
            else
            {
                startX = startTouch.JieChuPoint.X + halfSpacing;
                double moved;
                if (xian.Ptwo.Y > xian.Pone.Y)
                {
                    startY = anchor.LoserBeam.Center + offset84;
                    startTouch.JwHoleG.HasBhLinkHole = true;
                    startHole = AppendLianjieHole(startTouch, anchor, other != null, alongMm, before: false, resetPaired: true, out moved);
                }
                else
                {
                    startY = anchor.LoserBeam.Center - shift;
                    startTouch.JwHoleG.HasPreLinkHole = true;
                    startHole = AppendLianjieHole(startTouch, anchor, other != null, alongMm, before: true, resetPaired: false, out moved);
                }
                startY += moved;
            }

            // 终点
            double startSide = halfSpacing;
            halfSpacing = SideOffsetOf(endTouch);
            (anchor, alongMm, other) = ResolveAlong(endTouch, CenterLineTouch(endTouch, xian.Pone));
            shift = offset84 = alongMm / Drawing.Scale;
            double endX, endY;
            JwHole endHole;
            var endWinner = endTouch.WinnerBeam;
            if (endWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                bool above = xian.Pone.Y > endWinner.Center;
                endY = above ? endWinner.Center + halfSpacing : endWinner.Center - halfSpacing;
                result.EndPosition = above ? LianjiePosition.Up : LianjiePosition.Down;
                endX = anchor.LoserBeam.Center - offset84; // 垂直梁左侧
                endTouch.JwHoleG.HasPreLinkHole = true;
                endHole = AppendLianjieHole(endTouch, anchor, other != null, alongMm, before: true, resetPaired: true, out double moved);
                endX += moved;
            }
            else
            {
                endX = endWinner.Center - halfSpacing;
                result.EndPosition = LianjiePosition.Left;
                double moved;
                if (xian.Pone.Y > xian.Ptwo.Y)
                {
                    endY = anchor.LoserBeam.Center + shift;
                    endHole = AppendLianjieHole(endTouch, anchor, other != null, alongMm, before: false, resetPaired: true, out moved);
                }
                else
                {
                    endY = anchor.LoserBeam.Center - shift;
                    endTouch.JwHoleG.HasPreLinkHole = true;
                    endHole = AppendLianjieHole(endTouch, anchor, other != null, alongMm, before: true, resetPaired: true, out moved);
                }
                endY += moved;
            }

            result.Start = new JwPointBeam(Drawing) { RealPoint = new JWPoint(startX, startY), Hole = startHole, HasChange = false, Position = result.StartPosition, SideOffset = startSide * Drawing.Scale };
            _holeOwners.Add(startHole, new HoleOwnerInfo { IsStart = true, Lianjie = result });
            result.StartHoleOriginal = result.StartHole = startHole;

            result.End = new JwPointBeam(Drawing) { RealPoint = new JWPoint(endX, endY), Hole = endHole, HasChange = false, Position = result.EndPosition, SideOffset = halfSpacing * Drawing.Scale };
            result.EndHoleOriginal = result.EndHole = endHole;
            _holeOwners.Add(endHole, new HoleOwnerInfo { IsStart = false, Lianjie = result });

            result.IsCreateSuccess = true;
            result.Length = LianjieLength(result.Start.RealPoint, result.End.RealPoint);
            result.YAdd = xian.Ptwo.Y > xian.Pone.Y;
            return result;
        }

        /// <summary>2026年12月10日 BR8 取付点离胜方中心线的距离（图面单位），按该接触的胜方・败方宽度。</summary>
        private double SideOffsetOf(JwTouch touch) =>
            Drawing.Settings.Rules.LianjieSideMm(touch.WinnerBeam?.WidthType, touch.LoserBeam?.WidthType) / Drawing.Scale;

        /// <summary>2026年12月16日 有连结线的接触（按线所在的一侧），「200 侧是否有连结」的判定用。</summary>
        private readonly HashSet<JwTouch> _linkedTouches = new();

        private void CollectLinkedTouches(LianjieParsingMethod method, List<JwChengduiXian> pairs)
        {
            _linkedTouches.Clear();
            foreach (var line in pairs.SelectMany(p => new[] { p.XianOne, p.XianTwo }))
            {
                if (line?.Pone == null || line.Ptwo == null) continue;
                JwTouch? a, b;
                if (method == LianjieParsingMethod.CenterPoint)
                {
                    a = Touchs.FirstOrDefault(t => line.Pone.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
                    b = Touchs.FirstOrDefault(t => line.Ptwo.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
                    if (a != null) a = CenterLineTouch(a, line.Ptwo);
                    if (b != null) b = CenterLineTouch(b, line.Pone);
                }
                else
                {
                    a = FindTouchForPoint(line.Pone);
                    b = FindTouchForPoint(line.Ptwo);
                }
                if (a == null || b == null) continue; // 两端都有接触才会成为连结
                _linkedTouches.Add(a);
                _linkedTouches.Add(b);
            }
        }

        /// <summary>
        /// 2026年12月16日 同一胜方、同一接触位置上，败方在对侧的接触（没有则为 null）。
        /// 「同一位置」= 两侧败方中心线的差不到 toleranceMm；有多个时取最近的。
        /// 胜方用登记接触时的 ParentBeamId 比较：切断后 WinnerBeam 会换成子梁，两侧可能不同。
        /// </summary>
        private JwTouch? OppositeTouch(JwTouch touch, double toleranceMm)
        {
            TaggDirect? opposite = touch.JwBeamVertical?.Position switch
            {
                TaggDirect.Up => TaggDirect.Down,
                TaggDirect.Down => TaggDirect.Up,
                TaggDirect.Left => TaggDirect.Right,
                TaggDirect.Right => TaggDirect.Left,
                _ => null,
            };
            if (opposite == null) return null;
            double tolerance = toleranceMm / Drawing.Scale;
            return Touchs.Where(t => t.JwBeamVertical?.ParentBeamId == touch.JwBeamVertical!.ParentBeamId
                                     && t.JwBeamVertical?.Position == opposite
                                     && Math.Abs(t.BFCenter - touch.BFCenter) < tolerance)
                         .OrderBy(t => Math.Abs(t.BFCenter - touch.BFCenter))
                         .FirstOrDefault();
        }

        /// <summary>
        /// 2026年12月16日 中心法：两侧败方的接触点坐标相同，按线的另一端（other）在胜方的哪一侧选出线所在一侧的接触。
        /// 对侧没有败方时就是 touch 本身。
        /// </summary>
        private JwTouch CenterLineTouch(JwTouch touch, JWPoint other)
        {
            var winner = touch.WinnerBeam;
            var side = winner.DirectionType == BeamDirectionType.Horizontal
                ? (other.Y > winner.Center ? TaggDirect.Up : TaggDirect.Down)
                : (other.X > winner.Center ? TaggDirect.Right : TaggDirect.Left);
            if (touch.JwBeamVertical?.Position == side) return touch;
            // 这里是找线端点所在的接触，用与 IsEqualsWithError 相同的固定误差（10mm），不随设置变化
            var opposite = OppositeTouch(touch, 10);
            return opposite?.JwBeamVertical?.Position == side ? opposite : touch;
        }

        /// <summary>
        /// 2026年12月10日 BR8 连结孔・取付点离败方孔组中心（G 孔）的距离（mm），按该接触的胜方・败方宽度。
        /// 2026年12月16日 同一位置两侧都有败方且宽度为 100 和 200 时，以败方 200 的值为优先。只有 100 侧有连结线时，
        /// 按「連結の設定」的 LianjieOpposite200Always 决定（true = 也用 200 的值，false = 用 100 的值）。
        /// 使用 200 的值时，两侧都以败方 200 的中心线为基准（Anchor = 200 侧的接触），中心错开时孔也对齐成一排。
        /// lineTouch：连结线所在一侧的接触（中心法时可能与 touch 不同）。
        /// Other：使用 200 的值时为 100 侧的接触，其他情况为 null。
        /// </summary>
        private (JwTouch Anchor, double AlongMm, JwTouch? Other) ResolveAlong(JwTouch touch, JwTouch lineTouch)
        {
            var winnerType = touch.WinnerBeam?.WidthType;
            var opposite = OppositeTouch(lineTouch, Drawing.Settings.Rules.LianjieSamePositionTolerance);
            if (opposite?.LoserBeam == null || lineTouch.LoserBeam == null
                || opposite.LoserBeam.WidthType == lineTouch.LoserBeam.WidthType)
                return (touch, Drawing.Settings.Rules.LianjieAlongMm(winnerType, (lineTouch.LoserBeam ?? touch.LoserBeam)?.WidthType), null);

            bool lineIs200 = lineTouch.LoserBeam.WidthType == BeamWidthType.W200;
            bool use200 = lineIs200
                          || Drawing.Settings.Rules.LianjieOpposite200Always
                          || _linkedTouches.Contains(opposite);
            if (!use200) return (lineTouch, Drawing.Settings.Rules.LianjieAlongMm(winnerType, BeamWidthType.W100), null);
            double along200 = Drawing.Settings.Rules.LianjieAlongMm(winnerType, BeamWidthType.W200);
            return lineIs200 ? (lineTouch, along200, opposite) : (opposite, along200, lineTouch);
        }

        /// <summary>
        /// 2026年12月10日 连结（BR8）端点孔的上下孔距 mm：胜方为 200 时 = 2 × 取付点离胜方中心线的距离（默认 156 = ±78），
        /// 使孔与端点重合；胜方为 100 时与原来相同（EllipseSpacing = 56）。只有这一类孔受影响。
        /// </summary>
        private double LianjiePairPitch(JwTouch touch) =>
            touch.WinnerBeam?.WidthType == BeamWidthType.W200
                ? 2 * Drawing.Settings.Rules.LianjieSideMm(touch.WinnerBeam.WidthType, touch.LoserBeam?.WidthType)
                : JwConstants.EllipseSpacing;

        /// <summary>
        /// 在基准接触（anchor，通常就是 touch）的 G 孔的前/后追加连结孔并挂到胜方梁；胜方梁已被切断时，同时挂到包含该孔的子梁上。
        /// </summary>
        private JwHole AppendLianjieHole(JwTouch touch, JwTouch anchor, bool onAnchorCenter, double alongMm, bool before, bool resetPaired, out double shift)
        {
            var winner = touch.WinnerBeam;
            var hole = anchor.JwHoleG.AppendHole(before, winner, alongMm);
            double gCenter = winner.DirectionType == BeamDirectionType.Horizontal ? anchor.JwHoleG.Location.X : anchor.JwHoleG.Location.Y;
            if (onAnchorCenter)
            {
                // 两侧败方中心相差很小时 G 孔会合并成一个（位置是先登记的一侧），所以直接从败方 200 的中心线计算
                gCenter = anchor.LoserBeam.Center;
                double along = gCenter + (before ? -1 : 1) * alongMm / Drawing.Scale;
                hole.HoleCenter = along;
                hole.Location = hole.LocationCenter = winner.DirectionType == BeamDirectionType.Horizontal
                    ? new JWPoint(along, hole.Location.Y)
                    : new JWPoint(hole.Location.X, along);
            }
            hole.PairPitch = LianjiePairPitch(touch);
            shift = ShiftPastNearPillarHole(touch, gCenter, hole, alongMm, before);
            hole.Beam = winner;
            if (resetPaired) hole.IsPairedChanged = false;
            winner.Holes.Add(hole);

            if (winner.IsParentBeam)
            {
                var child = Beams
                    .Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == winner.Id)
                    .FirstOrDefault(t => t.Contains(hole.Location));
                if (child != null)
                {
                    hole.Beam = child;
                    child.Holes.Add(hole);
                }
            }
            return hole;
        }

        /// <summary>
        /// 2026年12月1日 连結孔の移動先が梁の範囲外になるため移動しなかった箇所（解析終了時に要確認として通知）。
        /// </summary>
        private readonly List<string> _lianjieShiftBlocked = new();

        /// <summary>2026年12月1日 同じ箇所の梁（自動解析の過程の表示で、要確認の梁を縮図上に示す）。</summary>
        private readonly List<JwBeam> _lianjieShiftBlockedBeams = new();
        public IReadOnlyList<JwBeam> LianjieShiftBlockedBeams => _lianjieShiftBlockedBeams;

        /// <summary>
        /// 2026年12月1日 连结孔默认在接触中心（G 孔）± 84。若连结打孔一侧（往前或往后）有柱（K 柱・下階柱）孔组，
        /// 且其中心与接触中心的距离小于 84×2，两组孔会重叠：此时连结孔改为以柱孔组中心为基准，往同一方向 ± 84。
        /// （BG10B：K 柱，往后；JJ7+310：下階柱，往前。原来只认 K 柱，下階柱的情况未处理）
        /// 移动后超出所在梁（被切断时为所在的子梁）的范围时不移动，作为要確認通知。
        /// 返回连结孔沿梁方向的移动量（图面单位，未移动为 0），连结取付点需同样移动。
        /// </summary>
        private double ShiftPastNearPillarHole(JwTouch touch, double gCenter, JwHole hole, double alongMm, bool before)
        {
            var winner = touch.WinnerBeam;
            bool horizontal = winner.DirectionType == BeamDirectionType.Horizontal;
            double Along(JwHole h) => horizontal ? h.Location.X : h.Location.Y;

            double offset = JwConstants.PianchaLianjieValue / Drawing.Scale;
            // 2026年12月10日 判定范围 = 连结孔的距离 + 84（100 败方：84 + 84 = 168，与原来相同；200 败方：134 + 84）。
            // 外挪量仍为 84（暂时与 100 相同的标准）。
            double limit = alongMm / Drawing.Scale + offset;
            double dir = before ? -1 : 1;

            var candidates = winner.Holes.AsEnumerable();
            if (winner.IsParentBeam)
            {
                candidates = candidates.Concat(Beams
                    .Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == winner.Id)
                    .SelectMany(t => t.Holes));
            }
            var pillar = candidates
                .Where(h => h != null && h.Location != null && h.IsMachining
                            && (h.FirstCreateFrom == HoleCreateFrom.Pillar || h.FirstCreateFrom == HoleCreateFrom.DownPillar))
                .Select(h => new { Hole = h, Dist = dir * (Along(h) - gCenter) })
                .Where(t => t.Dist > 0.001 && t.Dist < limit)
                .OrderBy(t => t.Dist)
                .FirstOrDefault();
            if (pillar == null) return 0;

            double newCenter = Along(pillar.Hole) + dir * offset;
            var newPoint = horizontal ? new JWPoint(newCenter, hole.Location.Y) : new JWPoint(hole.Location.X, newCenter);

            // 移動先は元の位置と同じ梁（切断されている場合は同じ子梁）の範囲内であること
            var segment = winner;
            if (winner.IsParentBeam)
            {
                segment = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == winner.Id)
                               .FirstOrDefault(t => t.Contains(hole.Location)) ?? winner;
            }
            if (!segment.Contains(newPoint))
            {
                double sc = Drawing.Scale;
                _lianjieShiftBlockedBeams.Add(segment);
                _lianjieShiftBlocked.Add($"{(string.IsNullOrEmpty(segment.BeamCode) ? "（梁番号なし）" : segment.BeamCode)}");
                Log.Warn("連結穴の移動先が梁の範囲外のため移動しない 梁={Beam} 連結穴={Hole} 柱={Pillar} 移動先={New} file={File}",
                    segment.BeamCode, Math.Round(hole.HoleCenter * sc, 1), Math.Round(Along(pillar.Hole) * sc, 1), Math.Round(newCenter * sc, 1), LogFileName);
                return 0;
            }

            double delta = newCenter - hole.HoleCenter;
            hole.HoleCenter = newCenter;
            hole.Location = hole.LocationCenter = newPoint;
            return delta;
        }

        /// <summary>
        /// VPL 中心法：不额外打孔，取付点从胜方中心线缩进 (梁宽/2 + G 间距 + G 距端 + 孔径)，沿败方方向偏移 VPL 部件宽度。
        /// </summary>
        private JwLianjieSingle BuildVplCenterLianjie(JwXian xian)
        {
            double vplWidth = JwConstants.VPLCompentWidth / Drawing.Scale;

            xian.Reorder(); // 按照 x 排序
            var result = new JwLianjieSingle(Drawing) { IsCreateSuccess = false };
            var startTouch = Touchs.FirstOrDefault(t => xian.Pone.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
            if (startTouch == null) return result;
            var endTouch = Touchs.FirstOrDefault(t => xian.Ptwo.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
            if (endTouch == null) return result;

            bool rising = xian.Ptwo.Y > xian.Pone.Y;

            // 起点
            double startX, startY;
            var startWinner = startTouch.WinnerBeam;
            double inset = VplInset(startWinner);
            if (startWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                startX = startTouch.JieChuPoint.X + vplWidth;
                startY = rising ? startWinner.Center + inset : startWinner.Center - inset;
                result.VPLStartPosition = rising ? BeamEndPosition.下右 : BeamEndPosition.上右;
                result.StartPosition = LianjiePosition.Right;
            }
            else
            {
                startX = startWinner.Center + inset;
                startY = rising ? startTouch.LoserBeam.Center + vplWidth : startTouch.LoserBeam.Center - vplWidth;
                result.StartPosition = rising ? LianjiePosition.Up : LianjiePosition.Down;
                result.VPLStartPosition = rising ? BeamEndPosition.左上 : BeamEndPosition.左下;
            }

            // 终点
            double endX, endY;
            var endWinner = endTouch.WinnerBeam;
            inset = VplInset(endWinner);
            if (endWinner.DirectionType == BeamDirectionType.Horizontal)
            {
                endX = endTouch.LoserBeam.Center - vplWidth;
                result.EndPosition = LianjiePosition.Left;
                endY = rising ? endWinner.Center - inset : endWinner.Center + inset;
                result.VPLEndPosition = rising ? BeamEndPosition.上左 : BeamEndPosition.下左;
            }
            else
            {
                endX = endWinner.Center - inset;
                if (rising)
                {
                    endY = endTouch.JieChuPoint.Y - vplWidth;
                    result.EndPosition = LianjiePosition.Down;
                    result.VPLEndPosition = BeamEndPosition.右下;
                }
                else
                {
                    endY = endTouch.JieChuPoint.Y + vplWidth;
                    result.StartPosition = LianjiePosition.Up; // 注意：原实现此处设置的是 StartPosition（疑似应为 EndPosition），为保持结果不变未修改
                    result.VPLEndPosition = BeamEndPosition.右上;
                }
            }

            result.Start = new JwPointBeam(Drawing) { RealPoint = new JWPoint(startX, startY), Hole = null, HasChange = false, Position = result.StartPosition };
            result.Start.RealPointOriginal = result.Start.RealPoint;
            result.End = new JwPointBeam(Drawing) { RealPoint = new JWPoint(endX, endY), Hole = null, HasChange = false, Position = result.EndPosition };
            result.End.RealPointOriginal = result.End.RealPoint;

            result.IsCreateSuccess = true;
            result.Length = LianjieLength(result.Start.RealPoint, result.End.RealPoint);
            result.YAdd = rising;
            return result;
        }

        #endregion

        #region 梁上法（端点 = 败方梁的端部）

        private JwLianjieSingle BuildOnBeamLianjie(JwXian xian)
        {
            try
            {
                if (xian == null) return FailedLianjie();
                try { xian.Reorder(); }
                catch (Exception ex) { Suppressed("連結の識別", ex, "Reorder"); }

                var first = xian.Pone;
                var last = xian.Ptwo;
                if (first == null || last == null) return FailedLianjie();

                var startTouch = FindTouchForPoint(first);
                var endTouch = FindTouchForPoint(last);
                if (startTouch == null || endTouch == null) return FailedLianjie();

                bool isBr8 = Drawing.Settings.LjCompentType == LianjieCompentType.BR8;
                var start = isBr8 ? BuildBr8End(first, startTouch, true) : BuildVplEnd(first, startTouch, true);
                var end = isBr8 ? BuildBr8End(last, endTouch, false) : BuildVplEnd(last, endTouch, false);
                if (!start.IsComplete || !end.IsComplete) return FailedLianjie();

                return BuildLianjieFromEnds(start, end, isVpl: !isBr8);
            }
            catch (Exception ex)
            {
                Suppressed("連結の識別", ex, $"line=({xian?.Pone?.X},{xian?.Pone?.Y})-({xian?.Ptwo?.X},{xian?.Ptwo?.Y})");
                return FailedLianjie();
            }
        }

        /// <summary>端点落在败方梁内，且与败方端部（延伸前）的距离 ≤ 0.05 的接触</summary>
        private JwTouch? FindTouchForPoint(JWPoint pt)
        {
            foreach (var touch in Touchs)
            {
                try
                {
                    if (touch?.LoserBeam == null || !touch.LoserBeam.ContainShenglue(pt)) continue;
                    var vertical = touch.JwBeamVertical;
                    if (vertical == null || double.IsNaN(vertical.InitialLoser)) continue;
                    double along = Math.Round(vertical.IsShuipingLoser ? pt.X : pt.Y, 2);
                    if (Math.Abs(vertical.InitialLoser - along) <= 0.05) return touch;
                }
                catch (Exception ex)
                {
                    Suppressed("接触点の検索", ex, $"pt=({pt.X},{pt.Y})");
                }
            }
            return null;
        }

        private JwLianjieSingle BuildLianjieFromEnds(LinkEnd start, LinkEnd end, bool isVpl)
        {
            try
            {
                var lj = new JwLianjieSingle(Drawing)
                {
                    Start = start.Pb,
                    End = end.Pb,
                    StartPosition = start.Pb!.Position,
                    EndPosition = end.Pb!.Position,
                    StartHole = start.Hole,
                    EndHole = end.Hole,
                    StartHoleOriginal = start.Hole,
                    EndHoleOriginal = end.Hole,
                    IsCreateSuccess = true
                };

                if (!isVpl)
                {
                    start.Pb.Hole = start.Hole;
                    end.Pb.Hole = end.Hole;
                }
                start.Pb.RealPoint = start.Pb.RealPointOriginal = new JWPoint(start.X, start.Y);
                end.Pb.RealPoint = end.Pb.RealPointOriginal = new JWPoint(end.X, end.Y);

                if (!isVpl)
                {
                    _holeOwners.TryAdd(start.Hole!, new HoleOwnerInfo { IsStart = true, Lianjie = lj });
                    _holeOwners.TryAdd(end.Hole!, new HoleOwnerInfo { IsStart = false, Lianjie = lj });
                }

                try
                {
                    double dist = JwExtend.Distance(start.Pb.RealPoint, end.Pb.RealPoint);
                    if (double.IsNaN(dist) || double.IsInfinity(dist)) dist = 0;
                    double dl = Math.Round(dist, 1) * Drawing.Scale - LianjieFittingLength;
                    lj.Length = Math.Round(dl / 10.0) * 10; // 梁上法按 10mm 取整
                    if (isVpl)
                    {
                        lj.VPLEndPosition = end.Pb.VPLPosition;
                        lj.VPLStartPosition = start.Pb.VPLPosition;
                    }
                }
                catch (Exception ex)
                {
                    Suppressed("連結長さの計算", ex);
                    lj.Length = 0;
                }
                return lj;
            }
            catch (Exception ex)
            {
                Suppressed("連結の生成", ex);
                return FailedLianjie();
            }
        }

        /// <summary>
        /// BR8 一端：取付点在胜方梁中心线两侧（椭圆间距/2）；孔位以接触点为基准偏移，
        /// 若接触点外侧最近的非连结孔离败方中心 ≤ 168mm，则以该孔为基准。
        /// </summary>
        private LinkEnd BuildBr8End(JWPoint pt, JwTouch touch, bool isStart)
        {
            try
            {
                double scale = (Drawing.Scale == 0 || double.IsNaN(Drawing.Scale)) ? 1 : Drawing.Scale;
                // 2026年12月10日 按胜方・败方宽度取值（100/100 时与原来相同：EllipseSpacing/2、84、168）
                double sideMm = Drawing.Settings.Rules.LianjieSideMm(touch.WinnerBeam?.WidthType, touch.LoserBeam?.WidthType);
                // 2026年12月16日 两侧败方 100／200 时以 200 的值和中心线为优先
                var (anchor, alongMm, other) = ResolveAlong(touch, touch);
                double halfSpacing = sideMm / scale;
                double shift = alongMm / scale;
                double nearLimitMm = alongMm + JwConstants.PianchaLianjieValue;

                var pb = new JwPointBeam(Drawing, pt, touch, isStart) { SideOffset = sideMm };
                var winner = touch.WinnerBeam;
                if (winner == null) return new LinkEnd(pb, null, 0, 0);

                bool IsNearLoser(JwHole h) => Math.Abs(h.HoleCenter - anchor.BFCenter) * Drawing.Scale <= nearLimitMm;

                // 两侧败方中心错开时，这两个接触自身的 G 孔不作为基准孔（否则会从它再外挪一次）
                bool IsOwnTouchHole(JwHole h) => other != null && h.FirstCreateFrom == HoleCreateFrom.JieChu
                    && (Math.Abs(h.HoleCenter - anchor.BFCenter) * scale < 0.1 || Math.Abs(h.HoleCenter - other.BFCenter) * scale < 0.1);

                // 以柱（K柱・下階柱）孔组为基准时外挪 84（暂时与 100 相同的标准）；其他按败方宽度（84 / 134）
                double BaseOffset(JwHole? nearest) =>
                    nearest != null && IsNearLoser(nearest)
                    && (nearest.FirstCreateFrom == HoleCreateFrom.Pillar || nearest.FirstCreateFrom == HoleCreateFrom.DownPillar)
                        ? JwConstants.PianchaLianjieValue / scale
                        : shift;

                if (winner.DirectionType == BeamDirectionType.Horizontal)
                {
                    double center = winner.Center;
                    pb.Position = pt.Y > center ? LianjiePosition.Up : LianjiePosition.Down;
                    double y = center + (pb.Position == LianjiePosition.Up ? halfSpacing : -halfSpacing);

                    var nearest = winner.Holes?
                        .Where(h => h != null && h.FirstCreateFrom != HoleCreateFrom.Lianjie && !IsOwnTouchHole(h))
                        .Where(h => isStart ? h.HoleCenter > pt.X : h.HoleCenter < pt.X)
                        .OrderBy(h => h.HoleCenter * (isStart ? 1 : -1))
                        .FirstOrDefault();
                    double offset = (isStart ? 1 : -1) * BaseOffset(nearest);
                    double x = (nearest != null && IsNearLoser(nearest))
                        ? (nearest.Location?.X ?? anchor.JieChuPoint?.X ?? 0) + offset
                        : (anchor.JieChuPoint?.X ?? 0) + offset;

                    return new LinkEnd(pb, CreateLianjieHole(touch, x, center, isStart), x, y);
                }
                if (winner.DirectionType == BeamDirectionType.Vertical)
                {
                    double center = winner.Center;
                    pb.Position = isStart ? LianjiePosition.Right : LianjiePosition.Left;
                    double x = center + (isStart ? halfSpacing : -halfSpacing);

                    double loserCenter = touch.LoserBeam?.Center ?? double.NaN;
                    bool upward = pt.Y > loserCenter;
                    var nearest = winner.Holes?
                        .Where(h => h != null && h.FirstCreateFrom != HoleCreateFrom.Lianjie && !IsOwnTouchHole(h))
                        .Where(h => !double.IsNaN(loserCenter) && (upward ? h.HoleCenter > pt.Y : h.HoleCenter < pt.Y))
                        .OrderBy(h => h.HoleCenter * (upward ? 1 : -1))
                        .FirstOrDefault();
                    double offset = (upward ? 1 : -1) * BaseOffset(nearest);
                    double y = (nearest != null && IsNearLoser(nearest))
                        ? (nearest.Location?.Y ?? anchor.JieChuPoint?.Y ?? 0) + offset
                        : (anchor.JieChuPoint?.Y ?? 0) + offset;

                    return new LinkEnd(pb, CreateLianjieHole(touch, center, y, isStart), x, y);
                }
                return LinkEnd.None;
            }
            catch (Exception ex)
            {
                Suppressed("穴位置の計算", ex, $"pt=({pt?.X},{pt?.Y}) start={isStart}");
                return LinkEnd.None;
            }
        }

        /// <summary>
        /// VPL 取付点从胜方中心线的缩进量（图面单位）= 胜方半宽 + 间隙 + G 距端 + 孔距。
        /// 2026年12月1日 原来固定按 100mm 胜方（50 + 5 + 35 + 56 = 146）；200mm 胜方为 100 + 间隙 + 35 + 56。
        /// </summary>
        private double VplInset(JwBeam winner) =>
            (Drawing.Settings.WinnerGOffset(winner.WidthType) + JwConstants.Gjubian + JwConstants.Kongjing) / Drawing.Scale;

        /// <summary>
        /// VPL 一端：不打孔（返回占位孔），取付点从胜方中心线缩进，沿败方中心偏移 VPL 部件宽度。
        /// </summary>
        private LinkEnd BuildVplEnd(JWPoint pt, JwTouch touch, bool isStart)
        {
            try
            {
                double vplWidth = JwConstants.VPLCompentWidth / Drawing.Scale;

                var pb = new JwPointBeam(Drawing, pt, touch, isStart);
                var winner = touch.WinnerBeam;
                if (winner == null) return new LinkEnd(pb, null, 0, 0);
                double inset = VplInset(winner);
                var loser = touch.LoserBeam;
                if (loser == null) return new LinkEnd(pb, null, 0, 0);

                var placeholder = new JwHole(Drawing);
                double loserCenter = loser.Center;
                double winnerCenter = winner.Center;
                bool loserIsStart = touch.LoserIsStart;

                if (winner.DirectionType == BeamDirectionType.Horizontal)
                {
                    pb.Position = isStart ? LianjiePosition.Right : LianjiePosition.Left;
                    pb.VPLPosition = (isStart, loserIsStart) switch
                    {
                        (true, true) => BeamEndPosition.下右,
                        (true, false) => BeamEndPosition.上右,
                        (false, true) => BeamEndPosition.下左,
                        (false, false) => BeamEndPosition.上左,
                    };
                    double y = loserIsStart ? winnerCenter + inset : winnerCenter - inset;
                    double x = isStart ? loserCenter + vplWidth : loserCenter - vplWidth;
                    return new LinkEnd(pb, placeholder, x, y);
                }
                if (winner.DirectionType == BeamDirectionType.Vertical)
                {
                    bool upward = pt.Y > loserCenter;
                    pb.Position = upward ? LianjiePosition.Up : LianjiePosition.Down;
                    pb.VPLPosition = (loserIsStart, upward) switch
                    {
                        (true, true) => BeamEndPosition.左上,
                        (true, false) => BeamEndPosition.左下,
                        (false, true) => BeamEndPosition.右上,
                        (false, false) => BeamEndPosition.右下,
                    };
                    double y = upward ? loserCenter + vplWidth : loserCenter - vplWidth;
                    double x = loserIsStart ? winnerCenter + inset : winnerCenter - inset;
                    return new LinkEnd(pb, placeholder, x, y);
                }
                return LinkEnd.None;
            }
            catch (Exception ex)
            {
                Suppressed("穴位置の計算", ex, $"pt=({pt?.X},{pt?.Y}) start={isStart}");
                return LinkEnd.None;
            }
        }

        /// <summary>生成连结孔并挂到胜方梁（胜方已切断时挂到对应的子梁）</summary>
        private JwHole? CreateLianjieHole(JwTouch touch, double x, double y, bool isStart)
        {
            try
            {
                var hole = new JwHole(Drawing, x, y) { HoleCenter = touch.WinnerBeam?.DirectionType == BeamDirectionType.Horizontal ? x : y, PairPitch = LianjiePairPitch(touch) };
                var beam = touch.HasQiege ? (isStart ? touch.QiegeZu?.AJwBeam : touch.QiegeZu?.RJwBeam) : touch.WinnerBeam;
                if (beam == null) return hole;

                hole.Beam = beam;
                beam.Holes ??= new List<JwHole>();
                if (!beam.Holes.Contains(hole)) beam.Holes.Add(hole);
                return hole;
            }
            catch (Exception ex)
            {
                Suppressed("穴の生成", ex, $"({x},{y}) start={isStart}");
                return null;
            }
        }

        #endregion

        #region 连结间隔判定

        /// <summary>
        /// 同一梁上的连结孔按位置排序，相邻两孔间距（非 0）小于连结间隔时视为成对：
        /// 前一个孔标记为已替换，使用它的连结改用后一个孔。
        /// </summary>
        private void PairCloseLianjieHoles()
        {
            foreach (var beam in Beams)
            {
                beam.LianjieHolesCount = beam.Holes.Count(h => h.FirstCreateFrom == HoleCreateFrom.Lianjie);
            }

            foreach (var beam in Beams.Where(t => t.LianjieHolesCount > 1).ToList())
            {
                var lianjieHoles = beam.Holes.Where(h => h.FirstCreateFrom == HoleCreateFrom.Lianjie).ToList();
                foreach (var (replaced, partner) in FindHolePairs(lianjieHoles))
                {
                    if (!_holeOwners.TryGetValue(replaced, out var owner)) continue;

                    replaced.IsPairedChanged = true;
                    if (owner.IsStart)
                        owner.Lianjie.ReplaceStartHole(partner);
                    else
                        owner.Lianjie.ReplaceEndHole(partner);
                }
            }
        }

        private List<(JwHole A, JwHole B)> FindHolePairs(List<JwHole> holes)
        {
            var result = new List<(JwHole, JwHole)>();
            if (holes.Count < 2) return result;

            double threshold = Math.Round(JwConstants.LianjieSpacing / Drawing.Scale, 2);
            var ordered = holes.OrderBy(h => h.HoleCenter).ToList();
            for (int i = 0; i < ordered.Count - 1; i++)
            {
                var h1 = ordered[i];
                var h2 = ordered[i + 1];
                double diff = Math.Abs(h2.HoleCenter - h1.HoleCenter);
                if (diff != 0 && diff < threshold)
                {
                    h1.PairedHole = h2;
                    h2.PairedHole = h1;
                    result.Add((h1, h2));
                }
            }
            return result;
        }

        #endregion
    }
}
