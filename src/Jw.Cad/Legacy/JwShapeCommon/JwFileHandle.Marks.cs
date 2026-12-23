using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 交叉线（×）标记：下階柱与追加穴。
    ///
    /// 业务规则：
    ///   · 同色的线两两贪心配对，相交的一对构成一个 × 标记，交点为标记中心（见 CrossingLinePairFinder）。
    ///   · 追加穴：标记中心所在的梁，在梁中心线上对应位置追加一个孔（前提：此处原本无孔）。
    ///   · 下階柱：标记中心所在的梁上打孔；标记位于梁中心线上（误差 0.02 以内）且上方没有柱时，
    ///     视为只有下階柱，按柱处理：打孔并在两侧生成 B 部材（附近已有部材时不重复）。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>追加穴标记（已落在梁上的）</summary>
        public List<JwAddedHoleMark> AddMarks = new List<JwAddedHoleMark>();

        /// <summary>下階柱标记（全部）</summary>
        private List<JwDownPillarMark> DownPillarMarks = new List<JwDownPillarMark>();

        /// <summary>識別した下階柱の件数（試行解析の比較用）</summary>
        public int DownPillarMarkCount => DownPillarMarks.Count;

        /// <summary>2026年12月1日 自動解析の過程の表示用（読み取りのみ）。</summary>
        public IReadOnlyList<JwDownPillarMark> DownPillarMarksForPreview => DownPillarMarks;

        /// <summary>允许的「标记在梁中心线上」误差</summary>
        private const double DownPillarCenterTolerance = 0.02;

        /// <summary>追加穴</summary>
        private void ParseAddedHoles()
        {
            AddMarks = new List<JwAddedHoleMark>();
            var marks = CrossingLinePairFinder.Find(_addedHoleSens.Select(ToXian).ToList())
                .Select(p => new JwAddedHoleMark { Id = Guid.NewGuid().ToString(), CenterPoint = p.Intersection, Line1 = p.First, Line2 = p.Second })
                .ToList();

            foreach (var beam in Beams)
            {
                foreach (var mark in marks.Where(m => !m.HasBeam && beam.Contains(m.CenterPoint)))
                {
                    mark.HasBeam = true;
                    mark.OwerBeam = beam;
                    mark.HoleCenter = beam.DirectionType == BeamDirectionType.Horizontal
                        ? new JWPoint(mark.CenterPoint.X, beam.Center)
                        : new JWPoint(beam.Center, mark.CenterPoint.Y);
                    beam.AddAnyHoleReturn(mark.HoleCenter, HoleCreateFrom.AddedHole, mark.CenterPoint);
                    AddMarks.Add(mark); // 暂时只增加了孔，没有增加金物的逻辑
                }
            }
        }

        /// <summary>下階柱。2026年3月15日 使用 block 的地方替换为 centerpoint</summary>
        private void ParseDownPillars()
        {
            var marks = CrossingLinePairFinder.Find(_downPillarSens.Select(ToXian).ToList())
                .Select(p => new JwDownPillarMark { Id = Guid.NewGuid().ToString(), CenterPoint = p.Intersection, Line1 = p.First, Line2 = p.Second })
                .ToList();
            DownPillarMarks = marks;

            foreach (var beam in Beams)
            {
                foreach (var mark in marks.Where(m => !m.HasBeam && beam.Contains(m.CenterPoint)))
                {
                    mark.HasBeam = true;
                    mark.OwerBeam = beam;
                    beam.AddAnyHole(mark.CenterPoint, HoleCreateFrom.DownPillar);
                }
            }

            foreach (var mark in marks.Where(m => m.HasBeam))
            {
                double offset = mark.OwerBeam.DirectionType == BeamDirectionType.Horizontal
                    ? mark.CenterPoint.Y - mark.OwerBeam.Center
                    : mark.CenterPoint.X - mark.OwerBeam.Center;
                if (Math.Abs(offset) <= DownPillarCenterTolerance)
                {
                    mark.IsInBeamCenter = true;
                }
            }

            // 条件一：在梁中心线上；条件二：上方有柱
            var centerMarks = marks.Where(t => t.IsInBeamCenter).ToList();
            var pillarCenters = (Pillars ?? new List<JwPillar>()).SelectMany(p => p.CenterPoints).ToList();
            foreach (var mark in centerMarks)
            {
                if (pillarCenters.Any(c => c.IsEqualsWithError(mark.CenterPoint, Drawing.Scale)))
                {
                    mark.HasPillar = true;
                }
            }

            foreach (var mark in centerMarks.Where(t => !t.HasPillar).ToList())
            {
                if (HasLinkPartNear(mark.CenterPoint)) continue;
                mark.OwerBeam.AddAnyHole(mark.CenterPoint, HoleCreateFrom.Pillar, null, false, false);
                AddBLinkPairs(mark.OwerBeam, mark.CenterPoint, isDownPillar: true);
            }
        }
    }

    /// <summary>
    /// 把一组线贪心配对成交叉标记（×）：按顺序，每条未用过的线与其后第一条未用过且相交的线配对。
    /// 处理过的线（无论是否配对成功）IsSelected 均被置为 true。
    /// </summary>
    internal static class CrossingLinePairFinder
    {
        public static List<(JwXian First, JwXian Second, JWPoint Intersection)> Find(List<JwXian> lines)
        {
            var pairs = new List<(JwXian, JwXian, JWPoint)>();
            for (int i = 0; i < lines.Count; i++)
            {
                var first = lines[i];
                if (first.IsSelected) continue;

                for (int j = i + 1; j < lines.Count; j++)
                {
                    var second = lines[j];
                    if (second.IsSelected) continue;

                    var intersector = new JwLineIntersector();
                    if (intersector.ComputeIntersect(first, second) == 1)
                    {
                        first.IsSelected = true;
                        second.IsSelected = true;
                        pairs.Add((first, second, intersector.IntersectionPoint));
                        break;
                    }
                }
                first.IsSelected = true;
            }
            return pairs;
        }
    }
}
