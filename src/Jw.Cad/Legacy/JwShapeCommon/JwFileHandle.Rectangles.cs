using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年11月21日 FindRectangles 的性能重写（结果与原实现等价）。
    ///
    /// 原实现的问题：
    ///   1) 三重循环中每一步都重新做 R 树查询、重新生成 LineString 并计算 Intersects，同一线段的邻居被反复计算；
    ///   2) 每找到一个候选矩形，都在锁内用 AreRectanglesEqual 与全部已找到矩形逐个比较（O(R²)，
    ///      且 JwXianComparint 的哈希是常量，Except 本身也退化为两两比较）；
    ///   3) 线段相等判断（seg.Equals）每次都分配列表并执行 Except。
    ///   梁线较多且相互交叉时（如梁色与长网格线同色）会呈组合爆炸，表现为"卡死"。
    ///
    /// 等价性说明：
    ///   - 相交关系：与原实现完全相同的判定（R 树包络查询 + LineString.Intersects），只是每条线段只算一次并缓存。
    ///   - 跳过条件：XianEquals(a, b) 精确复刻 a.Equals(b)（即 a 的端点集合 ⊆ b 的端点集合，端点按 JwPointComparint 比较）。
    ///   - 去重：
    ///       · 4 个顶点互不相同的矩形（非退化）：可证明原 AreRectanglesEqual 等价于"4 条边的集合相等"，
    ///         且非退化矩形不可能与退化矩形相等，因此用边集合的精确键做哈希判重。
    ///       · 有重复顶点的矩形（退化，H=0）：仍用原 AreRectanglesEqual 精确比较，只是先按"至少共享一个顶点"
    ///         （相等的必要条件）筛选候选，避免与全部矩形比较。
    ///     注：原实现对退化矩形的去重结果本身随并行顺序而变化（同一图纸多次运行 434/435/437 个），
    ///     非退化矩形则每次一致；本实现对非退化矩形与原实现逐一相同。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>梁の候補矩形の上限：max(MinRectangleCap, 線数 × RectanglesPerLineCap)。実図面では矩形 ≒ 線数 / 4。</summary>
        public const int MinRectangleCap = 2000, RectanglesPerLineCap = 10;

        /// <summary>梁の候補矩形が上限を超えたため、梁なしとした（梁の色が違う可能性が高い）。</summary>
        public bool BeamRectangleOverflow { get; private set; }

        private void FindRectangles(List<JwXian> segments)
        {
            Mians = new List<JWMian>();
            int n = segments.Count;

            // R 树与 LineString 只构建一次
            var rtree = new STRtree<JwXian>();
            var lines = new LineString[n];
            var indexOf = new Dictionary<JwXian, int>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < n; i++)
            {
                lines[i] = segments[i].ToLineString();
                rtree.Insert(lines[i].EnvelopeInternal, segments[i]);
                indexOf.TryAdd(segments[i], i);
            }
            rtree.Build(); // 并行查询前先构建，避免惰性构建的并发问题

            // 相交邻接表：判定与原实现相同（包络查询 + Intersects，结果包含自身）
            var adj = new JwXian[n][];
            Parallel.For(0, n, i =>
            {
                adj[i] = rtree.Query(lines[i].EnvelopeInternal)
                              .Where(seg => lines[indexOf[seg]].Intersects(lines[i]))
                              .ToArray();
            });

            bool excludeDegenerate = Drawing.Settings.ExcludeDegenerateRectangles;
            int excludedCount = 0;
            var nonDegenerateKeys = new HashSet<string>(StringComparer.Ordinal);
            var byVertex = new Dictionary<(double, double), List<List<JwXian>>>();
            // 2026年11月29日 矩形数の上限。梁の色なら矩形はおおよそ線数の 1/4（1 本の梁 = 4 本の線）だが、
            // 梁でない色（格子状の線など）では線どうしの組み合わせで矩形が爆発的に増え、後の「梁の識別」が
            // 終わらなくなる（2伏図.jww の lc1：線 119 本 → 矩形 15613 個）。上限を超えたらこの色では梁なしとする。
            int maxRects = Math.Max(MinRectangleCap, n * RectanglesPerLineCap);
            bool overflow = false;

            // 移植修复（解析结果不确定）：
            // 旧版在 Parallel.For 里按“线程完成先后”把矩形追加进 Mians，矩形顺序 → 梁的顺序 → 梁番号后缀（A/B…）
            // 因而同一图纸、同一设定每次解析的梁番号都可能不同。
            // 现在分两步：并行阶段只计算每条线段的候选矩形，然后按线段序号依次去重、生成 Mian
            // —— 结果与单线程顺序执行完全相同，且每次一致。
            var found = new List<(List<JWPoint> points, List<JwXian> rectangle, bool degenerate, string? key)>[n];
            var distinct = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
            int distinctCount = 0;
            Parallel.For(0, n, (i, state) =>
            {
                var local = new List<(List<JWPoint>, List<JwXian>, bool, string?)>();
                found[i] = local;
                var seg1 = segments[i];
                foreach (var seg2 in adj[i])
                {
                    if (Volatile.Read(ref overflow)) return;
                    if (XianEquals(seg2, seg1)) continue; // 跳过自身
                    foreach (var seg3 in adj[indexOf[seg2]])
                    {
                        if (XianEquals(seg3, seg1) || XianEquals(seg3, seg2)) continue;
                        foreach (var seg4 in adj[indexOf[seg3]])
                        {
                            if (XianEquals(seg4, seg1) || XianEquals(seg4, seg2) || XianEquals(seg4, seg3)) continue;
                            if (!IsRectangle(seg1, seg2, seg3, seg4, out var points)) continue;

                            var s1 = new JwXian(points[0], points[1]);
                            var s2 = new JwXian(points[1], points[2]);
                            var s3 = new JwXian(points[2], points[3]);
                            var s4 = new JwXian(points[3], points[0]);
                            var rectangle = new List<JwXian> { s1, s2, s3, s4 };
                            bool degenerate = HasRepeatedVertex(points);
                            string? key = degenerate ? null : EdgeSetKey(points);
                            local.Add((points, rectangle, degenerate, key));
                            // 重複を除いた矩形の数はスレッドの順序によらないので、上限の判定結果も毎回同じになる
                            if (key != null && distinct.TryAdd(key, 0) && Interlocked.Increment(ref distinctCount) > maxRects)
                            {
                                Volatile.Write(ref overflow, true);
                                state.Stop();
                                return;
                            }
                        }
                    }
                }
            });

            for (int i = 0; i < n && !overflow; i++)
            {
                foreach (var (points, rectangle, degenerate, key) in found[i])
                {
                    bool exists = degenerate
                        ? CandidatesSharingVertex(byVertex, points).Any(r => AreRectanglesEqual(r, rectangle))
                        : nonDegenerateKeys.Contains(key!);
                    if (exists) continue;

                    if (degenerate && excludeDegenerate)
                    {
                        // 试验开关开启：仍参与去重（登记到顶点索引），但不生成 Mian
                        excludedCount++;
                        foreach (var v in points.Select(VertexKey).Distinct())
                        {
                            if (!byVertex.TryGetValue(v, out var exList)) byVertex[v] = exList = new List<List<JwXian>>();
                            exList.Add(rectangle);
                        }
                        continue;
                    }

                    // 以下与原实现相同
                    JWMian m = new JWMian();
                    var storlst = rectangle.OrderByDescending(t => t.Distance());
                    var maxd = rectangle.OrderByDescending(t => t.Distance()).First();
                    var mind = storlst.Last();
                    m.Width = maxd.Distance();
                    m.Length = m.Width;
                    m.Height = mind.Distance();
                    bool isbiancha = false;
                    m.Jiaodu = maxd.Jiaodu(out isbiancha);
                    m.IsJiaoduPiancha = isbiancha;
                    m.Xians = new List<JwXian>(rectangle);
                    m.Points = points;
                    Mians.Add(m);

                    if (!degenerate) nonDegenerateKeys.Add(key!);
                    foreach (var v in points.Select(VertexKey).Distinct())
                    {
                        if (!byVertex.TryGetValue(v, out var list)) byVertex[v] = list = new List<List<JwXian>>();
                        list.Add(rectangle);
                    }
                    if (Mians.Count > maxRects)
                    {
                        overflow = true;
                        break;
                    }
                }
            }

            if (overflow)
            {
                int color = Drawing.Settings.BeamParseColor?.ColorNumber ?? -1;
                Log.Warn("梁の候補矩形が多すぎるため梁なしとする color={Color} 線 {Lines}本 矩形 {Rects}個超（上限 {Max}） file={File}",
                    color, n, Mians.Count, maxRects, LogFileName);
                SendMsg($"{color}番の色では梁の候補の矩形が {maxRects} 個を超えました（線 {n} 本）。梁の色ではない可能性が高いため、この色では梁を識別しません。");
                BeamRectangleOverflow = true;
                Mians = new List<JWMian>();
                return;
            }

            if (excludeDegenerate)
            {
                Log.Info("退化矩形を除外 {Count}件 (残り {Mians}件) file={File}", excludedCount, Mians.Count, LogFileName);
                if (excludedCount > 0) SendMsg($"面積0の候選矩形を {excludedCount} 件除外しました（設定：退化矩形を除外）");
            }
        }

        /// <summary>
        /// 精确复刻 a.Equals(b)：a 的两个端点都能在 b 的端点中找到（按 JwPointComparint：字符串相同且坐标 ==）。
        /// </summary>
        private static bool XianEquals(JwXian a, JwXian b)
        {
            if (ReferenceEquals(a, b)) return true;
            return PointIn(a.Pone, b) && PointIn(a.Ptwo, b);

            static bool PointIn(JWPoint p, JwXian x) => SamePoint(p, x.Pone) || SamePoint(p, x.Ptwo);
        }

        /// <summary>
        /// 与 JwPointComparint 一致：X、Y 用 == 比较，且 GetPointString 相同（仅 ±0 会使两者不一致）。
        /// </summary>
        private static bool SamePoint(JWPoint p, JWPoint q) => SameCoord(p.X, q.X) && SameCoord(p.Y, q.Y);

        private static bool SameCoord(double a, double b) =>
            a == b && (a != 0 || double.IsNegative(a) == double.IsNegative(b));

        /// <summary>任意两个顶点坐标相等（== 判定，偏保守：疑似退化即走精确比较路径）。</summary>
        private static bool HasRepeatedVertex(List<JWPoint> pts)
        {
            for (int i = 0; i < pts.Count; i++)
                for (int j = i + 1; j < pts.Count; j++)
                    if (pts[i].X == pts[j].X && pts[i].Y == pts[j].Y) return true;
            return false;
        }

        /// <summary>
        /// 非退化矩形的边集合键：每条边两端点按位排序，4 条边再排序。按位比较以区分 ±0（与 SamePoint 一致）。
        /// </summary>
        private static string EdgeSetKey(List<JWPoint> pts)
        {
            string P(JWPoint p) => BitConverter.DoubleToInt64Bits(p.X).ToString("X16") + BitConverter.DoubleToInt64Bits(p.Y).ToString("X16");
            var edges = new string[4];
            for (int i = 0; i < 4; i++)
            {
                string a = P(pts[i]), b = P(pts[(i + 1) % 4]);
                edges[i] = string.CompareOrdinal(a, b) <= 0 ? a + b : b + a;
            }
            Array.Sort(edges, StringComparer.Ordinal);
            return string.Concat(edges);
        }

        /// <summary>顶点索引键：±0 归一，作为候选筛选（超集即可，最终由 AreRectanglesEqual 精确判定）。</summary>
        private static (double, double) VertexKey(JWPoint p) => (p.X + 0.0, p.Y + 0.0);

        private static IEnumerable<List<JwXian>> CandidatesSharingVertex(
            Dictionary<(double, double), List<List<JwXian>>> byVertex, List<JWPoint> pts)
        {
            var seen = new HashSet<List<JwXian>>(ReferenceEqualityComparer.Instance);
            foreach (var v in pts.Select(VertexKey).Distinct())
                if (byVertex.TryGetValue(v, out var list))
                    foreach (var r in list)
                        if (seen.Add(r)) yield return r;
        }
    }
}
