using System.Diagnostics;
using JwCore;
using JwwHelper;

namespace JwShapeCommon
{
    /// <summary>
    /// jww 图纸解析的入口（外观类）：读取图纸 → 按业务规则识别梁、柱、切断、连结等 → 生成画布与数据库实体。
    ///
    /// 坐标约定（参考 CSVﾌｫｰﾏｯﾄ V2.2）：
    ///   center 对应 csv 上面：左上角为原点，Y+ 向下，X+ 向右
    ///   top    对应 csv 右面：原点在中间，Y+ 向天，X+ 向右
    ///   bottom 对应 csv 左面：原点在中间，Y+ 向天，X+ 向右
    ///
    /// 调用顺序：ReadJwFile → FollowTheStep → CreateCanvas（或 BuildCanvas）→ CreateData。
    ///
    /// 代码按解析阶段拆分为以下 partial 文件（每个文件只负责一个业务阶段）：
    ///   JwFileHandle.cs              输入/上下文、读取、解析流水线（步骤顺序）
    ///   JwFileHandle.Classify.cs     按颜色把图元分到各识别用途（含块定义内的图元）
    ///   JwFileHandle.Beams.cs        梁线 → 矩形 → 梁；梁与梁的接触（胜方/败方、G 孔、B/BG 部材）
    ///   JwFileHandle.Rectangles.cs   由梁线找矩形（性能重写版）
    ///   JwFileHandle.Pillars.cs      柱的识别、柱与梁的归属（柱位置的 B 部材与孔）
    ///   JwFileHandle.Cutting.cs      切断位置的识别、切断梁的生成
    ///   JwFileHandle.Tags.cs         柱符号文字与柱的匹配
    ///   JwFileHandle.Marks.cs        下階柱、追加穴（交叉线标记）
    ///   JwFileHandle.Lianjie.cs      连结的识别、连结孔间隔判定
    ///   JwFileHandle.Revision.cs     B/BG 统计、最终修正（长度、梁符号）
    ///   JwFileHandle.Output.cs       画布与数据库实体的生成
    ///   JwFileHandle.Diagnostics.cs  步骤计时、进度通知、被降级处理的异常
    /// </summary>
    public partial class JwFileHandle
    {
        #region 输入与上下文

        private readonly string? _path;
        private readonly JwProjectMainData? _projectMaindata;
        private string? _floorName;

        /// <summary>2026年11月29日 解析後、保存（CreateData）の前に階名を変える（解析画面で階名を直せるように）。解析結果には影響しない。</summary>
        public void SetFloorName(string floorName)
        {
            _floorName = floorName;
            if (ProjectPathModel != null) ProjectPathModel.FloorName = floorName;
        }

        /// <summary>图纸比例的分母（1/_scale），取图纸第一个图层组的比例</summary>
        private double _scale;

        public JwProjectPathModel? ProjectPathModel;

        // 移植改造：
        // - 解析设定由参数传入（旧版读进程级静态变量 JwFileConsts）。
        // - 事件挂在本图纸的 JwDrawing.Events 上（旧版是进程级单例 GlobalEvent），只在本次解析内流动。
        // - 日志由参数传入；解析消息收集到 Messages。
        private readonly ParseSettings _settings;
        private readonly ParseLog Log;

        /// <summary>本图纸的上下文（缩尺、设定、事件）。读取文件头之后才有值。</summary>
        public JwDrawing Drawing { get; private set; }

        /// <summary>解析过程中的提示消息（旧版显示在解析窗口里）。</summary>
        public List<string> Messages { get; } = new List<string>();

        public bool IsSuccessRead { get; set; }

        /// <summary>
        /// 2026年11月29日 解析の中止（試行解析の上限時間用）。各ステップの開始時と、件数が膨らむ梁の接触の登記で確認し、
        /// 中止されていれば OperationCanceledException を投げる。既定（None）なら中止しない。
        /// </summary>
        public CancellationToken Cancellation { get; set; }

        private bool IsAutoParse => _settings.IsAutoParse;

        #endregion

        #region 构造

        public JwFileHandle(JwProjectPathModel model, ParseSettings settings, Microsoft.Extensions.Logging.ILogger logger = null)
        {
            ProjectPathModel = model;
            _path = model.Path;
            _projectMaindata = model.MainData;
            _floorName = model.FloorName;
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            Log = new ParseLog(logger);
        }

        #endregion

        #region 读取

        public void ReadJwFile()
        {
            ReportReadStart();
            var readWatch = Stopwatch.StartNew();
            try
            {
                if (string.IsNullOrEmpty(_path))
                {
                    IsSuccessRead = false;
                    return;
                }
                SendMsg("jwファイルの読み込みを開始します");
                Log.Info("jww読み込み開始 {Path}", _path);
                using var reader = new JwwReader();
                reader.Read(_path, OnJwwRead);
            }
            catch (Exception ex)
            {
                IsSuccessRead = false;
                ReadError = ex;
                Log.Error(ex, "jww読み込み失敗 {Path}", _path);
                SendMsg($"【エラー】jwファイルの読み込みに失敗しました: {ex.Message}");
            }
            finally
            {
                ReportReadEnd(readWatch.ElapsedMilliseconds); // 2026年11月22日 进度通知
            }
        }

        private void OnJwwRead(JwwReader reader)
        {
            _scale = reader.Header.m_adScale[0]; // 暂时取第一个
            SendMsg("scale : 1/" + _scale);
            Drawing = new JwDrawing(_scale, _settings);
            IsSuccessRead = true;
            ClassifyEntities(reader);
        }

        #endregion

        #region 解析流水线

        /// <summary>
        /// 按业务顺序执行全部识别步骤。先识别梁，再识别柱（柱依赖梁的中心线判断方向），
        /// 然后依次处理文字、切断、追加穴、下階柱、连结，最后修正长度并生成梁符号。
        /// 每一步用 Step 包装：记录耗时、通知进度，失败时抛出带步骤名的 ParseStepException。
        /// </summary>
        public void FollowTheStep()
        {
            if (!IsSuccessRead)
            {
                throw new ParseStepException("ファイル読み込み", nameof(ReadJwFile),
                    ReadError ?? new InvalidOperationException("jwファイルが読み込まれていません"));
            }
            SuppressedErrors.Clear();
            var total = Stopwatch.StartNew();

            Step("梁線の変換", nameof(BuildBeamsFromLines), BuildBeamsFromLines);
            Step("梁の識別", nameof(ResolveBeamTouches), ResolveBeamTouches,
                () => _tempBeams.Count == 0
                    ? $"⚠ {Drawing.Settings.BeamParseColor.ColorNumber}番の色では梁を識別できません"
                    : $"梁 {_tempBeams.Count}本");

            // 此时识别结果在 _tempBeams 中（Beams 要到「切断梁の生成」才填充）
            if (_tempBeams.Count == 0)
            {
                SendMsg($"{Drawing.Settings.BeamParseColor.ColorNumber}番の色ではビームを識別できません");
                Log.Warn("梁が識別されませんでした color={Color} file={File}", Drawing.Settings.BeamParseColor.ColorNumber, LogFileName);
            }

            Step("柱ソリッドの読み込み", nameof(BuildPillarBlocks), BuildPillarBlocks);
            Step("切断位置の識別", nameof(DetectCuttings), DetectCuttings);

            if (Drawing.Settings.PillarDrawingMethod == PillarDrawingMethod.Line)
                Step("柱の識別", nameof(ParsePillarsByLines), ParsePillarsByLines, PillarSummary);
            else
                Step("柱の識別", nameof(ParsePillarsByBlocks), ParsePillarsByBlocks, PillarSummary);

            // 2026年12月1日 自動解析：K柱の間隔から Ktype（900/910）を判定。梁符号（Revision）・MarkBeam より前に行う
            Step("K柱タイプの判定", nameof(InferKPillarType), InferKPillarType, () => $"Ktype {(int)Drawing.Settings.Ktype}");

            Step("柱と梁の関係判定", nameof(MarkPillarsOnBeams), MarkPillarsOnBeams);
            Step("ブロック帰属の判定", nameof(AttachPillarsToBeams), AttachPillarsToBeams);
            Step("文字の識別", nameof(ParseTags), ParseTags);
            Step("柱符号の対応付け", nameof(MatchTagsToPillars), MatchTagsToPillars, TagSummary);

            Step("切断梁の生成", nameof(SplitCutBeams), SplitCutBeams, () => $"梁 {Beams.Count}本");
            Step("B/BG数の集計", nameof(CountLinkParts), CountLinkParts, () => $"B {BBCount}・BG {BGCount}");
            if (Pillars == null || Pillars.Count == 0)
            {
                SendMsg($"色番号{Drawing.Settings.BeamPillarParseColor.ColorNumber}は柱を識別できません");
            }

            Step("追加穴の処理", nameof(ParseAddedHoles), ParseAddedHoles);
            Step("下階柱の識別", nameof(ParseDownPillars), ParseDownPillars);
            Step("連結の識別", nameof(ParseLianjie), ParseLianjie, () => $"連結 {LianjieSingles.Count}件");
            Step("連結間隔の判定", nameof(PairCloseLianjieHoles), PairCloseLianjieHoles);
            Step("最終補正", nameof(Revision), Revision, RevisionSummary);

            if (HasBeam)
            {
                // 逐根梁的明细只写入日志文件
                foreach (var item in Beams)
                {
                    Log.Debug("梁 {Beam}", item.ToString());
                }
                SendMsg($"梁 {Beams.Count}本・柱 {Pillars?.Count ?? 0}本・連結 {LianjieSingles.Count}件を識別しました");
            }

            ReportSuppressedSummary();
            Log.Info("解析完了 {Ms}ms beams={Beams} pillars={Pillars} file={File}",
                total.ElapsedMilliseconds, Beams.Count, Pillars?.Count ?? 0, LogFileName);
        }

        #endregion

        #region 公共小工具

        private void SendMsg(string msg, bool showTime = false)
        {
            Messages.Add(msg);
        }

        /// <summary>jww 的线 → 内部线段</summary>
        private static JwXian ToXian(JwwSen sen) =>
            new JwXian(new JWPoint(sen.m_start_x, sen.m_start_y), new JWPoint(sen.m_end_x, sen.m_end_y));

        #endregion
    }
}
