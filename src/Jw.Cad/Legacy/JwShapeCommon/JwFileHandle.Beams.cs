using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 梁的识别与梁之间的接触。
    ///
    /// 业务规则：
    ///   1) 梁色的线去重、合并重叠线后，四条线围成的矩形即一根梁（JwBeam），方向为水平或垂直。
    ///   2) 梁端部顶在另一根梁侧面时构成"接触"：被顶的为胜方（贯通），顶上去的为败方。
    ///      水平梁按中心线分组，查找上方/下方在间隙（JwJianxi）以内的垂直梁；
    ///      垂直梁按中心线分组，查找左侧/右侧在间隙以内的水平梁。
    ///   3) 每处接触：败方端部延伸到胜方中心线；胜方在接触点打孔（JieChu）、败方端部打 G 孔（JieChuG）；
    ///      败方该端记为 G 端；接触点生成 BG 部材（朝败方一侧）与对侧的 B 部材。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>识别出的矩形（每个对应一根梁）</summary>
        public List<JWMian> Mians { get; set; } = new List<JWMian>();

        /// <summary>梁色线去重后的结果</summary>
        public List<JwwHelper.JwwSen> QuchongSenlst = new List<JwwHelper.JwwSen>();

        /// <summary>合并重叠线后的梁线</summary>
        private List<JwXian> _beamXians = new List<JwXian>();

        /// <summary>已识别的所有点（决定画布范围）</summary>
        public List<JWPoint> JwAllPoints = new List<JWPoint>();

        /// <summary>由矩形生成的梁（未切断）。切断后的结果见 Beams。</summary>
        public List<JwBeam> _tempBeams = new List<JwBeam>();

        /// <summary>最终的梁（切断梁的子梁 + 未切断的梁），在「切断梁の生成」步骤填充</summary>
        public List<JwBeam> Beams = new List<JwBeam>();

        public List<JwBeam> HorizontalBeams = new List<JwBeam>();

        public List<JwBeam> VerticalBeams = new List<JwBeam>();

        public int BeamsCount = 0;

        public int HorizontalBeamsCount = 0;

        public int VerticalBeamsCount = 0;

        public List<double> RowsPointY { get; set; } = new List<double>();

        public List<double> ColumnPointX { get; set; } = new List<double>();

        /// <summary>是否识别到梁</summary>
        public bool HasBeam = false;

        /// <summary>梁与梁的接触</summary>
        public List<JwTouch> Touchs = new List<JwTouch>();

        /// <summary>垂直梁的中心 X（柱方向判定用）</summary>
        private readonly List<double> _verticalBeamCenters = new List<double>();

        /// <summary>水平梁的中心 Y（柱方向判定用）</summary>
        private readonly List<double> _horizontalBeamCenters = new List<double>();

        #region 梁线 → 矩形 → 梁

        /// <summary>
        /// 梁线 → 梁；同时把柱色的线转换为线段（柱的绘制方式为「线」时使用）。
        /// 2024年9月23日 需要处理重叠线，取合并
        /// </summary>
        private void BuildBeamsFromLines()
        {
            if (_beamSens.Count > 0)
            {
                QuchongSenlst = _beamSens.Distinct(new JwSenComparint()).ToList();
                var lines = QuchongSenlst.Select(ToXian).ToList();
                _beamXians = MergeOverlappingLines(lines).Distinct(new JwXianComparint()).ToList();

                FindRectangles(_beamXians);
                if (Mians.Count > 0)
                {
                    CreateBeamsFromRectangles();
                }
            }

            PillarXians.AddRange(_pillarSens.Select(ToXian));
        }

        /// <summary>
        /// 合并重叠的线：与后面任一条重叠的线以合并结果代替（与多条重叠时各产生一条合并线），
        /// 没有重叠且未被合并过的线原样保留。保留下来的线的端点计入画布范围。
        /// 线不超过 2 条时不处理。
        /// </summary>
        private List<JwXian> MergeOverlappingLines(List<JwXian> lines)
        {
            if (lines.Count <= 2) return lines;

            var result = new List<JwXian>();
            void Keep(JwXian line)
            {
                result.Add(line);
                JwAllPoints.AddRange(line.GetXianPoints());
            }

            for (var i = 0; i < lines.Count; i++)
            {
                bool merged = false;
                for (var j = i + 1; j < lines.Count; j++)
                {
                    if (lines[i].OverlapsWith(lines[j]))
                    {
                        merged = true;
                        Keep(lines[i].Merge(lines[j]));
                    }
                }
                if (!merged && !lines[i].IsMerge)
                {
                    Keep(lines[i]);
                }
            }
            return result;
        }

        private void CreateBeamsFromRectangles()
        {
            Beams = new List<JwBeam>();
            _tempBeams = new List<JwBeam>();
            var unknown = new List<JwBeam>();
            foreach (var mian in Mians)
            {
                var beam = new JwBeam(Drawing, mian, true);
                // 2026年12月1日 梁の幅は 100 / 200 の 2 種類。どちらでもない幅の矩形（隣り合う梁の線どうしで囲まれた矩形など）は梁にしない。
                // 幅 0 の退化矩形は従来どおり（「退化矩形を除外」の設定に従う）。
                if (Drawing.Settings.Rules.ExcludeUnknownWidthBeams && beam.SectionWidth > 0 && !JwConstants.IsKnownBeamWidth(beam.SectionWidth))
                {
                    unknown.Add(beam);
                    continue;
                }
                if (beam.DirectionType == BeamDirectionType.Horizontal)
                    _horizontalBeamCenters.Add(beam.Center);
                else if (beam.DirectionType == BeamDirectionType.Vertical)
                    _verticalBeamCenters.Add(beam.Center);
                _tempBeams.Add(beam);
            }

            if (unknown.Count > 0)
            {
                string ws = string.Join(", ", unknown.Select(b => b.SectionWidth).Distinct().OrderBy(w => w).Select(w => w.ToString("0.#")));
                Log.Warn("幅が 100/200 でない矩形を梁から除外 {Widths} ({Count}個) file={File}", ws, unknown.Count, LogFileName);
                SendMsg($"幅が 100mm / 200mm のどちらでもない矩形 {unknown.Count} 個は梁として扱いません（幅 {ws} mm）。");
            }
            var counts = _tempBeams.GroupBy(b => b.WidthType).OrderBy(g => g.Key).Select(g => $"{(int)g.Key}mm {g.Count()}本");
            if (_tempBeams.Count > 0) SendMsg("梁の幅: " + string.Join(" / ", counts));
        }

        // 供 FindRectangles（JwFileHandle.Rectangles.cs）使用

        private bool AreRectanglesEqual(List<JwXian> rect1, List<JwXian> rect2) =>
            !rect1.Except(rect2, new JwXianComparint()).Any();

        /// <summary>
        /// 四条线段两两求交，恰有 4 个不同交点时视为矩形，交点按极角排序后输出。
        /// （4 条线两两平行时交点为空，先判断数量再排序，避免对空集合求平均）
        /// </summary>
        private bool IsRectangle(JwXian seg1, JwXian seg2, JwXian seg3, JwXian seg4, out List<JWPoint> interpoints)
        {
            var intersections = new HashSet<JWPoint>
            {
                GetIntersection(seg1, seg2) ?? new JWPoint(false),
                GetIntersection(seg1, seg3) ?? new JWPoint(false),
                GetIntersection(seg1, seg4) ?? new JWPoint(false),
                GetIntersection(seg2, seg3) ?? new JWPoint(false),
                GetIntersection(seg2, seg4) ?? new JWPoint(false),
                GetIntersection(seg3, seg4) ?? new JWPoint(false)
            };
            intersections.RemoveWhere(p => !p.IsValid);
            if (intersections.Count != 4)
            {
                interpoints = new List<JWPoint>();
                return false;
            }
            interpoints = SortPointsByAngle(new List<JWPoint>(intersections));
            return true;
        }

        private static List<JWPoint> SortPointsByAngle(List<JWPoint> points)
        {
            double centerX = points.Average(p => p.X);
            double centerY = points.Average(p => p.Y);
            return points.OrderBy(p => Math.Atan2(p.Y - centerY, p.X - centerX)).ToList();
        }

        /// <summary>两线段的交点（坐标放大 10^6 计算以减小误差，结果保留 6 位小数）；不相交或平行时为 null</summary>
        private static JWPoint? GetIntersection(JwXian seg1, JwXian seg2)
        {
            const double k = 1000000;
            double x1 = seg1.Pone.X * k, y1 = seg1.Pone.Y * k;
            double x2 = seg1.Ptwo.X * k, y2 = seg1.Ptwo.Y * k;
            double x3 = seg2.Pone.X * k, y3 = seg2.Pone.Y * k;
            double x4 = seg2.Ptwo.X * k, y4 = seg2.Ptwo.Y * k;

            double denom = (x1 - x2) * (y3 - y4) - (y1 - y2) * (x3 - x4);
            if (Math.Abs(denom) < 1e-10) return null; // 平行或重合

            double t = ((x1 - x3) * (y3 - y4) - (y1 - y3) * (x3 - x4)) / denom;
            double u = -((x1 - x2) * (y1 - y3) - (y1 - y2) * (x1 - x3)) / denom;
            if (t < 0 || t > 1 || u < 0 || u > 1) return null; // 交点不在线段上

            double x = Math.Round((x1 + t * (x2 - x1)) / k, 6);
            double y = Math.Round((y1 + t * (y2 - y1)) / k, 6);
            return new JWPoint(x, y);
        }

        #endregion

        #region 梁与梁的接触

        /// <summary>
        /// 判定梁与梁的接触（胜方/败方），生成孔与 B/BG 部材。
        /// 注意：登记接触会把败方端部延伸到胜方中心线，因此后续的查找使用的是已延伸的坐标，
        /// 处理顺序（水平梁行从上到下 → 垂直梁列从左到右；每行先上方后下方、每列先左侧后右侧）不可更改。
        /// </summary>
        private void ResolveBeamTouches()
        {
            if (_tempBeams.Count == 0) return;

            HasBeam = true;
            HorizontalBeams = _tempBeams.Where(t => t.DirectionType == BeamDirectionType.Horizontal).ToList();
            VerticalBeams = _tempBeams.Where(t => t.DirectionType == BeamDirectionType.Vertical).ToList();
            RowsPointY = HorizontalBeams.Select(t => t.Center).OrderBy(t => t).ToList();
            ColumnPointX = VerticalBeams.Select(t => t.Center).OrderBy(t => t).ToList();

            double gap = JwConstants.JwJianxi / Drawing.Scale;

            // 水平梁（胜方）按中心线分组，从上到下
            foreach (var row in HorizontalBeams.GroupBy(t => t.Center).OrderByDescending(t => t.Key))
            {
                double rowBottom = row.Max(t => t.BottomLeft.Y);
                double rowTop = row.Max(t => t.TopLeft.Y);

                // 上方的垂直梁：败方的起点顶在水平梁上
                var above = VerticalBeams.Where(t => t.BottomLeft.Y > row.Key && t.BottomLeft.Y < (rowTop + gap)).ToList();
                if (above.Count > 0)
                {
                    double minX = above.Min(t => t.BottomLeft.X);
                    foreach (var winner in row.Where(t => t.TopRight.X > minX).ToList())
                        foreach (var loser in above)
                            if (loser.Center > winner.TopLeft.X && loser.Center < winner.TopRight.X)
                                ConnectLoserToWinner(winner, loser, row.Key, TaggDirect.Up);
                }

                // 下方的垂直梁：败方的终点顶在水平梁上
                var below = VerticalBeams.Where(t => t.TopLeft.Y < row.Key && t.TopLeft.Y > (rowBottom - gap)).ToList();
                if (below.Count > 0)
                {
                    double minX = below.Min(t => t.TopLeft.X);
                    foreach (var winner in row.Where(t => t.TopRight.X > minX).ToList())
                        foreach (var loser in below)
                            if (loser.Center > winner.TopLeft.X && loser.Center < winner.TopRight.X)
                                ConnectLoserToWinner(winner, loser, row.Key, TaggDirect.Down);
                }
            }

            // 垂直梁（胜方）按中心线分组，从左到右
            foreach (var column in VerticalBeams.GroupBy(t => t.Center).OrderBy(t => t.Key))
            {
                double columnLeft = column.Min(t => t.BottomLeft.X);
                double columnRight = column.Max(t => t.BottomRight.X);

                // 左侧的水平梁：败方的终点顶在垂直梁上
                var left = HorizontalBeams.Where(t => t.TopRight.X < columnLeft && t.TopRight.X > (columnLeft - gap)).ToList();
                if (left.Count > 0)
                {
                    double maxY = left.Max(t => t.TopLeft.Y);
                    foreach (var winner in column.Where(t => t.BottomLeft.Y < maxY).ToList())
                        foreach (var loser in left)
                            if (loser.Center > winner.BottomLeft.Y && loser.Center < winner.TopLeft.Y)
                                ConnectLoserToWinner(winner, loser, column.Key, TaggDirect.Left);
                }

                // 右侧的水平梁：败方的起点顶在垂直梁上
                var right = HorizontalBeams.Where(t => t.TopLeft.X > columnRight && t.TopLeft.X < (columnRight + gap)).ToList();
                if (right.Count > 0)
                {
                    double maxY = right.Max(t => t.TopLeft.Y);
                    foreach (var winner in column.Where(t => t.BottomLeft.Y < maxY).ToList())
                        foreach (var loser in right)
                            if (loser.Center > winner.BottomLeft.Y && loser.Center < winner.TopLeft.Y)
                                ConnectLoserToWinner(winner, loser, column.Key, TaggDirect.Right);
                }
            }
        }

        /// <summary>
        /// 登记一处接触。position 为败方相对胜方的位置：
        ///   Up    垂直败方在上，起点接触      Down  垂直败方在下，终点接触
        ///   Left  水平败方在左，终点接触      Right 水平败方在右，起点接触
        /// </summary>
        private void ConnectLoserToWinner(JwBeam winner, JwBeam loser, double groupKey, TaggDirect position)
        {
            bool loserHorizontal = position is TaggDirect.Left or TaggDirect.Right;
            bool loserIsStart = position is TaggDirect.Up or TaggDirect.Right;

            // 2026年12月1日 胜方中心线 → 败方端面的距离由胜方宽度决定：100 胜方 = 50 + 5 = 55，200 胜方 = 100 + 设定间隙（默认 5）= 105
            double winnerOffset = Drawing.Settings.WinnerGOffset(winner.WidthType);
            // 2026年12月10日 记录该端的胜方是否为 200 梁（只用于梁符号计算）
            bool winnerIs200 = winner.WidthType == BeamWidthType.W200;
            if (loserIsStart) loser.StartWinnerIs200 = winnerIs200;
            else loser.EndWinnerIs200 = winnerIs200;

            // 败方端部延伸到胜方中心线，记录延伸前的端部坐标
            double initialEnd;
            if (loserIsStart)
            {
                loser.StartCenter = winner.Center;
                initialEnd = loserHorizontal ? loser.TopLeft.X : loser.BottomLeft.Y;
                loser.ChangeStartCenter(winnerOffset);
            }
            else
            {
                loser.EndCenter = winner.Center;
                initialEnd = loserHorizontal ? loser.TopRight.X : loser.TopLeft.Y;
                loser.ChangeEndCenter(winnerOffset);
            }

            // 败方中心线上、沿败方长度方向坐标为 along 的点
            JWPoint OnLoserAxis(double along) =>
                loserHorizontal ? new JWPoint(along, loser.Center) : new JWPoint(loser.Center, along);

            var vertical = new JwBeamVertical
            {
                Id = Guid.NewGuid().ToString(),
                Position = position,
                PositionPoint = OnLoserAxis(groupKey),
                VerticalBeam = loser,
                Center = loser.Center,
                ParentBeamId = winner.Id,
                LoserPortType = loserIsStart ? PortType.Start : PortType.End,
                IsShuipingLoser = loserHorizontal,
                InitialLoser = initialEnd
            };
            winner.Baifangs.Add(vertical);

            // 败方 G 孔：从胜方中心线向败方内侧退 (G 距端 35 + 胜方半宽 + 间隙)。100 胜方 = 90，200 胜方 = 35 + 100 + 5 = 140
            double gOffset = (JwConstants.Gjubian + winnerOffset) / Drawing.Scale;
            var loserHole = OnLoserAxis(loserIsStart ? loser.StartCenter + gOffset : loser.EndCenter - gOffset);

            var touchPoint = OnLoserAxis(winner.Center);
            var linkPartCenter = new JWPoint
            {
                X = Math.Round(loserHorizontal ? winner.Center : loser.Center, 6),
                Y = Math.Round(loserHorizontal ? loser.Center : winner.Center, 6)
            };

            RegisterTouch(winner, loser, vertical, touchPoint, OnLoserAxis(winner.Center), loserHole,
                loserIsStart, position, linkPartCenter);
        }

        /// <summary>生成接触记录、胜方/败方的孔、败方的 G 端信息，以及 B/BG 部材</summary>
        private void RegisterTouch(
            JwBeam winner,
            JwBeam loser,
            JwBeamVertical vertical,
            JWPoint touchPoint,
            JWPoint winnerHoleLocation,
            JWPoint loserHoleLocation,
            bool loserIsStart,
            TaggDirect directed,
            JWPoint linkPartCenter)
        {
            Cancellation.ThrowIfCancellationRequested();
            var touch = new JwTouch
            {
                WinnerBeam = winner,
                JwBeamVertical = vertical,
                LoserBeam = loser,
                BFCenter = loser.Center,
                JieChuPoint = touchPoint
            };
            Touchs.Add(touch);
            winner.BeamTouchs.Add(touch);

            touch.JwHoleG = winner.AddAnyHoleReturn(winnerHoleLocation, HoleCreateFrom.JieChu);
            touch.BFJwHoleG = loser.AddAnyHoleReturn(loserHoleLocation, HoleCreateFrom.JieChuG, null, loserIsStart, !loserIsStart);
            touch.LoserIsStart = loserIsStart;

            var side = new JwBeamSide { KongZu = loser.Holes.Last(), SideType = KongzuType.G };
            if (loserIsStart)
            {
                loser.HasStartSide = true;
                loser.StartTelosType = KongzuType.G;
                loser.StartSide = side;
            }
            else
            {
                loser.HasEndSide = true;
                loser.EndTelosType = KongzuType.G;
                loser.EndSide = side;
            }
            loser.HasBFG = true;
            loser.BaiFangGTBDistance = BaiFangGTBDistanceType.A35;

            EnsureTouchLinkParts(winner, loser, directed, linkPartCenter);
        }

        /// <summary>
        /// 接触点朝败方一侧为 BG 部材（已有同位置同方向的部材时改写为 BG），对侧没有部材时补一个 B 部材。
        /// </summary>
        private void EnsureTouchLinkParts(JwBeam winner, JwBeam loser, TaggDirect directed, JWPoint center)
        {
            var existing = AllLinkPart.FirstOrDefault(t => t.BjCenterPoint == center && t.Directed == directed);
            if (existing != null)
            {
                existing.GouJianType = GouJianType.BG;
                existing.BujianName = "BG";
                existing.ParentBeam = winner;
                existing.BeamId = winner.Id;
                existing.BBeam = loser;
            }
            else
            {
                var bg = new JwLinkPart
                {
                    Directed = directed,
                    GouJianType = GouJianType.BG,
                    BujianName = "BG",
                    BjCenterPoint = center,
                    ParentBeam = winner,
                    BeamId = winner.Id,
                    BBeam = loser
                };
                winner.LinkParts.Add(bg);
                AllLinkPart.Add(bg);
            }

            var opposite = Opposite(directed);
            if (!AllLinkPart.Any(t => t.BjCenterPoint == center && t.Directed == opposite))
            {
                var b = new JwLinkPart
                {
                    Directed = opposite,
                    GouJianType = GouJianType.B,
                    BujianName = "B",
                    BjCenterPoint = center,
                    ParentBeam = winner,
                    BeamId = winner.Id
                };
                winner.LinkParts.Add(b);
                AllLinkPart.Add(b);
            }
        }

        private static TaggDirect Opposite(TaggDirect d) => d switch
        {
            TaggDirect.Up => TaggDirect.Down,
            TaggDirect.Down => TaggDirect.Up,
            TaggDirect.Left => TaggDirect.Right,
            TaggDirect.Right => TaggDirect.Left,
            _ => d
        };

        #endregion
    }
}
