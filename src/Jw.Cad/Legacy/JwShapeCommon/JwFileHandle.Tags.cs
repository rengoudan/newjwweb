using JwCore;
using JwwHelper;

namespace JwShapeCommon
{
    /// <summary>
    /// 柱符号文字（梁符号文字色的文字，如「C1-280」）与柱的匹配。
    ///
    /// 柱符号文字按内容挑选（C + 数字，如 C1、C3-280），与颜色无关；图中没有这种文字时才退回到设定的文字色。
    /// 绘图惯例：柱符号文字紧挨着它所标注的柱（上/下/左/右或斜角相邻）。据此按「就近」自动匹配：
    ///   (1) 解析文字：由 jww 文字的始点（左下）、终点（右下）、字高求出文字实际占据的矩形；
    ///   (2) 求每个文字矩形与每根柱外接矩形之间的间隙距离（相交为 0），
    ///       只保留方向相容（水平文字 ↔ 水平K柱/单柱，垂直文字 ↔ 垂直K柱/单柱）且间隙在容许范围内的组合；
    ///   (3) 所有候选组合按距离从近到远排序，贪心地一对一绑定（文字和柱各自只用一次）。
    ///       这样相邻两根柱争同一个文字时，离得更近的一方胜出，与处理顺序无关；
    ///       而附近的非柱文字（如梁符号「G2」）在柱已被更近的文字占用后不会误绑。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>K 柱宽度（文字识别完成时记录）</summary>
        public int? MarkBeam { get; set; }

        private readonly List<JwTagg> _tags = new List<JwTagg>();

        /// <summary>文字 → 文字在图上占据的矩形</summary>
        private readonly Dictionary<JwTagg, Box> _tagBoxes = new Dictionary<JwTagg, Box>();

        /// <summary>同距离时用中心距离做次级排序的权重（只为打破平局）</summary>
        private const double CenterDistanceWeight = 0.01;

        /// <summary>轴对齐矩形</summary>
        private readonly struct Box
        {
            public readonly double MinX, MinY, MaxX, MaxY;

            public Box(double minX, double minY, double maxX, double maxY)
            {
                MinX = Math.Min(minX, maxX);
                MaxX = Math.Max(minX, maxX);
                MinY = Math.Min(minY, maxY);
                MaxY = Math.Max(minY, maxY);
            }

            public double CenterX => (MinX + MaxX) / 2;
            public double CenterY => (MinY + MaxY) / 2;

            /// <summary>两矩形之间的最短间隙（相交或相接为 0）</summary>
            public double GapTo(Box o)
            {
                double dx = Math.Max(0, Math.Max(o.MinX - MaxX, MinX - o.MaxX));
                double dy = Math.Max(0, Math.Max(o.MinY - MaxY, MinY - o.MaxY));
                return Math.Sqrt(dx * dx + dy * dy);
            }

            public double CenterDistanceTo(Box o)
            {
                double dx = CenterX - o.CenterX, dy = CenterY - o.CenterY;
                return Math.Sqrt(dx * dx + dy * dy);
            }

            public static Box FromPoints(IEnumerable<JWPoint?> points)
            {
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                foreach (var p in points)
                {
                    // JWPoint の == は null どうしでも false を返すので、is null で判定する（2026年11月29日 null の角で落ちていた）
                    if (p is null) continue;
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }
                return new Box(minX, minY, maxX, maxY);
            }
        }

        #region (0) 柱符号文字的挑选

        /// <summary>
        /// 柱符号的惯例写法：C + 数字，可带一个字母后缀，可带「-尺寸」，如 C1、C3、C1-280、C2A-300。
        /// 先把全角英数和各种横线统一成半角再判断。
        /// </summary>
        private static readonly System.Text.RegularExpressions.Regex PillarLabelPattern =
            new(@"^C\d+[A-Z]?(-\d+(\.\d+)?([X*]\d+(\.\d+)?)?)?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>文字内容是否为柱符号（C1、C3-280 等）</summary>
        public static bool IsPillarLabel(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var sb = new System.Text.StringBuilder(text.Length);
            foreach (char ch in text.Trim())
            {
                char c = ch;
                if (c >= '！' && c <= '～') c = (char)(c - 0xFEE0);              // 全角英数记号 → 半角
                else if ("－‐‑–—―ーｰ−".IndexOf(c) >= 0) c = '-';               // 各种横线 → '-'
                else if (c == '×') c = 'X';
                if (char.IsWhiteSpace(c)) continue;
                sb.Append(c);
            }
            return PillarLabelPattern.IsMatch(sb.ToString());
        }

        /// <summary>
        /// 从全部文字中挑出柱符号文字：按内容判断，与颜色无关。
        /// 图中一个都没有时，退回到解析设定里的「梁符号の文字」颜色（兼容不按 C 开头标注的图纸）。
        /// </summary>
        private List<JwwMoji> SelectPillarLabelMojis(List<JwwMoji> mojis)
        {
            var byText = mojis.Where(m => IsPillarLabel(m.m_string)).ToList();
            if (byText.Count > 0)
            {
                Log.Info("柱符号文字を内容から識別 {Count}件 (例: {Sample}) file={File}",
                    byText.Count, string.Join(" ", byText.Select(m => m.m_string).Distinct().Take(8)), LogFileName);
                return byText;
            }

            int? color = Drawing.Settings.BeamSymbolTextColor?.ColorNumber;
            var byColor = color.HasValue ? mojis.Where(m => m.m_nPenColor == color.Value).ToList() : new List<JwwMoji>();
            Log.Warn("C で始まる柱符号文字が見つからないため、文字色 {Color} で識別 {Count}件 file={File}",
                color?.ToString() ?? "なし", byColor.Count, LogFileName);
            return byColor;
        }

        #endregion

        #region (1) 文字解析

        private void ParseTags()
        {
            _tags.Clear();
            _tagBoxes.Clear();
            foreach (var moji in _tagMojis)
            {
                var tag = new JwTagg(Drawing, moji);
                if (!tag.HasParseSuccess) continue;
                _tags.Add(tag);
                _tagBoxes[tag] = TextBox(moji);
            }
        }

        /// <summary>
        /// 文字占据的矩形：jww 的始点为文字左下、终点为右下，沿文字基线的法向（左手侧）伸出一个字高。
        /// 任意角度都适用（90° 的竖排文字向 -X 方向伸出）。
        /// </summary>
        private static Box TextBox(JwwMoji moji)
        {
            double sx = moji.m_start_x, sy = moji.m_start_y, ex = moji.m_end_x, ey = moji.m_end_y;
            double len = Math.Sqrt((ex - sx) * (ex - sx) + (ey - sy) * (ey - sy));
            if (len <= 0) return new Box(sx, sy, sx, sy);

            double h = TextHeight(moji, len);
            double ux = -(ey - sy) / len * h, uy = (ex - sx) / len * h; // 基线法向 × 字高
            return Box.FromPoints(new[]
            {
                new JWPoint(sx, sy), new JWPoint(ex, ey),
                new JWPoint(sx + ux, sy + uy), new JWPoint(ex + ux, ey + uy),
            });
        }

        /// <summary>
        /// 字高换算到图面坐标。m_dSizeX/Y 是图纸上的 mm，坐标单位与之不一定相同，
        /// 所以用「实际文字长度 ÷ 按字号算出的文字长度」作为换算比例（半角字宽按 0.5 个字宽计）。
        /// </summary>
        private static double TextHeight(JwwMoji moji, double len)
        {
            string s = moji.m_string ?? "";
            int n = s.Length;
            if (n == 0) return 0;
            double widthUnits = s.Sum(c => c < 0x80 || (c >= 0xFF61 && c <= 0xFF9F) ? 0.5 : 1.0);
            double designLen = widthUnits * moji.m_dSizeX + (n - 1) * moji.m_dKankaku;
            if (moji.m_dSizeX > 0 && moji.m_dSizeY > 0 && designLen > 0)
                return moji.m_dSizeY * len / designLen;
            return 2 * len / n; // 字号缺失时按半角字高≈2倍字宽估算
        }

        #endregion

        #region (2)(3) 就近匹配

        private void MatchTagsToPillars()
        {
            MarkBeam = (int)Drawing.Settings.Ktype; // 2026年3月17日
            if (Pillars == null || Pillars.Count == 0 || _tags.Count == 0) return;

            double configured = 2 * JwConstants.TextParseChuizhiMaxDistance / Drawing.Scale;
            // 座標が 1 つも無い柱は範囲を作れない（作ると全体を覆う範囲になり、どの文字とも一致してしまう）ので対象外
            var pillarBoxes = Pillars.Where(p => !p.HasTag && HasAnyPoint(p)).ToDictionary(p => p, PillarBox);

            var candidates = new List<(JwTagg Tag, JwPillar Pillar, double Cost)>();
            foreach (var tag in _tags.Where(t => !t.HasPillar))
            {
                var tb = _tagBoxes[tag];
                // 容许间隙：设定值与 2 倍字高取大，字号大的图纸自然放宽
                double tagHeight = tag.DirectionType == BeamDirectionType.Vertical ? tb.MaxX - tb.MinX : tb.MaxY - tb.MinY;
                double maxGap = Math.Max(configured, 2 * tagHeight);

                foreach (var kv in pillarBoxes)
                {
                    if (!IsCompatible(tag, kv.Key)) continue;
                    double gap = tb.GapTo(kv.Value);
                    if (gap > maxGap) continue;
                    candidates.Add((tag, kv.Key, gap + CenterDistanceWeight * tb.CenterDistanceTo(kv.Value)));
                }
            }

            foreach (var c in candidates.OrderBy(c => c.Cost))
            {
                if (c.Tag.HasPillar || c.Pillar.HasTag) continue;
                Bind(c.Tag, c.Pillar);
                Log.Debug("柱符号 {Title} → 柱 {Type}/{Dir} ({X},{Y}) 距離 {Cost:F2}",
                    c.Tag.Title, c.Pillar.BaseType, c.Pillar.DirectionType, c.Pillar.CenterPoint?.X, c.Pillar.CenterPoint?.Y, c.Cost);
            }

            foreach (var tag in _tags.Where(t => !t.HasPillar))
            {
                var tb = _tagBoxes[tag];
                Log.Debug("柱符号 {Title} ({X:F2},{Y:F2}) {Dir} に対応する柱なし",
                    tag.Title, tb.CenterX, tb.CenterY, tag.DirectionType);
            }
        }

        /// <summary>水平文字标水平K柱、垂直文字标垂直K柱；单柱（及未定型的柱）两种方向都可以</summary>
        private static bool IsCompatible(JwTagg tag, JwPillar pillar) =>
            pillar.BaseType != PillarBaseType.KPillar || pillar.DirectionType == tag.DirectionType;

        private static Box PillarBox(JwPillar p) => Box.FromPoints(PillarPoints(p));

        private static bool HasAnyPoint(JwPillar p) => PillarPoints(p).Any(x => x is not null);

        /// <summary>柱の範囲を作る点（Points → 四隅 → CenterPoints → CenterPoint の順に、null でない点があるもの）。</summary>
        private static IEnumerable<JWPoint?> PillarPoints(JwPillar p)
        {
            if (p.Points?.Any(x => x is not null) == true) return p.Points;
            var corners = new[] { p.TopLeft, p.TopRight, p.BottomLeft, p.BottomRight };
            if (corners.Any(x => x is not null)) return corners;
            if (p.CenterPoints?.Any(x => x is not null) == true) return p.CenterPoints;
            return new[] { p.CenterPoint };
        }

        private static void Bind(JwTagg tag, JwPillar pillar)
        {
            tag.NearPillar = pillar;
            tag.PillarId = pillar.Id;
            pillar.Tagg = tag;
            pillar.TagId = tag.Id;
            pillar.TagName = tag.Title;
            pillar.HasTag = true;
            tag.HasPillar = true;
        }

        private string TagSummary()
        {
            int bound = _tags.Count(t => t.HasPillar);
            int untagged = Pillars?.Count(p => !p.HasTag) ?? 0;
            return $"文字 {_tags.Count}件・柱に対応 {bound}件・符号なし柱 {untagged}本";
        }

        #endregion
    }
}
