using JwCore;

namespace JwShapeCommon
{
    /// <summary>
    /// 切断（梁在中途断开制作）的识别与切断梁的生成。
    ///
    /// 业务规则：
    ///   · 切断标记是一个有朝向的三角形（JwDirected），来源按「切断的绘制方式」与颜色设置决定：
    ///       绘制方式=线                   → 切断色的线围成的三角形
    ///       绘制方式=solid 且与柱同色      → 柱识别后剩下的三角形 solid
    ///       绘制方式=solid 且图纸上有切断色 solid → 这些 solid
    ///       否则                          → 块定义内的切断 solid / 切断线
    ///   · 标记接触某根梁、且朝向与梁垂直（水平梁朝上/下，垂直梁朝左/右）时，该梁在标记点切断。
    ///     一个标记只作用于第一根符合条件的梁。
    ///   · 有切断点的梁拆成子梁（BeamSpliteDouble），原梁作为父梁不再输出。
    /// </summary>
    public partial class JwFileHandle
    {
        /// <summary>识别出的切断标记</summary>
        public List<JwDirected> Directeds = new List<JwDirected>();

        /// <summary>被切断的父梁</summary>
        public List<JwBeam> ParentQieGeBeam = new List<JwBeam>();

        /// <summary>正在拆分的父梁（只接收这些梁在拆分时发出的部材追加通知）</summary>
        private HashSet<JwBeam>? _splittingBeams;

        #region 切断标记

        private void DetectCuttings()
        {
            var marks = Drawing.Settings.SpliteDrawingMethod == PillarDrawingMethod.Line
                ? FindCuttingTrianglesFromLines()
                : CollectCuttingMarksFromSolids();
            Directeds = marks.Distinct(new JwDirectedComparint()).ToList();
            AssignCuttingsToBeams(Directeds);
            if (IsAutoParse) RetryCuttingsWithWiderNear();
        }

        /// <summary>自動解析で継手の近接距離（NearSpliteMax）を広げるときの刻みと上限。</summary>
        public const double NearSpliteStep = 5;
        public const double NearSpliteLimit = 20;

        /// <summary>
        /// 2026年12月1日 自動解析で、実際に切断梁の判定に使った継手の近接距離（広げていなければ設定値）。
        /// </summary>
        public double NearSpliteMaxUsed { get; private set; }

        /// <summary>
        /// 2026年12月1日 自動解析：継手（切断標記）は見つかったのに、どの梁にも割り当たらない（切断梁が 0 本）場合、
        /// 継手の近接距離を 5 ずつ広げて割り当て直す。切断梁が見つかるか、上限 20 に達したら終わる。
        /// 割り当てが 0 件のときは梁に何も書き込まれていないので、そのまま割り当て直せる。
        /// 広げた値はこの図面の割り当てにだけ使い、終わったら設定値に戻す（次の図面は設定値から始める）。
        /// </summary>
        private void RetryCuttingsWithWiderNear()
        {
            double configured = Drawing.Settings.NearSpliteMax;
            NearSpliteMaxUsed = configured;
            if (Directeds.Count == 0 || _tempBeams.Any(b => b.HasQieGe)) return;

            try
            {
                double near = configured;
                while (near < NearSpliteLimit)
                {
                    near = Math.Min(near + NearSpliteStep, NearSpliteLimit);
                    Drawing.Settings.NearSpliteMax = near;
                    AssignCuttingsToBeams(Directeds);
                    int cut = _tempBeams.Count(b => b.HasQieGe);
                    Log.Info("継手の近接距離を {Near} に広げて切断梁を再判定 → {Cut}本 file={File}", near, cut, LogFileName);
                    if (cut > 0)
                    {
                        NearSpliteMaxUsed = near;
                        SendMsg($"継手 {Directeds.Count}個に対して切断梁が見つからないため、継手の近接距離を {configured} → {near} に広げました（切断梁 {cut}本）");
                        return;
                    }
                }
                SendMsg($"継手 {Directeds.Count}個が見つかりましたが、継手の近接距離を {NearSpliteLimit} まで広げても切断梁が見つかりません");
                Log.Warn("継手 {Count}個に対して近接距離 {Limit} でも切断梁なし file={File}", Directeds.Count, NearSpliteLimit, LogFileName);
            }
            finally
            {
                Drawing.Settings.NearSpliteMax = configured;
            }
        }

        private IEnumerable<JwDirected> FindCuttingTrianglesFromLines()
        {
            var lines = SenLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamSplitParseColor.ColorNumber).Select(ToXian).ToList();
            return new TriangleDetector().FindTriangles(lines);
        }

        /// <summary>2025年11月19日 针对切割柱子进行处理 增加三角线围成三角的识别</summary>
        private IEnumerable<JwDirected> CollectCuttingMarksFromSolids()
        {
            if (_pillarAndCuttingSameColor)
            {
                return _leftoverPillarTriangles.Select(b => new JwDirected(b)).Where(d => d.IsDirected).ToList();
            }
            if (_cuttingSolids.Count > 0)
            {
                return _cuttingSolids.Select(s => new JwDirected(s)).Where(d => d.IsDirected).ToList();
            }

            // 切断标记画在块（ブロック）定义内
            var marks = new List<JwDirected>();
            foreach (var block in JWWBlockLst)
            {
                if (_blockCuttingSolids.TryGetValue(block.m_nNumber, out var solids))
                    marks.Add(new JwDirected(block, solids));
            }
            foreach (var block in JWWBlockLst)
            {
                if (_blockCuttingSens.TryGetValue(block.m_nNumber, out var sens))
                    marks.Add(new JwDirected(block, sens));
            }
            return marks;
        }

        private void AssignCuttingsToBeams(IEnumerable<JwDirected> marks)
        {
            foreach (var mark in marks)
            {
                foreach (var beam in _tempBeams)
                {
                    if (beam.ContainsDirected(mark) || !beam.JieChuDirected(mark)) continue;

                    bool acrossBeam = beam.DirectionType == BeamDirectionType.Horizontal
                        ? mark.TaggDirect is TaggDirect.Up or TaggDirect.Down
                        : mark.TaggDirect is TaggDirect.Left or TaggDirect.Right;
                    if (!acrossBeam) continue;

                    beam.HasQieGe = true;
                    beam.QieGePoints.Add(mark.DirectPoint);
                    break;
                }
            }
        }

        #endregion

        #region 切断梁

        /// <summary>
        /// 有切断点的梁拆成子梁；Beams = 子梁 + 未切断的梁。
        /// 拆分时梁会通过全局事件通知新增的 B 部材，只在拆分期间订阅，且只接收本次正在拆分的梁发出的通知
        /// （原来在构造时订阅且从不退订：同一进程里先前创建的 JwFileHandle 也会收到之后其他图纸的部材）。
        /// </summary>
        private void SplitCutBeams()
        {
            var cutBeams = _tempBeams.Where(t => t.HasQieGe).ToList();
            var globalEvent = Drawing.Events;
            _splittingBeams = new HashSet<JwBeam>(cutBeams, ReferenceEqualityComparer.Instance);
            globalEvent.AddLinkPartEvent += OnSplitLinkPartAdded;
            try
            {
                foreach (var beam in cutBeams)
                {
                    Beams.AddRange(beam.BeamSpliteDouble());
                }
            }
            finally
            {
                globalEvent.AddLinkPartEvent -= OnSplitLinkPartAdded;
                _splittingBeams = null;
            }

            Beams.AddRange(_tempBeams.Where(t => !t.IsParentBeam));
            ParentQieGeBeam = cutBeams;

            HorizontalBeams = Beams.Where(t => t.DirectionType == BeamDirectionType.Horizontal).ToList();
            VerticalBeams = Beams.Where(t => t.DirectionType == BeamDirectionType.Vertical).ToList();
            BeamsCount = Beams.Count;
            HorizontalBeamsCount = HorizontalBeams.Count;
            VerticalBeamsCount = VerticalBeams.Count;
            Log.Debug("{Msg}", $"HorizontalBeams total:{HorizontalBeams.Count}");
            Log.Debug("{Msg}", $"VerticalBeams:{VerticalBeams.Count}");
            Log.Debug("{Msg}", $"Beams:{Beams.Count}");
        }

        /// <summary>拆分梁时新增的部材：同位置同方向没有部材时加入 AllLinkPart</summary>
        private void OnSplitLinkPartAdded(object? sender, AddLinkPartArgs e)
        {
            if (_splittingBeams == null || sender is not JwBeam beam || !_splittingBeams.Contains(beam)) return;
            if (e.LinkPart == null) return;
            if (!AllLinkPart.Any(t => t.BjCenterPoint == e.LinkPart.BjCenterPoint && t.Directed == e.LinkPart.Directed))
            {
                AllLinkPart.Add(e.LinkPart);
            }
        }

        #endregion
    }
}
