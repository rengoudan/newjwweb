using JwCore;

namespace JwShapeCommon
{
    /// <summary>
    /// 柱的识别与柱—梁的归属。
    ///
    /// 业务规则：
    ///   · 柱的绘制方式为「solid」时：柱色的四边形 solid 即一个矩形块；两个三角形 solid 共边（2 个共同顶点、合计 4 个顶点）
    ///     时拼成一个矩形块。互相邻接的矩形块归为同一根柱：1 个正方形为单柱，正方形 + 长方形为 K 柱
    ///     （由 JwPillar.squareParse 根据梁中心线判定）。被 K 柱包含的单柱不再单独计数。
    ///   · 柱的绘制方式为「线」时：去掉互相交叉的线后，由 PillarFeatureExtractor 从闭合形状中提取柱。
    ///   · 柱心（单柱 1 点、K 柱 2 点）落在梁内时：梁在该点打孔，并在两侧各生成一个 B 部材（已有部材则不重复）。
    ///   · 柱与切断同色时，没能拼成矩形的三角形就是切断标记。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>柱的识别对象（矩形块，含三角形拼成的）</summary>
        public List<JwBlock> RectangleBlocks { get; set; } = new List<JwBlock>();

        /// <summary>识别出的柱</summary>
        public List<JwPillar> Pillars { get; set; } = null!;

        /// <summary>柱的线（柱的绘制方式为「线」时使用）</summary>
        public List<JwXian> PillarXians = new List<JwXian>();

        /// <summary>柱总数（合并前的候选数）</summary>
        public int PillarCount { get; set; }

        public int SinglePillarCount { get; set; }

        public int KPillarCount { get; set; }

        public bool HasPillar { get; set; }

        /// <summary>柱色的全部块（四边形 + 三角形）</summary>
        private List<JwBlock> _pillarBlocks = new List<JwBlock>();

        /// <summary>柱与切断同色时，未能拼成矩形的三角形（即切断标记）</summary>
        private List<JwBlock> _leftoverPillarTriangles = new List<JwBlock>();

        /// <summary>已归入某根柱的块 Id（以及 K 柱的 Id）</summary>
        private HashSet<string> _groupedIds = new HashSet<string>();

        #region solid → 矩形块

        /// <summary>
        /// 收集图纸上与块定义内的柱 solid，四边形直接作为矩形块，三角形两两拼合。
        /// 前提：柱为矩形，或由多个矩形组成 K 型。
        /// </summary>
        private void BuildPillarBlocks()
        {
            _pillarBlocks = new List<JwBlock>();
            RectangleBlocks = new List<JwBlock>();

            foreach (var solid in _pillarSolids)
            {
                AddPillarBlock(new JwBlock(Drawing, solid));
            }
            foreach (var block in JWWBlockLst)
            {
                if (_blockPillarSolids.TryGetValue(block.m_nNumber, out var solids))
                {
                    foreach (var solid in solids)
                    {
                        AddPillarBlock(new JwBlock(Drawing, solid, block));
                    }
                }
            }

            var triangles = _pillarBlocks.Where(t => t.ShapeType == JwBlockShapeType.Triangular).ToList();
            RectangleBlocks.AddRange(_pillarBlocks.Where(t => t.ShapeType == JwBlockShapeType.Square));
            var pairedIds = MergeTrianglePairs(triangles);

            if (_pillarAndCuttingSameColor)
            {
                _leftoverPillarTriangles = triangles.Where(t => !pairedIds.Contains(t.Id)).ToList();
            }

            RectangleBlocks = RectangleBlocks.Where(t => t.ShapeType == JwBlockShapeType.Square).ToList();
        }

        private void AddPillarBlock(JwBlock block)
        {
            JwAllPoints.AddRange(block.BlockPoint);
            _pillarBlocks.Add(block);
        }

        /// <summary>
        /// 共边的两个三角形拼成一个四边形块加入 RectangleBlocks，返回参与拼合的三角形 Id。
        /// 暂时忽略 3 个或更多三角形拼凑。一个三角形作为外层时一旦被拼合就不再作为外层，但仍可作为别人的配对对象。
        /// </summary>
        private HashSet<string> MergeTrianglePairs(List<JwBlock> triangles)
        {
            var comparer = new JwPointComparint();
            var paired = new HashSet<string>();
            foreach (var a in triangles)
            {
                if (paired.Contains(a.Id)) continue;
                foreach (var b in triangles)
                {
                    if (a.Id == b.Id) continue;

                    var shared = a.BlockPoint.Intersect(b.BlockPoint, comparer).ToList();
                    if (shared.Count != 2) continue;
                    if (shared[0].X == shared[1].X && shared[0].Y == shared[1].Y) continue;

                    var merged = a.BlockPoint.Union(b.BlockPoint, comparer).ToList();
                    if (merged.Count != 4) continue;

                    paired.Add(a.Id);
                    paired.Add(b.Id);
                    RectangleBlocks.Add(new JwBlock(Drawing, merged));
                }
            }
            return paired;
        }

        #endregion

        #region 矩形块 → 柱

        /// <summary>
        /// 互相邻接的矩形块归为一根柱，再区分单柱与 K 柱。
        /// </summary>
        private void ParsePillarsByBlocks()
        {
            var distinctBlocks = RectangleBlocks.Distinct(new JwBlockComparint()).ToList();
            Pillars = new List<JwPillar>();
            _groupedIds = new HashSet<string>();

            var candidates = new List<JwPillar>();
            if (RectangleBlocks.Count > 0)
            {
                foreach (var block in distinctBlocks)
                {
                    if (_groupedIds.Contains(block.Id)) continue;

                    var pillar = new JwPillar(Drawing);
                    block.ParentPillar = pillar;
                    pillar.Blocks.Add(block);
                    _groupedIds.Add(block.Id);
                    candidates.Add(pillar);
                    CollectAdjacentBlocks(block, pillar);
                }
                PillarCount = candidates.Count;
            }

            foreach (var pillar in candidates)
            {
                pillar.squareParse(_verticalBeamCenters, _horizontalBeamCenters);
            }

            var kPillars = candidates.Where(t => t.BaseType == PillarBaseType.KPillar).ToList();
            foreach (var k in kPillars)
            {
                Pillars.Add(k);
                _groupedIds.Add(k.Id);
            }

            foreach (var single in candidates.Where(t => t.BaseType == PillarBaseType.SinglePillar).ToList())
            {
                bool insideK = kPillars.Any(k => k.Contains(single.CenterPoint));
                if (!_groupedIds.Contains(single.Id) && !insideK)
                {
                    Pillars.Add(single);
                }
            }

            SinglePillarCount = Pillars.Count(t => t.Blocks.Count(q => q.Iszhengfangxing) == 1);
            KPillarCount = Pillars.Count(t => t.BaseType == PillarBaseType.KPillar);
            LogPillarCounts();
        }

        /// <summary>
        /// 2026年12月1日 自動解析で K 柱の型（KPillarType）を判定する。
        /// K 柱の 2 つの正方形の中心間距離 × 縮尺 が 900 か 910 になる。間隔（mm、整数に丸め）ごとに K 柱を数え、
        /// 最も多い間隔を採用し、900/910 ちょうどでなければ誤差の小さい方とする。判定した値は Ktype と各 K 柱に反映する。
        /// K 柱が無い図面では Ktype を変えない。
        /// </summary>
        private void InferKPillarType()
        {
            if (!Drawing.Settings.InferKPillarType || Pillars == null) return;

            var spacings = Pillars
                .Where(p => p.BaseType == PillarBaseType.KPillar && p.PointA != null && p.PointB != null)
                .Select(p => Math.Round(Math.Sqrt(Math.Pow(p.PointB.X - p.PointA.X, 2) + Math.Pow(p.PointB.Y - p.PointA.Y, 2)) * Drawing.Scale, 0))
                .Where(d => d > 0)
                .ToList();
            if (spacings.Count == 0)
            {
                Log.Debug("K柱なし Ktype は変更しない ({Ktype}) file={File}", (int)Drawing.Settings.Ktype, LogFileName);
                return;
            }

            var groups = spacings.GroupBy(d => d)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => NearestKType(g.Key).Error)
                .ToList();
            var (type, error) = NearestKType(groups[0].Key);
            var before = Drawing.Settings.Ktype;
            Drawing.Settings.Ktype = type;
            foreach (var k in Pillars.Where(p => p.BaseType == PillarBaseType.KPillar))
                k.kPillarType = type;

            string detail = string.Join(", ", groups.Select(g => $"{g.Key}×{g.Count()}"));
            Log.Info("K柱タイプ判定 {Type} (間隔 {Spacing} 誤差 {Error}) 内訳 [{Detail}] 変更前 {Before} file={File}",
                (int)type, groups[0].Key, error, detail, (int)before, LogFileName);
            SendMsg($"K柱タイプ：{(int)type}（K柱間隔 {groups[0].Key}mm が {groups[0].Count()}/{spacings.Count} 本）");
        }

        /// <summary>間隔（mm）に最も近い KPillarType と、その誤差。</summary>
        private static (KPillarType Type, double Error) NearestKType(double spacing) =>
            Enum.GetValues<KPillarType>()
                .Select(t => (Type: t, Error: Math.Abs(spacing - (int)t)))
                .OrderBy(t => t.Error)
                .First();

        /// <summary>
        /// 深度优先收集与 block 邻接（按形状具象判定，2025年3月1日）的未归属块。
        /// 遍历的是 RectangleBlocks（未去重），块的加入顺序会影响 K 柱判定，不可更改。
        /// </summary>
        private void CollectAdjacentBlocks(JwBlock block, JwPillar pillar)
        {
            foreach (var other in RectangleBlocks)
            {
                if (_groupedIds.Contains(other.Id) || !block.IsAdjacentTo(other)) continue;

                _groupedIds.Add(other.Id);
                other.ParentPillar = pillar;
                pillar.Blocks.Add(other);
                CollectAdjacentBlocks(other, pillar);
            }
        }

        /// <summary>
        /// 2026年3月7日 柱的绘制方式为「线」：去掉互相交叉的线（交叉线是其他标记），由闭合形状提取柱。
        /// 目前只处理矩形柱。
        /// </summary>
        private void ParsePillarsByLines()
        {
            if (PillarXians.Count == 0)
            {
                Pillars = new List<JwPillar>();
                return;
            }

            MarkCrossingLines(PillarXians);
            PillarXians = PillarXians.Where(t => !t.IsSelected).ToList();
            Pillars = new PillarFeatureExtractor(Drawing).Extract(PillarXians);
            SinglePillarCount = Pillars.Count(t => t.BaseType == PillarBaseType.SinglePillar);
            KPillarCount = Pillars.Count(t => t.BaseType == PillarBaseType.KPillar);
            LogPillarCounts();
        }

        /// <summary>与其他任一线交叉的线全部标记为 IsSelected</summary>
        private static void MarkCrossingLines(List<JwXian> lines)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                var a = lines[i];
                if (a.IsSelected) continue;
                for (int j = i + 1; j < lines.Count; j++)
                {
                    var b = lines[j];
                    if (new JwLineIntersector().ComputeIntersect(a, b) == 1)
                    {
                        a.IsSelected = true;
                        b.IsSelected = true;
                    }
                }
            }
        }

        private void LogPillarCounts()
        {
            Log.Debug("{Msg}", $"singlepillarcount is {SinglePillarCount}{Environment.NewLine}");
            Log.Debug("{Msg}", $"KPillarCount is {KPillarCount}{Environment.NewLine}");
        }

        #endregion

        #region 柱与梁

        /// <summary>柱心落在任一梁内的柱标记 HasBeam</summary>
        private void MarkPillarsOnBeams()
        {
            if (Pillars == null) return;
            foreach (var pillar in Pillars)
            {
                if (_tempBeams.Any(b => b.ContainsAnyPoint(pillar.CenterPoints)))
                {
                    pillar.HasBeam = true;
                }
            }
        }

        /// <summary>
        /// 柱编号（単柱-n / K柱-n），以及柱心与梁的归属：柱心在梁内 → 梁上打孔 + 两侧 B 部材；柱心在梁内的柱记入梁的 BeamPillars。
        /// 此步骤在切断梁生成之前执行，只处理未切断的梁（切断梁在切断时自行生成部材）。
        /// </summary>
        private void AttachPillarsToBeams()
        {
            RowsPointY = HorizontalBeams.Count > 0 ? HorizontalBeams.Select(t => t.Center).OrderBy(t => t).ToList() : new List<double>();
            ColumnPointX = VerticalBeams.Count > 0 ? VerticalBeams.Select(t => t.Center).OrderBy(t => t).ToList() : new List<double>();

            var pillarCenters = new List<JWPoint>();
            int singleIndex = 0, kIndex = 0;
            foreach (var pillar in Pillars ?? Enumerable.Empty<JwPillar>())
            {
                if (pillar.BaseType == PillarBaseType.SinglePillar)
                {
                    pillarCenters.Add(pillar.PointA);
                    pillar.PillarCode = $"単柱-{++singleIndex}";
                }
                if (pillar.BaseType == PillarBaseType.KPillar)
                {
                    pillar.PillarCode = $"K柱-{++kIndex}";
                    pillarCenters.Add(pillar.PointA);
                    pillarCenters.Add(pillar.PointB);
                }
            }
            pillarCenters = pillarCenters.Distinct(new JwPointComparint()).ToList();

            foreach (var beam in _tempBeams.Where(t => !t.IsParentBeam).ToList())
            {
                foreach (var center in pillarCenters)
                {
                    if (center is null || !beam.Contains(center)) continue;

                    beam.ZhuBlocks.Add(new JwBlock(Drawing, center));
                    var point = new JWPoint { X = Math.Round(center.X, 6), Y = Math.Round(center.Y, 6) };
                    beam.AddAnyHole(point, HoleCreateFrom.Pillar);
                    if (!HasLinkPartNear(point))
                    {
                        AddBLinkPairs(beam, point);
                    }
                }

                if (Pillars != null)
                {
                    beam.BeamPillars.AddRange(Pillars.Where(p => beam.Contains(p.CenterPoint)));
                }
            }
        }

        #endregion

        #region B 部材

        /// <summary>该点附近（误差 10mm 以内）已有部材</summary>
        private bool HasLinkPartNear(JWPoint point) => AllLinkPart.Any(t => t.BjCenterPoint.IsEqualsWithError(point, Drawing.Scale));

        /// <summary>
        /// 在梁的两侧各加一个 B 部材（水平梁：上/下；垂直梁：左/右），两者共用同一个中心点实例。
        /// </summary>
        private void AddBLinkPairs(JwBeam beam, JWPoint center, bool isDownPillar = false)
        {
            bool horizontal = beam.DirectionType == BeamDirectionType.Horizontal;
            AddLinkPart(NewBLinkPart(beam, horizontal ? TaggDirect.Up : TaggDirect.Left, center, isDownPillar));
            AddLinkPart(NewBLinkPart(beam, horizontal ? TaggDirect.Down : TaggDirect.Right, center, isDownPillar));

            void AddLinkPart(JwLinkPart part)
            {
                beam.LinkParts.Add(part);
                AllLinkPart.Add(part);
            }
        }

        private static JwLinkPart NewBLinkPart(JwBeam beam, TaggDirect directed, JWPoint center, bool isDownPillar) => new JwLinkPart
        {
            Directed = directed,
            BujianName = "B",
            GouJianType = GouJianType.B,
            BjCenterPoint = center,
            ParentBeam = beam,
            BeamId = beam.Id,
            IsDownPillar = isDownPillar
        };

        #endregion
    }
}
