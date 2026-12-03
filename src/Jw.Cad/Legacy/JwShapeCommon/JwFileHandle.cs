using JwShapeCommon.Compat; // 旧版 using Sunny.UI 带来的 First()/Last() 语义，见 SunnyCollectionsCompat
using JwCore;
using JwShapeCommon.Model;
using JwwHelper;
using Microsoft.VisualBasic;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.Triangulate;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using static System.Reflection.Metadata.BlobBuilder;

namespace JwShapeCommon
{
    /// <summary>
    /// 参考 CSVﾌｫｰﾏｯﾄ V2.2
    /// 对照 center 对应 csv 上面 左上角为原点 Y+向下 X+向右
    /// top 对应 csv 右面 原点为 中间  Y+向天 X+向右
    /// bottom  对应 csv 左面 原点为 中间  Y+向天 X+向右
    /// </summary>
    public partial class JwFileHandle
    {

        #region 私有共有变量
        /// <summary>
        /// 左上
        /// </summary>
        public JWPoint? TopLeft { get; set; }

        /// <summary>
        /// 右上
        /// </summary>
        public JWPoint? TopRight { get; set; }

        /// <summary>
        /// 左下
        /// </summary>
        public JWPoint? BottomLeft { get; set; }

        /// <summary>
        /// 右下
        /// </summary>
        public JWPoint? BottomRight { get; set; }

        public double? Width { get; set; }
        public double? Height { get; set; }

        /// <summary>
        /// 已识别的所有点 记录
        /// </summary>
        public List<JWPoint> JwAllPoints = new List<JWPoint>();

        private string _path;

        public List<JwwSen> SenLst = new List<JwwSen>();

        public List<JwwSen> ParseSenLst = new List<JwwSen>();

        /// <summary>
        /// br 组件的交叉线
        /// </summary>
        public List<JwwSen> BRSenLst = new List<JwwSen>();

        /// <summary>
        /// 连接线集合
        /// </summary>
        public List<JwwSen> LianjieLst = new List<JwwSen>();

        /// <summary>
        /// 2026年3月7日 增加柱子识别方式 通过线围成闭合的形状 目前只处理矩形柱子 后续增加其他形状
        /// </summary>
        public List<JwwSen> PillarLines=new List<JwwSen>();

        public List<JwXian> PillarXians = new List<JwXian>();


        public List<JwwSolid> SolidLst = new List<JwwSolid>();

        public List<JwwBlock> JWWBlockLst = new List<JwwBlock>();

        /// <summary>
        /// 柱子识别方法
        /// </summary>
        public List<JwwSolid> ParseSolidLst = new List<JwwSolid>();

        /// <summary>
        /// 识别设计图内的block
        /// </summary>
        public List<JwwBlock> _tempBlocks = new List<JwwBlock>();

        /// <summary>
        /// 切割处理方法
        /// </summary>
        public List<JwwSolid> QieGeSolidLst = new List<JwwSolid>();

        public List<JwwMoji> MojiLst = new List<JwwMoji>();

        public List<JwwMoji> ParseMojiLst = new List<JwwMoji>();

        public List<JWMian> Mians { get; set; }
        private List<JWMian> _tempmians { get; set; }

        private List<JwXian> beamxians { get; set; }

        private List<JwXian> brXians { get; set; }

        private List<JWPoint> beampoints { get; set; }

        private List<string> beamxiantempids;
        private List<string> beamxianIds;

        /// <summary>
        /// 初次识辨出的块
        /// </summary>
        public List<JwBlock> _tempblocks { get; set; }

        public List<JwBlock> _yichublocks { get; set; }

        /// <summary>
        /// 合并后的矩形 block
        /// </summary>
        public List<JwBlock> RectangleBlocks { get; set; }

        /// <summary>
        /// 识别出的柱子
        /// </summary>
        public List<JwPillar> Pillars { get; set; }


        public bool IsSuccessRead { get; set; }



        private JwProjectMainData _projectMaindata;

        private string _floorName;

        public JwwHeader _jwwHeader { get; set; }

        private double _scale { get; set; }

        public int? MarkBeam { get; set; }

        private List<JwBlock> _pillaredothersanjiao = new List<JwBlock>();

        /// <summary>
        /// 判断 切割和柱是否同意颜色 样式
        /// </summary>
        private bool pillarsplitcolorxt = false;

        private bool pillarsplitstylext = false;

        public List<JwwSen> QuchongSenlst;

        public List<JwBeam> _tempBeams=new List<JwBeam>();

        public List<JwBeam> ParentQieGeBeam = new List<JwBeam>();

        public List<JwBeam> Beams=new List<JwBeam>();

        public int BeamsCount = 0;

        public int HorizontalBeamsCount = 0;

        public int VerticalBeamsCount = 0;

        public List<JwBeam> HorizontalBeams;

        public List<JwBeam> VerticalBeams;

        public List<double> RowsPointY { get; set; }

        public List<double> ColumnPointX { get; set; }

        public int BBCount { get; set; }

        public int BGCount { get; set; }

        /// <summary>
        /// 是否识别到beam
        /// </summary>
        public bool HasBeam = false;

        List<string> tempsquareid;
        /// <summary>
        /// 柱子总数
        /// </summary>
        public int PillarCount { get; set; }

        public int SinglePillarCount { get; set; }

        public int KPillarCount { get; set; }

        public bool HasPillar { get; set; }

        public List<JwTagg> _jwwmojitaggs = new List<JwTagg>();

        private List<JwDirected> _tempDirected = new List<JwDirected>();
        public List<JwDirected> Directeds;
        public bool HasCanvas { get; set; }

        public JwCanvas jwCanvas { get; set; }

        public JwProjectSubData? _subData { get; set; }

        public List<JwBeamData> _beamdatas = new List<JwBeamData>();

        public List<JwPillarData> _beampillarDatas = new List<JwPillarData>();

        public List<JwLinkPartData> _linkPartDatas = new List<JwLinkPartData>();

        public List<JwLianjieData> _lianjieDatas = new List<JwLianjieData>();

        public List<JwDownPillarData> _downPillarDatas=new List<JwDownPillarData>();

        public List<JwLinkPart> AllLinkPart = new List<JwLinkPart>();

        public List<JwLinkPart> IndependentLinkPart = new List<JwLinkPart>();

        public List<JwBeam> _baifanglianjie = new List<JwBeam>();

        public int GouJianZongshu { get; set; }

        /// <summary>
        /// 额外添加孔的线结合
        /// </summary>
        public List<JwwSen> EwaiSensLst = new List<JwwSen>();

        #endregion

        #region 构造函数
        // 移植改造：
        // - 解析设定由参数传入（旧版读进程级静态变量 JwFileConsts）。
        // - 旧版构造时订阅进程级单例 GlobalEvent 且从不取消，之前创建的每个 JwFileHandle 都会收到后来解析的事件；
        //   现在事件挂在本图纸的 JwDrawing.Events 上（读取文件头、得知缩尺后创建），只在本次解析内流动。
        // - 日志由参数传入；解析消息收集到 Messages。
        public JwProjectPathModel ProjectPathModel;

        private readonly ParseSettings _settings;
        private readonly ParseLog Log;

        /// <summary>本图纸的上下文（缩尺、设定、事件）。读取文件头之后才有值。</summary>
        public JwDrawing Drawing { get; private set; }

        /// <summary>解析过程中的提示消息（旧版显示在解析窗口里）。</summary>
        public List<string> Messages { get; } = new List<string>();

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
            var readWatch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (string.IsNullOrEmpty(_path))
                {
                    IsSuccessRead = false;
                    return;
                }
                SendMsg("jwファイルの読み込みを開始します");
                Log.Info("jww読み込み開始 {Path}", _path);
                // 原生 JwwHelper 非线程安全：读取必须串行（见 JwwNative）
                lock (JwwNative.Sync)
                {
                    using (var reader = new JwwHelper.JwwReader())
                    {
                        reader.Read(_path, Completed);
                    }
                }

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

        private void Completed(JwwReader A_0)
        {
            //AreadyRead = A_0;
            var header = A_0.Header;
            _scale = header.m_adScale[0];//暂时取第一个 
            SendMsg("scale : 1/" + _scale.ToString());
            Drawing = new JwDrawing(_scale, _settings);
            Drawing.Events.AddLinkPartEvent += AddLinkPartEvent;
            IsSuccessRead = true;
            ParseBySetting(A_0);//对文件读取内容处理 初步处理
        }

        #endregion

        private void SendMsg(string msg,bool st=false)
        {
            Messages.Add(msg);
        }


        /// <summary>
        /// frist 先识别beam 然后识别柱子  柱子根据梁的范围进行确认
        /// 2025年4月6日 createBeamAbsolutePD();
        /// </summary>
        public void FollowTheStep()
        {
            // 2026年11月21日 每一步用 Step 包装：记录耗时，失败时抛出带步骤名的 ParseStepException
            if (!IsSuccessRead)
            {
                throw new ParseStepException("ファイル読み込み", nameof(ReadJwFile),
                    ReadError ?? new InvalidOperationException("jwファイルが読み込まれていません"));
            }
            SuppressedErrors.Clear();
            var total = System.Diagnostics.Stopwatch.StartNew();

            Step("梁線の変換", nameof(ChangeJwXianFromJwwSen), ChangeJwXianFromJwwSen);//jwwSen到jwxian处理
            Step("梁の識別", nameof(JudgmentJieChu3), JudgmentJieChu3,
                () => (_tempBeams?.Count ?? 0) == 0
                    ? $"⚠ {Drawing.Settings.BeamParseColor?.ColorNumber}番の色では梁を識別できません"
                    : $"梁 {_tempBeams.Count}本");



            // 2026年11月21日 此时识别结果在 _tempBeams 中（Beams 要到 CreateQieGeBeams 才填充），原来检查 Beams 必然误报
            if (_tempBeams == null || _tempBeams.Count == 0)
            {
                var errbeamstr = string.Format("{0}番の色ではビームを識別できません", Drawing.Settings.BeamParseColor.ColorNumber);
                SendMsg(errbeamstr);
                Log.Warn("梁が識別されませんでした color={Color} file={File}", Drawing.Settings.BeamParseColor.ColorNumber, LogFileName);
            }

            Step("柱ソリッドの読み込み", nameof(ChangePillarFromJwwSolid), ChangePillarFromJwwSolid);//处理文件solid
            //ChangeQieGeSolis();//读取切割点内容
            Step("切断位置の識別", nameof(Findqiege), Findqiege);


            if (Drawing.Settings.PillarDrawingMethod == PillarDrawingMethod.Line)
            {
                Step("柱の識別", nameof(ParsePillarsByXians), ParsePillarsByXians, PillarSummary);
            }
            else
            {
                Step("柱の識別", nameof(ParseSquareCreatePillar), ParseSquareCreatePillar, PillarSummary);//对处处理的pillar 精加工
            }

            Step("K柱タイプの判定", nameof(InferKPillarType), InferKPillarType,
                () => $"Ktype {(int)Drawing.Settings.Ktype}");

            Step("柱と梁の関係判定", nameof(judgePillarBeam), judgePillarBeam);
            //parsePillarBeam();
            Step("ブロック帰属の判定", nameof(panduanBlockGuishu), panduanBlockGuishu);
            //Thread.Sleep(3000);
            Step("文字の識別(1)", nameof(ChangeJwwEnojiToText), ChangeJwwEnojiToText);//文件内文字处理 待完善
            Step("文字の識別(2)", nameof(SecondExtendTextPillar), SecondExtendTextPillar);
            Step("文字の識別(3)", nameof(ThirdExtendTextPillar), ThirdExtendTextPillar);
            Step("文字の識別(4)", nameof(LastTextPillar), LastTextPillar);

            Step("切断梁の生成", nameof(CreateQieGeBeams), CreateQieGeBeams, () => $"梁 {Beams?.Count ?? 0}本");//生成具体的beam
            Step("B/BG数の集計", nameof(StatisticalBBGquantity), StatisticalBBGquantity, () => $"B {BBCount}・BG {BGCount}");
            if (Pillars==null|| Pillars.Count == 0)
            {
                var errbeamstr = string.Format("色番号{0}は柱を識別できません", Drawing.Settings.BeamPillarParseColor.ColorNumber);
                SendMsg(errbeamstr);
            }
            //panduanBeamduankou();//好像已经没什么用了

            //生成beam 的每个标记位置点

            //createBeamAbsolutePD();
            Step("追加穴の処理", nameof(ewaikongHandle), ewaikongHandle);
            Step("下階柱の識別", nameof(parseDownPillars), parseDownPillars);
            Step("連結の識別", nameof(parsenLianjie), parsenLianjie, () => $"連結 {LianjieSingles?.Count ?? 0}件");//寻找连接线

            Step("連結間隔の判定", nameof(JudgementSpacing), JudgementSpacing);

            //在之前判断链接件之间距离是否
            Step("最終補正", nameof(Revision), Revision, RevisionSummary);

            if (HasBeam)
            {
                // 2026年11月22日 逐根梁的明细只写入日志文件（原来全部输出到解析日志窗口，数百行难以阅读）
                foreach (var item in Beams)
                {
                    Log.Debug("梁 {Beam}", item.ToString());
                }
                SendMsg($"梁 {Beams.Count}本・柱 {Pillars?.Count ?? 0}本・連結 {LianjieSingles?.Count ?? 0}件を識別しました");
            }

            ReportSuppressedSummary();
            Log.Info("解析完了 {Ms}ms beams={Beams} pillars={Pillars} file={File}",
                total.ElapsedMilliseconds, Beams?.Count ?? 0, Pillars?.Count ?? 0, LogFileName);
        }

        /// <summary>
        /// 自動解析時、柱の識別後に K 柱の型（KPillarType）を判定する。
        /// K 柱の 2 つの正方形の中心間距離 × 縮尺 が 900 か 910 になる。間隔（mm、整数に丸め）ごとに K 柱を数え、
        /// 最も多い間隔を採用し、900/910 ちょうどでなければ誤差の小さい方とする。判定した値は Ktype と各 K 柱に反映する。
        /// K 柱が無い図面、または自動判定が無効な解析では Ktype を変えない。（旧版 JwFileHandle.InferKPillarType の移植）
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

        int nownumber = -1;

        /// <summary>
        /// 需要增加 多种块类型
        /// </summary>
        public void ParseBySetting(JwwReader jwwReader)
        {
            //
            foreach (var s in jwwReader.DataListList)
            {
                _dictionarytempblocklst.Add(s.m_nNumber, new List<JwwSolid>());
                nownumber = s.m_nNumber;
                s.EnumerateDataList(jwblockread);
            }

            var dataList = jwwReader.DataList;
            foreach(var data in dataList)
            {
                string typename = data.GetType().Name;
                if (typename == "JwwSen")//线
                {
                    var sen = data as JwwSen;
                    //if(sen?.m_nPenColor==Drawing.Settings.BeamParseColor.ColorNumber)
                    //{
                    //    ParseSenLst.Add(sen);
                    //}
                    SenLst.Add(sen);
                }
                if (typename == "JwwSolid")//块
                {
                    var solid=data as JwwSolid;
                    SolidLst.Add(solid);
                }
                if (typename == "JwwMoji")//文字
                {
                    var moji=data as JwwMoji;
                    MojiLst.Add(moji);
                }
                if (typename == "JwwBlock")
                {
                    var block = data as JwwBlock;
                    JWWBlockLst.Add(block);
                }
            }
            
            if(SenLst.Count > 0)
            {
                ParseSenLst = SenLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamParseColor.ColorNumber).ToList();
                //BRSenLst = SenLst.Where(t => t.m_nPenColor == Drawing.Settings.BRParseColore && t.m_nPenStyle == JwConstants.BRParseStyle).ToList();
                BRSenLst = SenLst.Where(t => t.m_nPenColor == Drawing.Settings.BRParseColore).ToList();

                //2025年5月20日
                LianjieLst = SenLst.Where(t => t.m_nPenColor == Drawing.Settings.LianjieParseColor.ColorNumber).ToList();
                //2026年4月25日
                EwaiSensLst=SenLst.Where(t => t.m_nPenColor == Drawing.Settings.EWaiKongColor.ColorNumber).ToList();
                //2026年3月7日
                if (Drawing.Settings.PillarDrawingMethod == PillarDrawingMethod.Line)
                {
                    PillarLines = SenLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamPillarParseColor.ColorNumber).ToList();
                }

            }

            if(SolidLst.Count > 0)
            {
                ParseSolidLst = SolidLst;
                QieGeSolidLst = SolidLst;
                pillarsplitcolorxt = Drawing.Settings.BeamPillarParseColor.ColorNumber == Drawing.Settings.BeamSplitParseColor.ColorNumber;
                //pillarsplitstylext = Drawing.Settings.PillarPenStyle.StyleNumber == Drawing.Settings.SplitPenStyle.StyleNumber;
                //if (Drawing.Settings.PillarPenStyle!=null)
                //{
                //    ParseSolidLst = ParseSolidLst.Where(t => t.m_nPenStyle == Convert.ToByte(Drawing.Settings.PillarPenStyle.StyleNumber)).ToList();
                //}
                if(Drawing.Settings.BeamPillarParseColor!=null)
                {
                    ParseSolidLst = ParseSolidLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamPillarParseColor.ColorNumber).ToList();
                }
                //if (Drawing.Settings.SplitPenStyle != null)
                //{
                //    QieGeSolidLst = QieGeSolidLst.Where(t => t.m_nPenStyle == Convert.ToByte(Drawing.Settings.SplitPenStyle.StyleNumber)).ToList();
                //}
                if (Drawing.Settings.BeamSplitParseColor != null)
                {
                    QieGeSolidLst = QieGeSolidLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamSplitParseColor.ColorNumber).ToList();
                }
                //ParseSolidLst = SolidLst.Where(t=>t.m_nPenColor==Drawing.Settings.BeamPillarParseColor.ColorNumber).ToList();
                //QieGeSolidLst=SolidLst.Where(t=>t.m_nPenColor==Drawing.Settings.BeamSplitParseColor.ColorNumber).ToList();  
            }
            if(MojiLst.Count > 0)
            {
                ParseMojiLst=MojiLst.Where(t=>t.m_nPenColor==Drawing.Settings.BeamSymbolTextColor.ColorNumber).ToList();
            }

        }
        Dictionary<int, List<JwwSolid>> _dictionarytempblocklst = new Dictionary<int, List<JwwSolid>>();

        /// <summary>
        /// 分割的三角块
        /// </summary>
        Dictionary<int, List<JwwSolid>> _dictionarytempfengelst = new Dictionary<int, List<JwwSolid>>();

        /// <summary>
        /// 分割的线组
        /// </summary>
        Dictionary<int, List<JwwSen>> _dictionarytempsenfengelst = new Dictionary<int, List<JwwSen>>();

        List<JwwData> _tempblocklist = new List<JwwData>();

        bool jwblockread(JwwData jd)
        {
            if (nownumber!=-1)
            {
                string typename = jd.GetType().Name;
                if (typename == "JwwBlock")
                {
                    var bl = jd as JwwBlock;
                    if (_dictionarytempblocklst.Keys.Contains(bl.m_nNumber))
                    {
                        _dictionarytempblocklst[nownumber] = _dictionarytempblocklst[bl.m_nNumber];
                    }
                }
                if (typename == "JwwSolid")
                {
                    if(jd.m_nPenColor == Drawing.Settings.BeamPillarParseColor.ColorNumber)
                    {
                        var solid = jd as JwwSolid;
                        if(!_dictionarytempblocklst.Keys.Contains(nownumber))
                        {
                            _dictionarytempblocklst.Add(nownumber, new List<JwwSolid>());
                            _dictionarytempblocklst[nownumber].Add(solid);
                        }
                        else
                        {
                            _dictionarytempblocklst[nownumber].Add(solid);
                        }
                    }
                    if (jd.m_nPenColor == Drawing.Settings.BeamSplitParseColor.ColorNumber)
                    {
                        var solid = jd as JwwSolid;
                        if(!_dictionarytempfengelst.Keys.Contains(nownumber))
                        {
                            _dictionarytempfengelst.Add(nownumber, new List<JwwSolid>());
                            _dictionarytempfengelst[nownumber].Add(solid);
                        }
                        else
                        {
                            
                            _dictionarytempfengelst[nownumber].Add(solid);
                        }
                        
                    }
                }
                if(typename == "JwwSen")
                {
                    if (jd.m_nPenColor == Drawing.Settings.BeamSplitParseColor.ColorNumber)
                    {
                        var sen = jd as JwwSen;
                        if (!_dictionarytempsenfengelst.Keys.Contains(nownumber))
                        {
                            _dictionarytempsenfengelst.Add(nownumber, new List<JwwSen>());
                            _dictionarytempsenfengelst[nownumber].Add(sen);
                        }
                        else
                        {
                            _dictionarytempsenfengelst[nownumber].Add(sen);
                        }
                        
                    }
                }
                //_tempblocklist.Add(jd);
                return true;
            }
            else
            {
                return false;
            }
            
        }


        /// <summary>
        /// beam 线处理方法
        /// 2024年9月23日 需要处理重叠线，取合并
        /// </summary>
        private void ChangeJwXianFromJwwSen()
        {
            if(ParseSenLst.Count > 0)
            {
                List<JwXian> tempxians = new List<JwXian>();
                beamxians = new List<JwXian>();
                beampoints = new List<JWPoint>();
                beamxianIds = new List<string>();
                QuchongSenlst = ParseSenLst.Distinct(new JwSenComparint()).ToList();
                foreach (var sen in QuchongSenlst)
                {
                    JWPoint ps = new JWPoint(sen.m_start_x, sen.m_start_y);
                    JWPoint pe = new JWPoint(sen.m_end_x, sen.m_end_y);
                    JwXian j = new JwXian(ps, pe);
                    tempxians.Add(j);
                    //beamxianIds.Add(j.Id);
                    //beamxians.Add(j);
                    //beampoints.AddRange(j.GetXianPoints());
                    //JwAllPoints.Add(ps);
                }
                mergeoverlappingline(tempxians);//
                var l = beamxians;
                beamxians=beamxians.Distinct(new JwXianComparint()).ToList();

                //ConvertXiantoMians();
                // createRectangle();
                FindRectangles(beamxians);

                if (Mians.Count > 0)
                {
                    PareBeamByMian();
                }
            }
            if(PillarLines.Count > 0)
            {
                foreach(var sen in PillarLines)
                {
                    JWPoint ps = new JWPoint(sen.m_start_x, sen.m_start_y);
                    JWPoint pe = new JWPoint(sen.m_end_x, sen.m_end_y);
                    JwXian j = new JwXian(ps, pe);
                    PillarXians.Add(j);
                    //beampoints.AddRange(j.GetXianPoints());
                    //JwAllPoints.Add(ps);
                }
            }
        }


        // FindRectangles 已移至 JwFileHandle.Rectangles.cs（2026年11月21日 性能重写）

        private bool AreRectanglesEqual(List<JwXian> rect1, List<JwXian> rect2)
        {
            int i = rect1.Except(rect2,new JwXianComparint()).Count();
            return i == 0;
            //return rect1.All(seg => rect2.Contains(seg,new JwXianComparint())) && rect2.All(seg => rect1.Contains(seg, new JwXianComparint()));
        }

        private bool IsRectangle(JwXian seg1, JwXian seg2, JwXian seg3, JwXian seg4, out List<JWPoint> interpoints)
        {
            // 获取四条线段的所有交点
            var intersections = new HashSet<JWPoint>()
            {
                GetIntersection(seg1, seg2) ?? new JWPoint(false),
                GetIntersection(seg1, seg3) ?? new JWPoint(false),
                GetIntersection(seg1, seg4) ?? new JWPoint(false),
                GetIntersection(seg2, seg3) ?? new JWPoint(false),
                GetIntersection(seg2, seg4) ?? new JWPoint(false),
                GetIntersection(seg3, seg4) ?? new JWPoint(false)
            };

            // 移除无效的交点（不相交的情况）
            //intersections.RemoveWhere(p => double.IsNaN(p.X) || double.IsNaN(p.Y));
            intersections.RemoveWhere(p => !p.IsValid);
            // 如果没有四个交点，则不能组成矩形
            // 2026年11月21日 先判断再排序：4 条线两两平行（如共线重叠）时交点为空，
            // 原来对空列表排序会在 SortPointsClockwise 的 Average 处抛出 "Sequence contains no elements"，导致整个解析失败
            if (intersections.Count != 4)
            {
                interpoints = new List<JWPoint>();
                return false;
            }
            var points = SortPointsClockwise(new List<JWPoint>(intersections));//按照极坐标排序
            interpoints = points;
            //return IsRectangleFromPoints(points);
            return true;
            //if(points.Count != 4) 
            //    return false; 
            // 检查是否形成矩形

        }


        /// <summary>
        /// 按照极坐标排序
        /// </summary>
        /// <param name="points"></param>
        /// <returns></returns>
        private List<JWPoint> SortPointsClockwise(List<JWPoint> points)
        {
            // 计算中心点
            double centerX = points.Average(p => p.X);
            double centerY = points.Average(p => p.Y);

            // 按极角排序
            return points.OrderBy(p => Math.Atan2(p.Y - centerY, p.X - centerX)).ToList();
        }

        private bool IsRectangleFromPoints(List<JWPoint> points)
        {
            points = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
            var orderedPoints = new List<JWPoint>
        {
            points[0], // 左下角
            points[1], // 右下角
            points[3], // 右上角
            points[2]  // 左上角
        };
            // 计算所有边的向量
            var vectors = new List<JWPoint>
        {
            new JWPoint(orderedPoints[1].X - orderedPoints[0].X, orderedPoints[1].Y - orderedPoints[0].Y),
            new JWPoint(orderedPoints[2].X - orderedPoints[1].X, orderedPoints[2].Y - orderedPoints[1].Y),
            new JWPoint(orderedPoints[3].X - orderedPoints[2].X, orderedPoints[3].Y - orderedPoints[2].Y),
            new JWPoint(orderedPoints[0].X - orderedPoints[3].X, orderedPoints[0].Y - orderedPoints[3].Y)
        };

            // 检查对边是否平行（叉积为零）
            for (int i = 0; i < 2; i++)
            {
                int j = (i + 2) % 4;
                double crossProduct = vectors[i].X * vectors[j].Y - vectors[i].Y * vectors[j].X;
                if (Math.Abs(crossProduct) > 0)
                    return false;
            }
            //// 检查相邻边是否垂直（点积为零）
            //for (int i = 0; i < 4; i++)
            //{
            //    int j = (i + 1) % 4;
            //    double dotProduct = vectors[i].X * vectors[j].X + vectors[i].Y * vectors[j].Y;
            //    if (Math.Abs(dotProduct) > 1e-10)
            //        return false;
            //}
            return true;
        }

        private JWPoint? GetIntersection(JwXian seg1, JwXian seg2)
        {
            // 计算两条线段的交点
            double x1 = seg1.Pone.X*1000000, y1 = seg1.Pone.Y * 1000000;
            double x2 = seg1.Ptwo.X * 1000000, y2 = seg1.Ptwo.Y * 1000000;
            double x3 = seg2.Pone.X * 1000000, y3 = seg2.Pone.Y * 1000000;
            double x4 = seg2.Ptwo.X * 1000000, y4 = seg2.Ptwo.Y * 1000000;

            double denom = (x1 - x2) * (y3 - y4) - (y1 - y2) * (x3 - x4);
            if (Math.Abs(denom) < 1e-10) // 平行或重合
                return null;

            //double t = Math.Round(((x1 - x3) * (y3 - y4) - (y1 - y3) * (x3 - x4)) / denom,0);
            //double u = Math.Round(-((x1 - x2) * (y1 - y3) - (y1 - y2) * (x1 - x3)) / denom,0);

            //if (t >= 0 && t <= 1 && u >= 0 && u <= 1) // 交点在线段上
            //{
            //    double x = x1 + t * (x2 - x1);
            //    double y = y1 + t * (y2 - y1);
            //    return new JWPoint(x, y);
            //}
            //if (Math.Abs(denom) < 1e-10) // 平行或重合
            //    return null;

            double t = ((x1 - x3) * (y3 - y4) - (y1 - y3) * (x3 - x4)) / denom;
            double u = -((x1 - x2) * (y1 - y3) - (y1 - y2) * (x1 - x3)) / denom;

            if (t >= 0 && t <= 1 && u >= 0 && u <= 1) // 交点在线段上
            {
                double x = Math.Round( (x1 + t * (x2 - x1))/1000000,6);
                double y =Math.Round( (y1 + t * (y2 - y1))/1000000,6);
                return new JWPoint(x, y);
            }


            return null; // 交点不在线段上
        }

        /// <summary>
        /// 暂时合并一轮 测试情况
        /// </summary>
        /// <param name="lines"></param>
        //private void mergeoverlappingline(List<JwXian> lines)
        //{
        //    if (lines.Count > 2)
        //    {
        //        for (var i = 0; i < lines.Count; i++)
        //        {
        //            var isadd = true;
        //            for(var j = i+1; j < lines.Count; j++)
        //            {
        //               var q= lines[i].LineOverLapping(lines[j]);
        //                if (q.IsOverLapping)
        //                {
        //                    isadd = false;
        //                    beamxians.Add(q.MergeLine);
        //                    beamxianIds.Add(q.MergeLine.Id);
        //                    beampoints.AddRange(q.MergeLine.GetXianPoints());
        //                    JwAllPoints.AddRange(q.MergeLine.GetXianPoints());
        //                }
        //            }
        //            if (isadd && (!lines[i].IsMerge))
        //            {
        //                beamxians.Add(lines[i]);
        //                beamxianIds.Add(lines[i].Id);
        //                beampoints.AddRange(lines[i].GetXianPoints());
        //                JwAllPoints.AddRange(lines[i].GetXianPoints());
        //            }
        //        }
        //    }
        //    else
        //    {
        //        beamxians = lines;
        //    }
        //}

        private void mergeoverlappingline(List<JwXian> lines)
        {
            if (lines.Count > 2)
            {
                for (var i = 0; i < lines.Count; i++)
                {
                    var isadd = true;
                    for (var j = i + 1; j < lines.Count; j++)
                    {
                        //segment1.OverlapsWith(segment2)
                        var q = lines[i].OverlapsWith(lines[j]);
                        if (q)
                        {
                            isadd = false;
                            JwXian mergedSegment = lines[i].Merge(lines[j]);
                            beamxians.Add(mergedSegment);
                            beamxianIds.Add(mergedSegment.Id);
                            beampoints.AddRange(mergedSegment.GetXianPoints());
                            JwAllPoints.AddRange(mergedSegment.GetXianPoints());
                        }
                    }
                    if (isadd && (!lines[i].IsMerge))
                    {
                        beamxians.Add(lines[i]);
                        beamxianIds.Add(lines[i].Id);
                        beampoints.AddRange(lines[i].GetXianPoints());
                        JwAllPoints.AddRange(lines[i].GetXianPoints());
                    }
                }
            }
            else
            {
                beamxians = lines;
            }
        }
        /// <summary>
        /// BR组件 sen解析处理 2024年9月30日
        /// 构建br类 含 两条相交的 xian
        /// </summary>
        private void brParseBySetting()
        {
            brXians = new List<JwXian>();
            if (BRSenLst.Count > 0)
            {
                foreach (var sen in BRSenLst)
                {
                    JWPoint ps = new JWPoint(sen.m_start_x, sen.m_start_y);
                    JWPoint pe = new JWPoint(sen.m_end_x, sen.m_end_y);
                    JwXian j = new JwXian(ps, pe);
                    brXians.Add(j);
                }
            }
        }

        /// <summary>
        /// 存放 x坐标值
        /// </summary>
        private List<double> _chuzhiceneters=new List<double>();

        /// <summary>
        /// 存放 y坐标值
        /// </summary>
        private List<double> _shuipingceneters = new List<double>();

        /// <summary>
        /// 临时beams生成
        /// </summary>
        private void PareBeamByMian()
        {
            Beams = new List<JwBeam>();
            _tempBeams = new List<JwBeam>();
            foreach (var item in Mians)
            {
                var b = new JwBeam(Drawing, item, true);
                if (b.DirectionType == BeamDirectionType.Horizontal)
                {
                    _shuipingceneters.Add(b.Center);
                }
                else if(b.DirectionType==BeamDirectionType.Vertical)
                {
                    _chuzhiceneters.Add(b.Center);
                }

                    _tempBeams.Add(b);
                //_tempBeams.Add(new JwBeam(item));
                //if (item.IsClosedLoop)
                //{
                //    _tempBeams.Add(new JwBeam(item));
                //}

            }
            //_tempBeams= _tempBeams.Distinct(new beam)
        }

        /// <summary>
        /// 极坐标排序后点 生成beam
        /// </summary>
        private void PareBeamByMian(bool flage)
        {
            Beams = new List<JwBeam>();
            _tempBeams = new List<JwBeam>();
            foreach (var item in Mians)
            {
                _tempBeams.Add(new JwBeam(Drawing, item));
                //if (item.IsClosedLoop)
                //{
                //    _tempBeams.Add(new JwBeam(item));
                //}

            }
            //_tempBeams= _tempBeams.Distinct(new beam)
        }

        /// <summary>
        /// 2026年3月7日 根据线段生成柱子 目前是根据矩形的线段生成 后续增加根据单线生成柱子
        /// </summary>
        private void ParsePillarsByXians()
        {
            if (PillarXians.Count > 0)
            {
                clearPillarXians();
                PillarXians = PillarXians.Where(t => !t.IsSelected).ToList();
                Pillars = new List<JwPillar>();
                var extractor = new PillarFeatureExtractor(Drawing, squareSideLength: 1);
                Pillars = extractor.Extract(PillarXians);
                SinglePillarCount = Pillars.Where(t => t.BaseType==PillarBaseType.SinglePillar).Count();
                Log.Debug("{Msg}", string.Format("singlepillarcount is {0}{1}", SinglePillarCount, Environment.NewLine));
                KPillarCount = Pillars.Where(t => t.BaseType == PillarBaseType.KPillar).Count();
                Log.Debug("{Msg}", string.Format("KPillarCount is {0}{1}", KPillarCount, Environment.NewLine));
            }
        }

        private void clearPillarXians()
        {
            for (var i = 0; i < PillarXians.Count; i++)
            {
                var seg1= PillarXians[i];
                if (!seg1.IsSelected)
                {
                    for (int j = i + 1; j < PillarXians.Count; j++)
                    {
                        var seg2= PillarXians[j];
                        //if (!seg2.IsSelected)
                        //{

                        //}
                        JwLineIntersector lineIntersector = new JwLineIntersector();
                        if (lineIntersector.ComputeIntersect(seg1, seg2) == 1)
                        {
                            seg2.IsSelected = true;
                            seg1.IsSelected = true;
                        }
                    }
                }
            }
        }


        /// <summary>
        /// 第一阶段识别出矩形 solid
        /// 前提柱子为举行 或多个举行组成K型
        /// </summary>
        public void ChangePillarFromJwwSolid()
         {
            _tempblocks = new List<JwBlock>();
            _yichublocks = new List<JwBlock>();
            RectangleBlocks = new List<JwBlock>();
            double beammaxx = Drawing.Settings.MaxBeamScope;// 200;
            double beamminx = -Drawing.Settings.MaxBeamScope; 
            double beammaxy = Drawing.Settings.MaxBeamScope;
            double beamminy = -Drawing.Settings.MaxBeamScope;
            List<JWPoint> ptsbeams=new List<JWPoint>();
            if (Beams?.Count > 0)
            {
                Beams.ForEach(t =>
                {
                    ptsbeams.Add(t.TopLeft);
                    ptsbeams.Add(t.TopRight);
                    ptsbeams.Add(t.BottomLeft);
                    ptsbeams.Add(t.BottomRight);
                });
                beammaxx = ptsbeams.Select(t => t.X).Max();
                beamminx = ptsbeams.Select(t => t.X).Min();

                beammaxy = ptsbeams.Select(t => t.Y).Max();
                beamminy = ptsbeams.Select(t => t.Y).Min();
                //RectangleBlocks = RectangleBlocks.Where(t => t.CenterPoint.X>(beamminx-1/_scale)&&t.CenterPoint.X<(beammaxx+1/_scale)&&t.CenterPoint.Y>(beamminy-1/_scale)&&t.CenterPoint.Y<(beammaxy+1/_scale)).ToList();
                //RectangleBlocks = RectangleBlocks.Where(t => t.HasCenter && t.CenterPoint.X > (beamminx) && t.CenterPoint.X < (beammaxx) && t.CenterPoint.Y > (beamminy) && t.CenterPoint.Y < (beammaxy)).ToList();
            }
            foreach (var ps in ParseSolidLst)
            {
                var jb = new JwBlock(Drawing, ps);
                var max=jb.BlockPoint.Select(t=>t.X).Max();
                var mix = jb.BlockPoint.Select(t => t.X).Min();
                var may=jb.BlockPoint.Select(t=>t.Y).Max();
                var miy = jb.BlockPoint.Select(t => t.Y).Min();
                JwAllPoints.AddRange(jb.BlockPoint);
                //if (_tempBeams.Where(t => t.Contains(jb.CenterPoint)).Count() > 0)
                //{

                //}
                _tempblocks.Add(jb);
               // double wc = 1000 / _scale;
               // if (max <= beammaxx+ wc && mix >= beamminx- wc && may <= beammaxy+ wc && miy >= beamminy- wc)
               // {
               //     _tempblocks.Add(jb);

               // }
               // else
               // {
               //     _yichublocks.Add(jb);
               //}

            }
            if (JWWBlockLst.Count > 0)
            {
                foreach (var bl in JWWBlockLst)
                {
                    int num = bl.m_nNumber;
                    if (_dictionarytempblocklst.Keys.Contains(num))
                    {
                        var zsolidlst = _dictionarytempblocklst[num];
                        if (zsolidlst.Count > 0)
                        {
                            foreach (var solidss in zsolidlst)
                            {
                                var jb = new JwBlock(Drawing, solidss, bl);
                                //if(jb.)
                                var max = jb.BlockPoint.Select(t => t.X).Max();
                                var mix = jb.BlockPoint.Select(t => t.X).Min();
                                var may = jb.BlockPoint.Select(t => t.Y).Max();
                                var miy = jb.BlockPoint.Select(t => t.Y).Min();
                                JwAllPoints.AddRange(jb.BlockPoint);
                                _tempblocks.Add(jb);
                                //if (_tempBeams.Where(t => t.Contains(jb.CenterPoint)).Count() > 0)
                                //{

                                //}

                                //
                                //_tempblocks.Add(jb);

                                //double wc = 200 / _scale;
                                //if (max <= beammaxx + wc && mix >= beamminx - wc && may <= beammaxy + wc && miy >= beamminy - wc)
                                //{
                                //    _tempblocks.Add(jb);
                                //}
                                //else
                                //{
                                //    _yichublocks.Add(jb);
                                //}
                            }
                        }
                    }
                }
            }
            
            List<JwBlock> sanjiaolst = _tempblocks.Where(t => t.ShapeType == JwBlockShapeType.Triangular).ToList();
            List<JwBlock> sanjiaolsts = _tempblocks.Where(t => t.ShapeType == JwBlockShapeType.Triangular).ToList();
            RectangleBlocks.AddRange(_tempblocks.Where(t=>t.ShapeType==JwBlockShapeType.Square).ToList());//添加已经有的矩形
            List<string> tempids = new List<string>();
            if(sanjiaolst.Count>0)
            {
                foreach (var jb in sanjiaolst)
                {

                    if (!tempids.Contains(jb.Id))
                    {
                        //tempids.Add(jb.Id);
                        //暂时忽略3个或者更多三角形拼凑
                        foreach (var q in sanjiaolsts)
                        {
                            if (jb.Id != q.Id)
                            {
                                var xjlst = jb.BlockPoint.Intersect(q.BlockPoint, new JwPointComparint()).ToList();
                                if (xjlst.Count == 2)
                                {
                                    if (!(xjlst[0].X == xjlst[1].X && xjlst[0].Y == xjlst[1].Y))
                                    {
                                        var hebingpoints = jb.BlockPoint.Union(q.BlockPoint, new JwPointComparint()).Distinct(new JwPointComparint()).ToList();
                                        if (hebingpoints.Count == 4)
                                        {
                                            tempids.Add(jb.Id);
                                            tempids.Add(q.Id);
                                            var jbb = new JwBlock(Drawing, hebingpoints);
                                            //if (_tempBeams.Where(t => t.Contains(jb.CenterPoint)).Count() > 0)
                                            //{
                                            //    RectangleBlocks.Add(jbb);
                                            //}
                                            if (hebingpoints.Count == 4)
                                            {
                                                RectangleBlocks.Add(jbb);
                                            }
                                            //RectangleBlocks.Add(jbb);
                                        }
                                    }
                                    
                                }
                            }
                        }
                    }
                }
            }
            //&& pillarsplitstylext
            if (pillarsplitcolorxt )
            {
                var idlstss = tempids.Distinct().ToList();
                var leftlst= sanjiaolsts.Where(t=>!tempids.Contains(t.Id)).ToList();
                if (leftlst != null)
                {
                    _pillaredothersanjiao = leftlst;
                    //_pillaredothersanjiao.AddRange(_yichublocks);
                }
            }

            RectangleBlocks = RectangleBlocks.Where(t => t.ShapeType == JwBlockShapeType.Square).ToList();
            //RectangleBlocks= RectangleBlocks.Distinct(new JwBlockComparint()).ToList();
            //List<JwBlock> tempjbs = new List<JwBlock>();
            //foreach (var t in RectangleBlocks)
            //{
            //    //Mians.Where(t=>t.IsClosedLoop)
            //    if (_tempBeams?.Count > 0)
            //    {
            //        if (_tempBeams.Count(t => t.Contains(t.CenterPoint)) > 0)
            //        {
            //            tempjbs.Add(t);
            //        }
            //    }
            //}
            //RectangleBlocks = tempjbs;
            //foreach (var z in RectangleBlocks)
            //{
            //    var Q = Math.Round((z.TopRight.X - z.TopLeft.X), 0);
            //    var b = Math.Round((z.TopLeft.Y - z.BottomLeft.Y), 0);
            //    if (Q == b)
            //    {
            //        z.Iszhengfangxing = true;
            //    }
            //    z.ZhengfangCenter = new JWPoint
            //    {
            //        X = (z.TopRight.X - z.TopLeft.X) / 2,
            //        Y = (z.TopRight.Y - z.BottomRight.Y) / 2
            //    };

            //}


        }

        /// <summary>
        /// 2026年3月11日 两种识别pillar
        /// tempsquareid 目前不明确 add里面是block的id 
        /// 但是后面比对的是pillar的id 需要统一
        /// </summary>
        public void ParseSquareCreatePillar()
        {
            var quchong = RectangleBlocks.Distinct(new JwBlockComparint()).ToList();
            Pillars = new List<JwPillar>();

            List<JwPillar> _temppillars=new List<JwPillar>();
            if (RectangleBlocks.Count > 0)
            {
                
                tempsquareid = new List<string>();
                foreach (var block in quchong)
                {
                    if (!tempsquareid.Contains(block.Id))
                    {
                        JwPillar pillar = new JwPillar(Drawing);
                        block.ParentPillar= pillar;
                        _temppillars.Add(pillar);
                        pillar.Blocks.Add(block);
                        tempsquareid.Add(block.Id);
                        DiguigetXianglin(block, pillar);
                    }
                }
                PillarCount = _temppillars.Count();
                //if (PillarCount > 0)
                //{
                //    HasPillar = true;
                //    int pcout = 0;
                //    foreach (var item in _temppillars)
                //    {
                //        item.Blocks = item.Blocks.Distinct(new JwBlockComparint()).ToList();
                        
                //        pcout++;
                //    }
                //}
            }

            if (_temppillars?.Count > 0)
            {
                foreach (var item in _temppillars)
                {
                    item.squareParse(_chuzhiceneters,_shuipingceneters);
                }
            }

            var klst=_temppillars.Where(t=>t.BaseType==PillarBaseType.KPillar).ToList();
            foreach(var  item in klst)
            {
                Pillars.Add(item);
                tempsquareid.Add(item.Id);
            }
            
            var sinlelst = _temppillars.Where(t => t.BaseType == PillarBaseType.SinglePillar).ToList();
            var klsts = _temppillars.Where(t => t.BaseType ==PillarBaseType.KPillar).ToList();
            foreach (var item in sinlelst)
            {
                var z = klst.Where(t => t.Contains(item.CenterPoint)).Count();
                if (!tempsquareid.Contains(item.Id)&&z == 0)
                {
                    Pillars.Add(item);
                }
            }
            
            SinglePillarCount = Pillars.Where(t => t.Blocks.Count(q => q.Iszhengfangxing) == 1).Count();
            Log.Debug("{Msg}", string.Format("singlepillarcount is {0}{1}", SinglePillarCount, Environment.NewLine));
            KPillarCount = Pillars.Where(t => t.BaseType== PillarBaseType.KPillar).Count();
            Log.Debug("{Msg}", string.Format("KPillarCount is {0}{1}", KPillarCount, Environment.NewLine));
        }

        private void judgePillarBeam()
        {
            if (Pillars?.Count > 0)
            {
                foreach (var pill in Pillars)
                {
                    foreach (var b in _tempBeams)
                    {
                        if (b.ContainsAnyPoint(pill.CenterPoints))
                        {
                            pill.HasBeam = true;
                            break;
                        }
                    }
                }
            }
            //if (Pillars.Count > 0)
            //{
                
            //}
            //_tempBeams
            
        }


        /// <summary>
        /// IsjiechuNotxianglin 去除相邻K柱 导致识别错误问题
        /// 2025年2月28日 进一步细化要求，相邻主要是为了判断K型 
        /// K型的图样决定了 正方形相邻长方形 两者之间中心点距离 应该是K宽的二分之
        /// </summary>
        /// <param name="block"></param>
        /// <param name="pillar"></param>
        private void DiguigetXianglin(JwBlock block, JwPillar pillar)
        {

            foreach (var other in RectangleBlocks)
            {
                if (!tempsquareid.Contains(other.Id))
                {
                    if(block.IsAdjacentTo(other))//2025年3月1日  修改相邻逻辑 根据形状具象化
                    //if(block.IntersectsWith(other))
                    //if (block.IsjiechuNotxianglin(other))
                    {
                        
                        //如果相邻的情况下 再判断中心点的距离
                        //2025年2月28日 增加判断相邻的 中心点距离 
                        tempsquareid.Add(other.Id);
                        //if (blockdistanceisright(block, other))
                        //{

                        //    other.ParentPillar = pillar;
                        //    pillar.Blocks.Add(other);
                        //    DiguigetXianglin(other, pillar);
                        //}
                        other.ParentPillar = pillar;
                        pillar.Blocks.Add(other);
                        DiguigetXianglin(other, pillar);
                    }
                }
            }
        }

        private bool blockdistanceisright(JwBlock block,JwBlock other)
        {
            //double ds=JwExtend.Distancewithscale(block.CenterPoint, other.CenterPoint);
            double ds = JwExtend.Distance(block.CenterPoint, other.CenterPoint);


            double wc = JwConstants.KErrorMargin / Drawing.Scale;

            double zc = JwConstants.KWidth / (Drawing.Scale*2);

            if (ds >= zc-wc && ds <= zc+wc)
            {
                return true;
            }
            else
            {
                return false;
            }

        }


        private void ConvertXiantoMians()
        {
            beamxiantempids = new List<string>();
            Mians = new List<JWMian>();
            //Point 
            foreach (var xian in beamxians)
            {
                if (!xian.IsSelected)
                {
                    if (!beamxiantempids.Contains(xian.Id))
                    {
                        JWMian mian = new JWMian();
                        xian.IsSelected = true;
                        mian.Xians = new List<JwXian>
                    {
                        xian
                    };
                        //Mians.Add(mian);
                        var jweip = Getmian(xian, mian, xian.Pone);
                        if (xian.Ptwo == jweip)
                        {
                            mian.IsClosedLoop = true;
                        }
                        Mians.Add(mian);
                    }
                    //if (!beamxiantempids.Contains(xian.Id))
                    //{
                    //    JWMian mian = new JWMian();
                    //    xian.IsSelected = true;
                    //    mian.Xians = new List<JwXian>
                    //{
                    //    xian
                    //};
                    //    Mians.Add(mian);
                    //    Getmian(xian, mian);
                    //}

                }
            }

            _tempmians = Mians;
            Mians.ForEach(mian => { mian.XianCout = mian.Xians.Count; });

            //foreach(var mobj in Mians)
            //{
            //    var pslst=new List<JWPoint>();
                
            //    foreach (var xobj in mobj.Xians)
            //    {
            //        pslst.AddRange(xobj.GetXianPoints());
            //    }
                
            //}

            var z=Mians.Where(t=>t.IsClosedLoop).ToList();
            Mians = Mians.Where(t => t.Xians.Count==4).ToList();
            //ConverttoMianMsg = string.Format("4 beam {0},parse all beam {1}", Mians.Count, _tempmians.Count);
        }

        private JWPoint Getmian(JwXian xian, JWMian mian, JWPoint jp)
        {
            beamxiantempids.Add(xian.Id);
            var z = beamxianIds.Except(beamxiantempids).ToList();
            bool bzhi = false;
            JwXian cxunxian = new JwXian();
            JWPoint bjd = new JWPoint();
            foreach (var x in z)
            {
                var obj = beamxians.FirstOrDefault(t => t.Id == x);
                if (!object.ReferenceEquals(obj, null))
                //if (obj != null)
                {
                    JWPoint jd;
                    if (xian.IsLianjie(obj, out jd, out bjd))
                    {
                        if (!obj.IsSelected)
                        {
                            if (jd == jp)
                            {
                                bzhi = true;
                                cxunxian = obj;
                                //bool isadd = true;
                                obj.IsSelected = true;
                                mian.Xians.Add(obj);
                                
                                break;

                                //foreach (var xobj in mian.Xians)
                                //{
                                //    if (obj == xobj)
                                //    {
                                //        isadd = false;
                                //        break;
                                //    }
                                //}

                                //return jp;
                            }
                        }
                    }
                }
            }
            if (bzhi)
            {
                return Getmian(cxunxian, mian, bjd);
            }
            return jp;
        }

        public void Findqiege()
        {
            if (Drawing.Settings.SpliteDrawingMethod == PillarDrawingMethod.Line)
            {
                ChangeQieGeLine();
            }
            else
            {
                ChangeQieGeSolis();
            }
        }

        /// <summary>
        /// 2025年11月19日 针对切割柱子进行处理 增加三角线围成三角的识别
        /// </summary>
        public void ChangeQieGeSolis()
        {
            //&& pillarsplitstylext
            if (pillarsplitcolorxt )
            {
                if (_pillaredothersanjiao.Count > 0)
                {
                    _tempDirected = new List<JwDirected>();
                    foreach (var b in _pillaredothersanjiao)
                    {
                        JwDirected jd = new JwDirected(b);
                        if (jd.IsDirected)
                        {
                            _tempDirected.Add(jd);
                        }
                    }
                    Directeds = _tempDirected.Distinct(new JwDirectedComparint()).ToList();
                    if (Directeds != null&&Directeds.Count>0)
                    {
                        foreach (var qg in Directeds)
                        {
                            foreach (var bm in _tempBeams)
                            {
                                if (!bm.ContainsDirected(qg))
                                {
                                    if (bm.JieChuDirected(qg))
                                    //if (bm.Contains(qg.DirectPoint))
                                    {
                                        if (bm.DirectionType == BeamDirectionType.Horizontal)
                                        {
                                            if (qg.TaggDirect == TaggDirect.Up || qg.TaggDirect == TaggDirect.Down)
                                            {
                                                bm.HasQieGe = true;
                                                bm.QieGePoints.Add(qg.DirectPoint);
                                                break;
                                            }
                                        }
                                        else
                                        {
                                            if (qg.TaggDirect == TaggDirect.Left || qg.TaggDirect == TaggDirect.Right)
                                            {
                                                bm.HasQieGe = true;
                                                bm.QieGePoints.Add(qg.DirectPoint);
                                                break;
                                            }
                                        }

                                    }
                                }
                                
                            }
                        }
                    }
                    
                }
            }
            else
            {
                if (QieGeSolidLst.Count > 0)
                {
                    //Directeds = new List<JwDirected>();
                    foreach (var qiege in QieGeSolidLst)
                    {
                        JwDirected jd = new JwDirected(qiege);
                        if (jd.IsDirected)
                        {
                            _tempDirected.Add(jd);
                        }
                    }
                    Directeds = _tempDirected.Distinct(new JwDirectedComparint()).ToList();
                    foreach (var qg in Directeds)
                    {
                        foreach (var bm in _tempBeams)
                        {
                            if (!bm.ContainsDirected(qg))
                            {
                                if (bm.JieChuDirected(qg))
                                //if (bm.Contains(qg.DirectPoint))
                                {
                                    if (bm.DirectionType == BeamDirectionType.Horizontal)
                                    {
                                        if (qg.TaggDirect == TaggDirect.Up || qg.TaggDirect == TaggDirect.Down)
                                        {
                                            bm.HasQieGe = true;
                                            bm.QieGePoints.Add(qg.DirectPoint);
                                            break;
                                        }
                                    }
                                    else
                                    {
                                        if (qg.TaggDirect == TaggDirect.Left || qg.TaggDirect == TaggDirect.Right)
                                        {
                                            bm.HasQieGe = true;
                                            bm.QieGePoints.Add(qg.DirectPoint);
                                            break;
                                        }
                                    }
                                }
                            }
                            
                        }
                    }
                }
                else
                {
                    _tempDirected=new List<JwDirected>();

                    if (JWWBlockLst.Count > 0)
                    {
                        if (_dictionarytempfengelst.Count > 0)
                        {

                        }
                            foreach (var bl in JWWBlockLst)
                        {
                            int num = bl.m_nNumber;
                            if (_dictionarytempfengelst.Keys.Contains(num))
                            {
                                var d=new JwDirected(bl, _dictionarytempfengelst[num]);
                                _tempDirected.Add(d);
                            }
                        }

                        if (_dictionarytempsenfengelst.Count > 0)
                        {
                            foreach (var sens in JWWBlockLst)
                            {
                                int num = sens.m_nNumber;
                                //var sen = JWWBlockLst.Find(t => t.m_nNumber == nnkey);
                                if (_dictionarytempsenfengelst.Keys.Contains(num))
                                {
                                    var d = new JwDirected(sens, _dictionarytempsenfengelst[num]);
                                    _tempDirected.Add(d);
                                }
                            }
                        }
                    }


                    
                    Directeds = _tempDirected.Distinct(new JwDirectedComparint()).ToList();
                    foreach (var qg in Directeds)
                    {
                        foreach (var bm in _tempBeams)
                        {
                            if (!bm.ContainsDirected(qg))
                            {
                                if (bm.JieChuDirected(qg))
                                //if (bm.Contains(qg.DirectPoint))
                                {
                                    if (bm.DirectionType == BeamDirectionType.Horizontal)
                                    {
                                        if (qg.TaggDirect == TaggDirect.Up || qg.TaggDirect == TaggDirect.Down)
                                        {
                                            bm.HasQieGe = true;
                                            bm.QieGePoints.Add(qg.DirectPoint);
                                            break;
                                        }
                                    }
                                    else
                                    {
                                        if (qg.TaggDirect == TaggDirect.Left || qg.TaggDirect == TaggDirect.Right)
                                        {
                                            bm.HasQieGe = true;
                                            bm.QieGePoints.Add(qg.DirectPoint);
                                            break;
                                        }
                                    }
                                }
                            }

                        }
                    }
                }
            }
            
        }

        private void ChangeQieGeLine()
        {
           var _spliteLines = SenLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamSplitParseColor.ColorNumber).ToList();
            List<JwXian> _splites = new List<JwXian>();
            foreach (var sen in _spliteLines)
            {
                JWPoint ps = new JWPoint(sen.m_start_x, sen.m_start_y);
                JWPoint pe = new JWPoint(sen.m_end_x, sen.m_end_y);
                JwXian j = new JwXian(ps, pe);
                _splites.Add(j);
            }

            var detector = new TriangleDetector();

            var triangles = detector.FindTriangles(_splites);
            Directeds = triangles.Distinct(new JwDirectedComparint()).ToList();
            foreach (var qg in Directeds)
            {
                foreach (var bm in _tempBeams)
                {
                    if (!bm.ContainsDirected(qg))
                    {
                        if (bm.JieChuDirected(qg))
                        //if (bm.Contains(qg.DirectPoint))
                        {
                            if (bm.DirectionType == BeamDirectionType.Horizontal)
                            {
                                if (qg.TaggDirect == TaggDirect.Up || qg.TaggDirect == TaggDirect.Down)
                                {
                                    bm.HasQieGe = true;
                                    bm.QieGePoints.Add(qg.DirectPoint);
                                    break;
                                }
                            }
                            else
                            {
                                if (qg.TaggDirect == TaggDirect.Left || qg.TaggDirect == TaggDirect.Right)
                                {
                                    bm.HasQieGe = true;
                                    bm.QieGePoints.Add(qg.DirectPoint);
                                    break;
                                }
                            }
                        }
                    }

                }
            }
        }


        /// <summary>
        /// 2025年4月6日 对beam的绝对起点 进行赋值
        /// </summary>
        private void CreateQieGeBeams()
        {
            var qiegebeams= _tempBeams.Where(t=>t.HasQieGe).ToList();
            
            
            foreach (var beam in qiegebeams)
            {
                //Beams.AddRange(beam.BeamSplite());
                Beams.AddRange(beam.BeamSpliteDouble());
            }
            var wuqiegebeams = _tempBeams.Where(t => !t.IsParentBeam).ToList();
            ParentQieGeBeam = qiegebeams;
            if (wuqiegebeams != null)
            {
                Beams.AddRange(wuqiegebeams);
            }
            BeamsCount = Beams.Count;
            HorizontalBeams = Beams.Where(t => t.DirectionType == BeamDirectionType.Horizontal).ToList();
            HorizontalBeamsCount = HorizontalBeams.Count;
            VerticalBeams = Beams.Where(t => t.DirectionType == BeamDirectionType.Vertical).ToList();
            VerticalBeamsCount = VerticalBeams.Count;
            if (true) // 移植：原为“有人订阅解析日志时”，现在日志始终记录（Debug 级）
            {
                Log.Debug("{Msg}", string.Format("HorizontalBeams total:{0}", HorizontalBeams.Count));
                Log.Debug("{Msg}", string.Format("VerticalBeams:{0}", VerticalBeams.Count));
                Log.Debug("{Msg}", string.Format("Beams:{0}", Beams.Count));

            }
            //RowsPointY = HorizontalBeams.Select(t => t.Center).OrderBy(t => t).ToList();
            //ColumnPointX = VerticalBeams.Select(t => t.Center).OrderBy(t => t).ToList();
            //CenterPoints = Beams.Select(t => t.CenterPoint).OrderBy(t => t.X).ThenBy(t => t.Y).ToList();
            if (true) // 移植：原为“有人订阅解析日志时”，现在日志始终记录（Debug 级）
            {
                //GlobalEvent.GetGlobalEvent().ShowParseLogEvent(this, new ShowParseLogArgs { Msg = string.Format("Horizontal rows Y total:{0}", RowsPointY.ToString()) });
                //GlobalEvent.GetGlobalEvent().ShowParseLogEvent(this, new ShowParseLogArgs { Msg = string.Format("Vertical rows X total:{0}", ColumnPointX.ToString()) });
                //GlobalEvent.GetGlobalEvent().ShowParseLogEvent(this, new ShowParseLogArgs { Msg = string.Format("Beams:{0}", Beams.Count) });

            }
            //createBeamAbsolutePD();
        }

        /// <summary>
        /// 2025年4月6日
        /// </summary>
        private void createBeamAbsolutePD()
        {
            foreach (var beam in Beams)
            {
                if(beam.DirectionType == BeamDirectionType.Horizontal)
                {
                    beam.AbsolutePD =Math.Round(beam.TopLeft.X,6);
                }
                if (beam.DirectionType == BeamDirectionType.Vertical) 
                {
                    beam.AbsolutePD=Math.Round(beam.BottomLeft.Y,6);
                }
            }
        }




        /// <summary>
        ///  初始化画布  四个角 不一定实际存在 应该是虚拟的 且对称的 改
        /// </summary>
        public JwCanvas CreateCanvas()
        {
            if(JwAllPoints.Count > 0)
            {
                double minx = JwAllPoints.Select(t => t.X).Min();
                double maxx = JwAllPoints.Select(t => t.X).Max();
                double miny = JwAllPoints.Select(t => t.Y).Min();
                double maxy = JwAllPoints.Select(t => t.Y).Max();

                TopLeft = new JWPoint(minx, maxy);

                TopRight = new JWPoint(maxx, maxy);

                BottomLeft = new JWPoint(minx, miny);
                BottomRight = new JWPoint(maxx, miny);
                Width = TopRight.X - TopLeft.X;
                Height = TopLeft.Y - BottomLeft.Y;
                HasCanvas = true;
                jwCanvas = new JwCanvas(Drawing, TopLeft, TopRight, BottomLeft, BottomRight, Beams, JwAllPoints, Width, Height, Pillars, ParentQieGeBeam);
                jwCanvas.LinkParts = AllLinkPart;
                jwCanvas.LianjieSingles = this.LianjieSingles;
                jwCanvas.JwDownPillarDatas = this.DownPillarMarks;
                jwCanvas.Directeds = this.Directeds;
                jwCanvas.FloorName = this._floorName;
                //jwCanvas
                return jwCanvas;
            }
            else
            {
                double minx = -500;
                double maxx = 500;
                double miny = -500;
                double maxy = 500;

                TopLeft = new JWPoint(minx, maxy);

                TopRight = new JWPoint(maxx, maxy);

                BottomLeft = new JWPoint(minx, miny);
                BottomRight = new JWPoint(maxx, miny);
                Width = TopRight.X - TopLeft.X;
                Height = TopLeft.Y - BottomLeft.Y;
                HasCanvas = false;
                jwCanvas = new JwCanvas(Drawing, TopLeft, TopRight, BottomLeft, BottomRight, Beams, JwAllPoints, Width, Height, Pillars, ParentQieGeBeam);
                return jwCanvas;
            }
            
        }


        public List<JwHoleData> _holeDatas = new List<JwHoleData>();

        public List<JwBeamVerticalData> _jwbvdatas = new List<JwBeamVerticalData>();

        public List<JwCutting> _cuttingDatas = new List<JwCutting>();

        public List<JwAddedHoleMarkData> _addMarkDatas = new List<JwAddedHoleMarkData>();

        /// <summary>
        /// 2026年3月17日  发现未存储下方柱解析出的数据 增加之
        /// 由于需要重新绘制到jw里 所以需要存储交叉线数据
        /// </summary>
        public void CreateData()
        {
            _subData = new JwProjectSubData();
            _subData.JwProjectMainDataId = _projectMaindata.Id;
            _subData.FloorName = _floorName;
            _subData.BCount = BBCount;
            _subData.BGCount = BGCount;
            _subData.PillarCount = PillarCount;
            _subData.KPillarCount=KPillarCount;
            _subData.SinglePillarCount = SinglePillarCount;
            _subData.Biaochi = _scale.ToString();
            _subData.BeamCount=Beams.Count;
            _subData.HorizontalBeamsCount=HorizontalBeams.Count;
            _subData.VerticalBeamsCount=VerticalBeams.Count;
            _subData.Location = TopLeft.ToPoint();
            _subData.Width = Width.Value;
            _subData.Height = Height.Value;
            _subData.Scale = this._scale;
            _subData.KPillarType = Drawing.Settings.Ktype;
            _subData.LianjieCompentType = Drawing.Settings.LjCompentType;
            _subData.MinimalStrategy = Drawing.Settings.MinimalStrategy;
            if (this.MarkBeam.HasValue)
            {
                _subData.MarkBeam = this.MarkBeam;
            }
            
            if (Beams?.Count > 0)
            {
                foreach (var bm in Beams)
                {
                    if (!bm.IsParentBeam)
                    {
                        JwBeamData beamData = bm.ToDbData();
                        beamData.JwProjectSubDataId = _subData.Id;
                        beamData.FloorName = _floorName;
                        beamData.BeamSignature = bm.GetBeamSignature();//
                        //beamData.x

                        if (bm.Holes.Count > 0)
                        {
                            foreach (var hd in bm.Holes)
                            {
                                JwHoleData jhd = hd.ToData();
                                jhd.JwBeamDataId = beamData.Id;
                                //if (_holeDatas.Count(t => t.Id == jhd.Id) > 0)
                                //{
                                //    var ad = 112;
                                //}
                                    
                                _holeDatas.Add(jhd);
                            }
                        }
                        if (bm.Baifangs?.Count > 0)
                        {
                            //记录败方数据
                            foreach (var bd in bm.Baifangs)
                            {
                                JwBeamVerticalData verticalData = bd.ToData();
                                //bd.ParentBeamId = beamData.Id;
                                verticalData.JwBeamDataId = beamData.Id;
                                _jwbvdatas.Add(verticalData);
                            }
                        }
                        _beamdatas.Add(beamData);
                        //beamData
                    }
                }
            }
            if (Pillars?.Count > 0) // 移植修复：未识别到柱时 Pillars 为 null，旧版在此崩溃
            {
                foreach (var p in Pillars)
                {
                    JwPillarData jwPillarData = p.ToPillarData();
                    jwPillarData.JwProjectSubDataId = _subData.Id;
                    //jwPillarData.FloorName = _floorName;
                    _beampillarDatas.Add(jwPillarData);
                }
            }
            if (AllLinkPart.Count > 0)
            {
                foreach(var lp in AllLinkPart)
                {
                    JwLinkPartData partdata = lp.ToData();
                    partdata.JwProjectSubDataId= _subData.Id;
                    if (string.IsNullOrEmpty(lp.BeamId))
                    {
                        partdata.BeamId= string.Empty;
                    }
                    partdata.Scale=this._scale;
                    _linkPartDatas.Add(partdata);
                    //JwLinkPartData partData=
                }
            }

            //连接线保存
            if (LianjieSingles.Count > 0)
            {
                foreach(var lj in LianjieSingles)
                {

                    JwLianjieData lianjieData = lj.ToDbData();
                    lianjieData.JwProjectSubDataId = _subData.Id;
                    lianjieData.ProjectSubName = _subData.FloorName;
                    _lianjieDatas.Add(lianjieData);

                }
            }
            if(DownPillarMarks.Count> 0)
            {
                foreach(var mark in DownPillarMarks)
                {
                    JwDownPillarData markData = mark.ToData();
                    markData.JwProjectSubDataId = _subData.Id;
                    _downPillarDatas.Add(markData);
                }
            }
            if (Directeds?.Count > 0)
            {
                foreach(var d in Directeds)
                {
                    JwCutting cutting=d.ToData();
                    if(cutting != null)
                    {
                        cutting.JwProjectSubDataId = _subData.Id;
                        _cuttingDatas.Add(cutting);
                    }
                }
            }
            if(AddMarks?.Count > 0)
            {
                foreach(var m in AddMarks)
                {
                    JwAddedHoleMarkData markData = m.ToData();
                    markData.JwProjectSubDataId = _subData.Id;
                    _addMarkDatas.Add(markData);
                }
            }
        }

        /// <summary>
        /// 删除指定形状
        /// </summary>
        /// <param name="e"></param>
        public void DeleteSquare(ControlSelectedSquareArgs e)
        {
            if (e != null)
            {
                if (!string.IsNullOrEmpty(e.Id))
                {
                    if(e.DrawShapeType== DrawShapeType.Pillar)
                    {
                        Pillars.RemoveAll(t => t.Id == e.Id);
                    }
                    if(e.DrawShapeType== DrawShapeType.Beam)
                    {
                        _beamdatas.RemoveAll(t => t.Id == e.Id);
                    }
                    if (e.DrawShapeType == DrawShapeType.LinkPart)
                    {
                        _linkPartDatas.RemoveAll(t => t.Id == e.Id);
                    }
                }
            }
        }


        public List<JwTouch> Touchs = new List<JwTouch>();

        /// <summary>
        /// 2025年6月24日 增加记录 胜败
        /// </summary>
        public List<JwBeamVertical> JwBeamVerticalLst = new List<JwBeamVertical>();
        public void JudgmentJieChu3()
        {
            if (_tempBeams == null || _tempBeams.Count == 0) return;

            HasBeam = true;

            HorizontalBeams = _tempBeams.Where(t => t.DirectionType == BeamDirectionType.Horizontal).ToList();
            VerticalBeams = _tempBeams.Where(t => t.DirectionType == BeamDirectionType.Vertical).ToList();

            RowsPointY = HorizontalBeams.Select(t => t.Center).OrderBy(t => t).ToList();
            ColumnPointX = VerticalBeams.Select(t => t.Center).OrderBy(t => t).ToList();
            var centerPts = _tempBeams.Select(t => t.CenterPoint).OrderBy(t => t.X).ThenBy(t => t.Y).ToList();

            var shuipinggroup = HorizontalBeams.GroupBy(t => t.Center).OrderByDescending(t => t.Key).ToList();
            double jxpd = JwConstants.JwJianxi / Drawing.Scale;

            // =========================
            // 水平梁分组：上 / 下 垂直梁
            // =========================
            foreach (var q in shuipinggroup)
            {
                var groupbottomy = q.Max(t => t.BottomLeft.Y);
                var grouptopy = q.Max(t => t.TopLeft.Y);

                // 垂直在上方（败方为垂直梁，接触端为起点）
                var chuizhishang = VerticalBeams
                    .Where(t => t.BottomLeft.Y > q.Key && t.BottomLeft.Y < (grouptopy + jxpd))
                    .ToList();

                if (chuizhishang.Count > 0)
                {
                    var lx = chuizhishang.Min(t => t.BottomLeft.X);
                    var f = q.Where(t => t.TopRight.X > lx).ToList();

                    foreach (var l in f)
                    {
                        foreach (var c in chuizhishang)
                        {
                            if (c.Center > l.TopLeft.X && c.Center < l.TopRight.X)
                            {
                                c.StartCenter = l.Center;
                                double sy = c.BottomLeft.Y;
                                c.ChangeStartCenter();

                                var vertical = new JwBeamVertical
                                {
                                    Id = Guid.NewGuid().ToString(),
                                    Position = TaggDirect.Up,
                                    PositionPoint = new JWPoint(c.Center, q.Key),
                                    VerticalBeam = c,
                                    Center = c.Center,
                                    ParentBeamId = l.Id,
                                    LoserPortType = PortType.Start,
                                    IsShuipingLoser = false,
                                    InitialLoser = sy
                                };
                                l.Baifangs.Add(vertical);

                                var jieChuPoint = new JWPoint(c.Center, l.Center);
                                var sflocation = new JWPoint(c.Center, l.Center);
                                var pflocation = new JWPoint(
                                    c.Center,
                                    c.StartCenter + (JwConstants.Gjubian + JwConstants.GBianjuZhongxin) / Drawing.Scale
                                );
                                var bjCenterPoint = new JWPoint
                                {
                                    X = Math.Round(c.Center, 6),
                                    Y = Math.Round(l.Center, 6)
                                };

                                CreateTouchHoleAndLink(
                                    l, c, vertical,
                                    jieChuPoint,
                                    sflocation,
                                    pflocation,
                                    loserIsStart: true,
                                    loserIsEnd: false,
                                    directed: TaggDirect.Up,
                                    bjCenterPoint
                                );
                            }
                        }
                    }
                }

                // 垂直在下方（败方为垂直梁，接触端为终点）
                var chuizhixia = VerticalBeams
                    .Where(t => t.TopLeft.Y < q.Key && t.TopLeft.Y > (groupbottomy - jxpd))
                    .ToList();

                if (chuizhixia.Count > 0)
                {
                    var lx = chuizhixia.Min(t => t.TopLeft.X);
                    var f = q.Where(t => t.TopRight.X > lx).ToList();

                    foreach (var l in f)
                    {
                        foreach (var c in chuizhixia)
                        {
                            if (c.Center > l.TopLeft.X && c.Center < l.TopRight.X)
                            {
                                c.EndCenter = l.Center;
                                double sy = c.TopLeft.Y;
                                c.ChangeEndCenter();

                                var vertical = new JwBeamVertical
                                {
                                    Id = Guid.NewGuid().ToString(),
                                    Position = TaggDirect.Down,
                                    PositionPoint = new JWPoint(c.Center, q.Key),
                                    VerticalBeam = c,
                                    Center = c.Center,
                                    ParentBeamId = l.Id,
                                    LoserPortType = PortType.End,
                                    IsShuipingLoser = false,
                                    InitialLoser = sy
                                };
                                l.Baifangs.Add(vertical);

                                var jieChuPoint = new JWPoint(c.Center, l.Center);
                                var sflocation = new JWPoint(c.Center, l.Center);
                                var pflocation = new JWPoint(
                                    c.Center,
                                    c.EndCenter - (JwConstants.Gjubian + JwConstants.GBianjuZhongxin) / Drawing.Scale
                                );
                                var bjCenterPoint = new JWPoint
                                {
                                    X = Math.Round(c.Center, 6),
                                    Y = Math.Round(l.Center, 6)
                                };

                                CreateTouchHoleAndLink(
                                    l, c, vertical,
                                    jieChuPoint,
                                    sflocation,
                                    pflocation,
                                    loserIsStart: false,
                                    loserIsEnd: true,
                                    directed: TaggDirect.Down,
                                    bjCenterPoint
                                );
                            }
                        }
                    }
                }
            }

            // =========================
            // 垂直梁分组：左 / 右 水平梁
            // =========================
            var chuizhigroup = VerticalBeams.GroupBy(t => t.Center).OrderBy(t => t.Key).ToList();

            foreach (var q in chuizhigroup)
            {
                var groupleft = q.Min(t => t.BottomLeft.X);
                var grouprightx = q.Max(t => t.BottomRight.X);

                // 左侧水平梁（败方终点）
                var shuipingleft = HorizontalBeams
                    .Where(t => t.TopRight.X < groupleft && t.TopRight.X > (groupleft - jxpd))
                    .ToList();

                if (shuipingleft.Count > 0)
                {
                    var ly = shuipingleft.Max(t => t.TopLeft.Y);
                    var f = q.Where(t => t.BottomLeft.Y < ly).ToList();

                    foreach (var l in f)
                    {
                        foreach (var r in shuipingleft)
                        {
                            if (r.Center > l.BottomLeft.Y && r.Center < l.TopLeft.Y)
                            {
                                r.EndCenter = l.Center;
                                double xjc = r.TopRight.X;
                                r.ChangeEndCenter();

                                var vertical = new JwBeamVertical
                                {
                                    Id = Guid.NewGuid().ToString(),
                                    Position = TaggDirect.Left,
                                    PositionPoint = new JWPoint(q.Key, r.Center),
                                    VerticalBeam = r,
                                    Center = r.Center,
                                    ParentBeamId = l.Id,
                                    InitialLoser = xjc,
                                    IsShuipingLoser = true,
                                    LoserPortType = PortType.End
                                };
                                l.Baifangs.Add(vertical);

                                var jieChuPoint = new JWPoint(l.Center, r.Center);
                                var sflocation = new JWPoint(l.Center, r.Center);
                                var bflocation = new JWPoint(
                                    r.EndCenter - (JwConstants.Gjubian + JwConstants.GBianjuZhongxin) / Drawing.Scale,
                                    r.Center
                                );
                                var bjCenterPoint = new JWPoint
                                {
                                    X = Math.Round(l.Center, 6),
                                    Y = Math.Round(r.Center, 6)
                                };

                                CreateTouchHoleAndLink(
                                    l, r, vertical,
                                    jieChuPoint,
                                    sflocation,
                                    bflocation,
                                    loserIsStart: false,
                                    loserIsEnd: true,
                                    directed: TaggDirect.Left,
                                    bjCenterPoint
                                );
                            }
                        }
                    }
                }

                // 右侧水平梁（败方起点）
                var shuipingright = HorizontalBeams
                    .Where(t => t.TopLeft.X > grouprightx && t.TopLeft.X < (grouprightx + jxpd))
                    .ToList();

                if (shuipingright.Count > 0)
                {
                    var ly = shuipingright.Max(t => t.TopLeft.Y);
                    var f = q.Where(t => t.BottomLeft.Y < ly).ToList();

                    foreach (var l in f)
                    {
                        foreach (var r in shuipingright)
                        {
                            if (r.Center > l.BottomLeft.Y && r.Center < l.TopLeft.Y)
                            {
                                r.StartCenter = l.Center;
                                double xys = r.TopLeft.X;
                                r.ChangeStartCenter();

                                var vertical = new JwBeamVertical
                                {
                                    Id = Guid.NewGuid().ToString(),
                                    Position = TaggDirect.Right,
                                    PositionPoint = new JWPoint(q.Key, r.Center),
                                    VerticalBeam = r,
                                    Center = r.Center,
                                    IsShuipingLoser = true,
                                    InitialLoser = xys,
                                    ParentBeamId = l.Id,
                                    LoserPortType = PortType.Start
                                };
                                l.Baifangs.Add(vertical);

                                var jieChuPoint = new JWPoint(l.Center, r.Center);
                                var sflocation = new JWPoint(l.Center, r.Center);
                                var bfloaction = new JWPoint(
                                    r.StartCenter + (JwConstants.Gjubian + JwConstants.GBianjuZhongxin) / Drawing.Scale,
                                    r.Center
                                );
                                var bjCenterPoint = new JWPoint
                                {
                                    X = Math.Round(l.Center, 6),
                                    Y = Math.Round(r.Center, 6)
                                };

                                CreateTouchHoleAndLink(
                                    l, r, vertical,
                                    jieChuPoint,
                                    sflocation,
                                    bfloaction,
                                    loserIsStart: true,
                                    loserIsEnd: false,
                                    directed: TaggDirect.Right,
                                    bjCenterPoint
                                );
                            }
                        }
                    }
                }
            }
        }

        // 只负责拼装，不做几何计算
        private void CreateTouchHoleAndLink(
            JwBeam winner,
            JwBeam loser,
            JwBeamVertical vertical,
            JWPoint jieChuPoint,
            JWPoint shengFangHoleLocation,
            JWPoint baiFangHoleLocation,
            bool loserIsStart,
            bool loserIsEnd,
            TaggDirect directed,
            JWPoint bjCenterPoint)
        {
            var jwt = new JwTouch
            {
                WinnerBeam = winner,
                JwBeamVertical = vertical,
                LoserBeam = loser,
                BFCenter = loser.Center,
                JieChuPoint = jieChuPoint
            };

            Touchs.Add(jwt);
            winner.BeamTouchs.Add(jwt);

            var shengfangjw = winner.AddAnyHoleReturn(shengFangHoleLocation, HoleCreateFrom.JieChu);
            jwt.JwHoleG = shengfangjw;

            var bfjwh= loser.AddAnyHoleReturn(baiFangHoleLocation, HoleCreateFrom.JieChuG, null, loserIsStart, loserIsEnd);
            jwt.BFJwHoleG= bfjwh;
            jwt.LoserIsStart=loserIsStart;


            if (loserIsStart)
            {
                loser.HasStartSide = true;
                loser.StartTelosType = KongzuType.G;
                loser.StartSide = new JwBeamSide
                {
                    KongZu = loser.Holes.Last(),
                    SideType = KongzuType.G
                };
            }

            if (loserIsEnd)
            {
                loser.HasEndSide = true;
                loser.EndTelosType = KongzuType.G;
                loser.EndSide = new JwBeamSide
                {
                    KongZu = loser.Holes.Last(),
                    SideType = KongzuType.G
                };
            }

            loser.HasBFG = true;
            loser.BaiFangGTBDistance = BaiFangGTBDistanceType.A35;

            EnsureLinkPartsWithCenter(winner, loser, directed, bjCenterPoint);
        }

        private void EnsureLinkPartsWithCenter(
            JwBeam winner,
            JwBeam loser,
            TaggDirect directed,
            JWPoint bjCenterPoint)
        {
            var jbb = new JwLinkPart
            {
                Directed = directed,
                GouJianType = GouJianType.BG,
                BujianName = "BG",
                BjCenterPoint = bjCenterPoint,
                ParentBeam = winner,
                BeamId = winner.Id,
                BBeam = loser
            };

            var existbb = AllLinkPart
                .Where(t => t.BjCenterPoint == jbb.BjCenterPoint && t.Directed == directed)
                .ToList();

            if (existbb.Count > 0)
            {
                var linkchang = existbb.First();
                linkchang.GouJianType = GouJianType.BG;
                linkchang.BujianName = "BG";
                linkchang.ParentBeam = winner;
                linkchang.BeamId = winner.Id;
                linkchang.BBeam = loser;
            }
            else
            {
                winner.LinkParts.Add(jbb);
                AllLinkPart.Add(jbb);
            }

            TaggDirect opposite = directed switch
            {
                TaggDirect.Up => TaggDirect.Down,
                TaggDirect.Down => TaggDirect.Up,
                TaggDirect.Left => TaggDirect.Right,
                TaggDirect.Right => TaggDirect.Left,
                _ => directed
            };

            var lfb = AllLinkPart
                .Count(t => t.BjCenterPoint == jbb.BjCenterPoint && t.Directed == opposite);

            if (lfb == 0)
            {
                var jbbeimian = new JwLinkPart
                {
                    Directed = opposite,
                    GouJianType = GouJianType.B,
                    BujianName = "B",
                    BjCenterPoint = jbb.BjCenterPoint,
                    ParentBeam = winner,
                    BeamId = winner.Id
                };

                winner.LinkParts.Add(jbbeimian);
                AllLinkPart.Add(jbbeimian);
            }
        }

        public void panduanBlockGuishu()
        {
            //JwBeamDeepParse deepParse = new JwBeamDeepParse(Beams);

            if (HorizontalBeams?.Count > 0)
            {
                RowsPointY = HorizontalBeams.Select(t => t.Center).OrderBy(t => t).ToList();
            }
            else
            {
                RowsPointY = new List<double>();
            }
            if (VerticalBeams?.Count > 0)
            {
                ColumnPointX = VerticalBeams.Select(t => t.Center).OrderBy(t => t).ToList();
            }
            else
            {
                ColumnPointX = new List<double>();
            }

            List<JwBlock> zfxblocks = new List<JwBlock>();
            List<JWPoint> zfxblockcenter = new List<JWPoint>();
            int sindex = 0;
            int kindex = 0;
            if(Pillars?.Count > 0)
            {
                foreach (var p in Pillars)
                {
                    if (p.BaseType == PillarBaseType.SinglePillar)
                    {
                        //zfxblocks.AddRange(p.Blocks);
                        zfxblockcenter.Add(p.PointA);
                        sindex++;
                        p.PillarCode = string.Format("単柱-{0}", sindex);
                    }
                    if (p.BaseType == PillarBaseType.KPillar)
                    {
                        kindex++;
                        p.PillarCode = string.Format("K柱-{0}", kindex);
                        zfxblockcenter.Add(p.PointA);
                        zfxblockcenter.Add(p.PointB);
                        //zfxblockcenter.AddRange(p.CenterPoints);
                    }
                    //if(p.BaseType)
                }
            }
            
            //zfxblocks = zfxblocks.Distinct(new JwBlockComparint()).ToList();
            zfxblockcenter= zfxblockcenter.Distinct(new JwPointComparint()).ToList();

            var wuqiegebeams = _tempBeams.Where(t => !t.IsParentBeam).ToList();

            List<string> yiguishublocks = new List<string>();

            foreach (var b in wuqiegebeams)
            {
                foreach (var a in zfxblockcenter)
                {
                    if (!object.Equals(a,null))
                    {
                        if (b.Contains(a))
                        {
                            //yiguishublocks.Add(a.Id);
                            b.ZhuBlocks.Add(new JwBlock(Drawing, a));
                            //b.ZhuBlocks.Add(JwShapeHelper.CreateNewBlock(a));
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Up : TaggDirect.Left;
                            jbb.BujianName = "B";
                            jbb.GouJianType = GouJianType.B;
                            //jbb.BjCenterPoint = new JWPoint
                            //{
                            //    X = Math.Round(a.CenterPoint.X, 0),
                            //    Y = Math.Round(a.CenterPoint.Y, 0)
                            //};
                            jbb.BjCenterPoint = new JWPoint
                            {
                                X = Math.Round(a.X, 6),
                                Y = Math.Round(a.Y, 6)
                            };
                            jbb.ParentBeam = b;
                            jbb.BeamId = b.Id;

                            //JwKongZu kongzu = new JwKongZu
                            //{
                            //    KongNum = 4,
                            //    SuoShuMian = KongzuSuoshuMian.All,
                            //    Position = jbb.BjCenterPoint,
                            //    Sourec = KongzuSuoshuMian.Center,
                            //    BeamId = b.Id,
                            //    Type = KongzuType.B
                            //};
                            ////r.Kongzus.Add(bfkongzu);
                            //b.AddHole(kongzu);
                            var bhs = b.Holes.Where(t => t.Location.IsEqualsWithError(jbb.BjCenterPoint, Drawing.Scale));
                            //if (bhs.Count() > 0)
                            //{

                            //}
                            //else
                            //{
                            //    b.AddAnyHole(jbb.BjCenterPoint, HoleCreateFrom.Pillar);
                            //}
                            b.AddAnyHole(jbb.BjCenterPoint, HoleCreateFrom.Pillar);
                            //IsEqualsWithError
                            if (AllLinkPart.Where(t => t.BjCenterPoint.IsEqualsWithError(jbb.BjCenterPoint, Drawing.Scale)).Count() == 0)
                            //if (AllLinkPart.Where(t => t.BjCenterPoint == jbb.BjCenterPoint).Count()== 0)
                            {
                                b.LinkParts.Add(jbb);
                                AllLinkPart.Add(jbb);
                                JwLinkPart jb1 = new JwLinkPart();
                                jb1.BujianName = "B";
                                jb1.GouJianType = GouJianType.B;
                                jb1.BeamId = b.Id;
                                jb1.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Down : TaggDirect.Right;
                                jb1.BjCenterPoint = jbb.BjCenterPoint;
                                jb1.ParentBeam = b;
                                b.LinkParts.Add(jb1);
                                AllLinkPart.Add(jb1);
                            }

                            //如果存在BG构建 但是没有B匹配 
                            //    if (b.LinkParts.Where(t => t.BjCenterPoint == jbb.BjCenterPoint && t.BujianName == "BG").Count() > 0)
                            //{
                            //    b.LinkParts.Add(jbb);
                            //    AllLinkPart.Add(jbb);
                            //}
                            //else
                            //{
                            //    b.LinkParts.Add(jbb);
                            //    AllLinkPart.Add(jbb);
                            //    JwLinkPart jb1 = new JwLinkPart();
                            //    jb1.BujianName = "B";
                            //    jb1.BeamId = b.Id;
                            //    jb1.BjCenterPoint = new JWPoint
                            //    {
                            //        X = Math.Round(a.CenterPoint.X, 2),
                            //        Y = Math.Round(a.CenterPoint.Y, 2)
                            //    };
                            //    jb1.ParentBeam = b;
                            //    b.LinkParts.Add(jb1);
                            //    AllLinkPart.Add(jb1);
                            //}
                        }
                    }
                        
                }
                //foreach (var a in zfxblocks)
                //{

                //    if (b.Contains(a.CenterPoint))
                //    {
                //        yiguishublocks.Add(a.Id);
                //        b.ZhuBlocks.Add(new JwBlock(a.CenterPoint));
                //        //b.ZhuBlocks.Add(JwShapeHelper.CreateNewBlock(a));
                //        JwLinkPart jbb = new JwLinkPart();
                //        jbb.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Up : TaggDirect.Left;
                //        jbb.BujianName = "B";
                //        jbb.GouJianType = GouJianType.B;
                //        //jbb.BjCenterPoint = new JWPoint
                //        //{
                //        //    X = Math.Round(a.CenterPoint.X, 0),
                //        //    Y = Math.Round(a.CenterPoint.Y, 0)
                //        //};
                //        jbb.BjCenterPoint = new JWPoint
                //        {
                //            X = Math.Round(a.CenterPoint.X, 6),
                //            Y = Math.Round(a.CenterPoint.Y, 6)
                //        };
                //        jbb.ParentBeam = b;
                //        jbb.BeamId = b.Id;

                //        //JwKongZu kongzu = new JwKongZu
                //        //{
                //        //    KongNum = 4,
                //        //    SuoShuMian = KongzuSuoshuMian.All,
                //        //    Position = jbb.BjCenterPoint,
                //        //    Sourec = KongzuSuoshuMian.Center,
                //        //    BeamId = b.Id,
                //        //    Type = KongzuType.B
                //        //};
                //        ////r.Kongzus.Add(bfkongzu);
                //        //b.AddHole(kongzu);
                //        var bhs = b.Holes.Where(t => t.Location.IsEqualsWithError(jbb.BjCenterPoint, Drawing.Scale));
                //        if(bhs.Count()>0)
                //        {

                //        }
                //        else
                //        {
                //            b.AddAnyHole(jbb.BjCenterPoint, HoleCreateFrom.Pillar);
                //        }
                //        //IsEqualsWithError
                //        if (AllLinkPart.Where(t => t.BjCenterPoint.IsEqualsWithError(jbb.BjCenterPoint, Drawing.Scale)).Count() == 0)
                //        //if (AllLinkPart.Where(t => t.BjCenterPoint == jbb.BjCenterPoint).Count()== 0)
                //        {
                //            b.LinkParts.Add(jbb);
                //            AllLinkPart.Add(jbb);
                //            JwLinkPart jb1 = new JwLinkPart();
                //            jb1.BujianName = "B";
                //            jb1.GouJianType = GouJianType.B;
                //            jb1.BeamId = b.Id;
                //            jb1.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Down : TaggDirect.Right;
                //            jb1.BjCenterPoint = jbb.BjCenterPoint;
                //            jb1.ParentBeam = b;
                //            b.LinkParts.Add(jb1);
                //            AllLinkPart.Add(jb1);
                //        }

                //            //如果存在BG构建 但是没有B匹配 
                //        //    if (b.LinkParts.Where(t => t.BjCenterPoint == jbb.BjCenterPoint && t.BujianName == "BG").Count() > 0)
                //        //{
                //        //    b.LinkParts.Add(jbb);
                //        //    AllLinkPart.Add(jbb);
                //        //}
                //        //else
                //        //{
                //        //    b.LinkParts.Add(jbb);
                //        //    AllLinkPart.Add(jbb);
                //        //    JwLinkPart jb1 = new JwLinkPart();
                //        //    jb1.BujianName = "B";
                //        //    jb1.BeamId = b.Id;
                //        //    jb1.BjCenterPoint = new JWPoint
                //        //    {
                //        //        X = Math.Round(a.CenterPoint.X, 2),
                //        //        Y = Math.Round(a.CenterPoint.Y, 2)
                //        //    };
                //        //    jb1.ParentBeam = b;
                //        //    b.LinkParts.Add(jb1);
                //        //    AllLinkPart.Add(jb1);
                //        //}
                //    }
                //}
                if (Pillars != null)
                {
                    foreach (var z in Pillars)
                    {
                        if (b.Contains(z.CenterPoint))
                        {
                            b.BeamPillars.Add(z);
                        }
                    }
                }
                
            }



            var idlst = _tempBeams.Select(t => t.Id).ToList();

            var weibeams = Beams.Where(t => !idlst.Contains(t.Id)).ToList();
            foreach (var b in weibeams)
            {
                foreach (var a in zfxblockcenter)
                {

                    if (b.Contains(a))
                    {
                        b.ZhuBlocks.Add(new JwBlock(Drawing, a));
                        JwLinkPart jbb = new JwLinkPart();
                        jbb.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Up : TaggDirect.Left;
                        jbb.BujianName = "B";
                        jbb.GouJianType = GouJianType.B;
                        //jbb.BjCenterPoint = new JWPoint
                        //{
                        //    X = Math.Round(a.CenterPoint.X, 0),
                        //    Y = Math.Round(a.CenterPoint.Y, 0)
                        //};
                        jbb.BjCenterPoint = new JWPoint
                        {
                            X = a.X,
                            Y = a.Y
                        };
                        jbb.ParentBeam = b;
                        jbb.BeamId = b.Id;
                        if (AllLinkPart.Where(t => t.BjCenterPoint.IsEqualsWithError(jbb.BjCenterPoint, Drawing.Scale)).Count() == 0)
                        //if (AllLinkPart.Where(t => t.BjCenterPoint == jbb.BjCenterPoint).Count() == 0)
                        {
                            b.LinkParts.Add(jbb);
                            AllLinkPart.Add(jbb);
                            JwLinkPart jb1 = new JwLinkPart();
                            jb1.BujianName = "B";
                            jb1.GouJianType = GouJianType.B;
                            jb1.BeamId = b.Id;
                            jb1.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Down : TaggDirect.Right;
                            jb1.BjCenterPoint = new JWPoint
                            {
                                X = a.X,
                                Y = a.Y
                            };
                            jb1.ParentBeam = b;
                            b.LinkParts.Add(jb1);
                            AllLinkPart.Add(jb1);
                        }
                        //JwKongZu kongzu = new JwKongZu
                        //{
                        //    KongNum = 4,
                        //    SuoShuMian = KongzuSuoshuMian.All,
                        //    Position = jbb.BjCenterPoint,
                        //    Sourec = KongzuSuoshuMian.Center,
                        //    BeamId = b.Id,
                        //    Type = KongzuType.B
                        //};
                        ////r.Kongzus.Add(bfkongzu);
                        //b.AddHole(kongzu);
                        b.AddAnyHole(jbb.BjCenterPoint, HoleCreateFrom.Pillar);

                        //如果存在BG构建 但是没有B匹配 
                        //    if (b.LinkParts.Where(t => t.BjCenterPoint == jbb.BjCenterPoint && t.BujianName == "BG").Count() > 0)
                        //{
                        //    b.LinkParts.Add(jbb);
                        //    AllLinkPart.Add(jbb);
                        //}
                        //else
                        //{
                        //    b.LinkParts.Add(jbb);
                        //    AllLinkPart.Add(jbb);
                        //    JwLinkPart jb1 = new JwLinkPart();
                        //    jb1.BujianName = "B";
                        //    jb1.BeamId = b.Id;
                        //    jb1.BjCenterPoint = new JWPoint
                        //    {
                        //        X = Math.Round(a.CenterPoint.X, 2),
                        //        Y = Math.Round(a.CenterPoint.Y, 2)
                        //    };
                        //    jb1.ParentBeam = b;
                        //    b.LinkParts.Add(jb1);
                        //    AllLinkPart.Add(jb1);
                        //}
                    }
                }
                //foreach (var a in zfxblocks)
                //{

                //    if (b.Contains(a.CenterPoint))
                //    {
                //        b.ZhuBlocks.Add(JwShapeHelper.CreateNewBlock(a));
                //        JwLinkPart jbb = new JwLinkPart();
                //        jbb.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Up : TaggDirect.Left;
                //        jbb.BujianName = "B";
                //        jbb.GouJianType = GouJianType.B;
                //        //jbb.BjCenterPoint = new JWPoint
                //        //{
                //        //    X = Math.Round(a.CenterPoint.X, 0),
                //        //    Y = Math.Round(a.CenterPoint.Y, 0)
                //        //};
                //        jbb.BjCenterPoint = new JWPoint
                //        {
                //            X = a.CenterPoint.X,
                //            Y = a.CenterPoint.Y
                //        };
                //        jbb.ParentBeam = b;
                //        jbb.BeamId = b.Id;
                //        if (AllLinkPart.Where(t => t.BjCenterPoint.IsEqualsWithError(jbb.BjCenterPoint, Drawing.Scale)).Count() == 0)
                //            //if (AllLinkPart.Where(t => t.BjCenterPoint == jbb.BjCenterPoint).Count() == 0)
                //        {
                //            b.LinkParts.Add(jbb);
                //            AllLinkPart.Add(jbb);
                //            JwLinkPart jb1 = new JwLinkPart();
                //            jb1.BujianName = "B";
                //            jb1.GouJianType = GouJianType.B;
                //            jb1.BeamId = b.Id;
                //            jb1.Directed = b.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Down : TaggDirect.Right;
                //            jb1.BjCenterPoint = new JWPoint
                //            {
                //                X = a.CenterPoint.X,
                //                Y = a.CenterPoint.Y
                //            };
                //            jb1.ParentBeam = b;
                //            b.LinkParts.Add(jb1);
                //            AllLinkPart.Add(jb1);
                //        }
                //        //JwKongZu kongzu = new JwKongZu
                //        //{
                //        //    KongNum = 4,
                //        //    SuoShuMian = KongzuSuoshuMian.All,
                //        //    Position = jbb.BjCenterPoint,
                //        //    Sourec = KongzuSuoshuMian.Center,
                //        //    BeamId = b.Id,
                //        //    Type = KongzuType.B
                //        //};
                //        ////r.Kongzus.Add(bfkongzu);
                //        //b.AddHole(kongzu);
                //        b.AddAnyHole(jbb.BjCenterPoint, HoleCreateFrom.Pillar);

                //        //如果存在BG构建 但是没有B匹配 
                //        //    if (b.LinkParts.Where(t => t.BjCenterPoint == jbb.BjCenterPoint && t.BujianName == "BG").Count() > 0)
                //        //{
                //        //    b.LinkParts.Add(jbb);
                //        //    AllLinkPart.Add(jbb);
                //        //}
                //        //else
                //        //{
                //        //    b.LinkParts.Add(jbb);
                //        //    AllLinkPart.Add(jbb);
                //        //    JwLinkPart jb1 = new JwLinkPart();
                //        //    jb1.BujianName = "B";
                //        //    jb1.BeamId = b.Id;
                //        //    jb1.BjCenterPoint = new JWPoint
                //        //    {
                //        //        X = Math.Round(a.CenterPoint.X, 2),
                //        //        Y = Math.Round(a.CenterPoint.Y, 2)
                //        //    };
                //        //    jb1.ParentBeam = b;
                //        //    b.LinkParts.Add(jb1);
                //        //    AllLinkPart.Add(jb1);
                //        //}
                //    }
                //}
                if (Pillars != null)
                {
                    foreach (var z in Pillars)
                    {
                        if (b.Contains(z.CenterPoint))
                        {
                            b.BeamPillars.Add(z);
                        }
                    }
                }
            }

            var wchulifk=zfxblocks.Where(t=>!yiguishublocks.Contains(t.Id)).ToList();
            var qgblst = Beams.Where(t => t.IsQiegeBeam).ToList();
            foreach(var bll in wchulifk)
            {
                foreach(var qgb in qgblst)
                {
                    //if(qgb.HasQiegeStart)
                    //{
                    //    if(bll.CenterPoint==qgb.StartXinPoint)
                    //    {
                    //        var b=qgb.Holes.First(t=>t.LocationCenter==bll.CenterPoint);
                    //        b!.changeByOther( HoleCreateFrom.Pillar);
                    //    }
                       
                    //}
                    //if(qgb.HasQiegeEnd)
                    //{
                    //    if (bll.CenterPoint == qgb.EndXinPoint)
                    //    {
                    //        var b = qgb.Holes.First(t => t.LocationCenter == bll.CenterPoint);
                    //        b!.changeByOther(HoleCreateFrom.Pillar);
                    //    }
                    //}
                }
            }

            ///2026年4月21日 针对切割位置上下 有柱的情况 暂时不处理 默认J 上下都有孔就可以了 简略方法
            //if(ParentQieGeBeam?.Count>0)
            //{
            //    foreach(var qgb in ParentQieGeBeam)
            //    {
            //        foreach(var qiegezu in qgb.jwQiegeZus)
            //        {
            //            var qgpoint = qgb.DirectionType == BeamDirectionType.Horizontal ? new JWPoint(qiegezu.Qiegezb, qgb.Center) : new JWPoint(qgb.Center, qiegezu.Qiegezb);

            //        }
            //    }
            //}


            var parentlsts= _tempBeams.Where(t => t.IsParentBeam).ToList();
            var cc= parentlsts.Sum(t=>t.LinkParts.Count(q=>q.IsLianjie));

            ////统计独立
            //if (Pillars?.Count > 0)
            //{
            //    if (Pillars.Where(t => !t.HasBeam).Count() > 0)
            //    {
            //        var wbpillars = Pillars.Where(t => !t.HasBeam);
            //        foreach (var z in wbpillars)
            //        {
            //            foreach (var zb in z.Blocks)
            //            {
            //                if (zb.Iszhengfangxing)
            //                {
            //                    JwLinkPart jb1 = new JwLinkPart();
            //                    jb1.BujianName = "B";
            //                    jb1.GouJianType = GouJianType.B;
            //                    //jb1.BeamId = b.Id;
            //                    jb1.Directed = TaggDirect.Down;
            //                    jb1.BjCenterPoint = new JWPoint
            //                    {
            //                        X = zb.CenterPoint.X,
            //                        Y = zb.CenterPoint.Y
            //                    };
            //                    jb1.IsNoBeam = true;
            //                    AllLinkPart.Add(jb1);
            //                    IndependentLinkPart.Add(jb1);
            //                    JwLinkPart jb2 = new JwLinkPart();
            //                    jb2.BujianName = "B";
            //                    jb2.GouJianType = GouJianType.B;
            //                    //jb1.BeamId = b.Id;
            //                    jb2.Directed = TaggDirect.Up;
            //                    jb2.BjCenterPoint = new JWPoint
            //                    {
            //                        X = zb.CenterPoint.X,
            //                        Y = zb.CenterPoint.Y
            //                    };
            //                    jb2.IsNoBeam = true;
            //                    AllLinkPart.Add(jb2);
            //                    IndependentLinkPart.Add(jb2);
            //                }
            //            }
            //        }
            //    }
            //}
        }

        public void panduanBeamduankou()
        {
            if (Beams.Count > 0)
            {
                foreach(var beam in Beams) 
                {
                    double lg = Math.Round((beam.DirectionType == BeamDirectionType.Horizontal ? beam.Width : beam.Height) * Drawing.Scale, 0);
                    beam.Length = lg;
                    string s = "B";
                    double jians = -50;
                    string e = "B";
                    double jiane = -50;
                    //if (beam.HasStartSide)
                    //{
                        s = beam.StartTelosType == KongzuType.Center ? "B" : beam.StartTelosType.ToString();
                        if (beam.StartTelosType == KongzuType.B)
                        {
                            
                            jians = -50;
                        }
                        if (beam.StartTelosType == KongzuType.G)
                        {
                            beam.HasBFG = true;
                            jians = 55;
                        }
                        if (beam.StartTelosType == KongzuType.J)
                        {
                            jians = 3;
                        }
                        //jians = beam.StartTelosType == KongzuType.G ? 55 : 3;
                    //}
                    //if (beam.HasEndSide)
                    //{
                        e = beam.EndTelosType == KongzuType.Center ? "B" : beam.EndTelosType.ToString();
                        if (beam.EndTelosType == KongzuType.B)
                        {
                            jiane = -50;
                        }
                        if (beam.EndTelosType == KongzuType.G)
                        {
                                beam.HasBFG = true;
                            jiane = 55;
                        }
                        if (beam.EndTelosType == KongzuType.J)
                        {
                            jiane = 3;
                        }
                        //jiane = beam.EndTelosType == KongzuType.G ? 55 : 3;
                    //}
                    lg = lg + jians + jiane;
                    //2024年12月9日
                    beam.XXLength = Math.Round((beam.EndCenter - beam.StartCenter) * Drawing.Scale, 0);
                    int mkkk = (int)Drawing.Settings.Ktype;
                    var mkkkk = mkkk / 2;
                    double y = lg % mkkkk;

                    int c = (int)lg / mkkkk;
                    var zmu = NormalizePrefix(s, e);
                    //if (y==0)
                    //{
                    //    beam.BeamCode = string.Format("{0}{1}", zmu, c);
                    //}
                    //else
                    //{
                    //    beam.BeamCode = string.Format("{0}{1}+{2}", zmu, c, Math.Round(y,0));
                    //}
                    
                }
            }
        }

        string NormalizePrefix(string s, string e)
        {
            // 如果两个端点相同，比如 BB、GG、JJ → 合并为一个
            if (s == e)
            {
                if (s == "J")
                {
                    return "JJ";
                }
                else
                {
                    return s;
                }
            }
                

            // 特定组合顺序调整
            var pair = s + e;
            return pair switch
            {
                "GB" => "BG",
                "JB" => "BJ",
                "JG" => "GJ",
                "GJ" => "GJ",
                "BJ" => "BJ",
                "BG" => "BG",
                _ => pair // 默认不变
            };
        }


        public void ChangeJwwEnojiToText()
        {
            foreach (var moji in ParseMojiLst)
            {
                var jt = new JwTagg(Drawing, moji);
                if (Pillars?.Count > 0 && jt.HasParseSuccess)
                {
                    jt.SelectOwnPillar(Pillars);
                }
                _jwwmojitaggs.Add(jt);
            }
        }

        /// <summary>
        /// 二次寻找扩大偏差值
        /// </summary>
        private void SecondExtendTextPillar()
        {
            if(Pillars?.Count > 0 && _jwwmojitaggs.Count > 0)
            {
                var spillarlst = Pillars.Where(t => !t.HasTag).ToList();
                var staggs=_jwwmojitaggs.Where(t=>!t.HasPillar).ToList();
                if (spillarlst.Count > 0 && staggs.Count > 0)
                {
                    var txwcha = 2*JwConstants.TextParseMaxDistance / Drawing.Scale;
                    var chuizhiwucha =2* JwConstants.TextParseChuizhiMaxDistance / Drawing.Scale;
                    foreach(var tg in staggs)
                    {
                        if (tg.DirectionType == BeamDirectionType.Horizontal)
                        {
                            var lst= Pillars.Where(t => t.DirectionType == tg.DirectionType&&!t.HasTag).ToList();
                            if(lst.Count > 0)
                            {
                                foreach (var pill in lst)
                                {
                                    //同向误差
                                    if (tg.Center.X <= pill.CenterPoint.X + txwcha && tg.Center.X >= pill.CenterPoint.X - txwcha)
                                    {
                                        //垂直向误差 水平的 统计向上的
                                        if (tg.Center.Y <= pill.TopLeft.Y + chuizhiwucha && tg.Center.Y >= pill.CenterPoint.Y)
                                        {
                                            tg.NearPillar = pill;
                                            tg.PillarId = pill.Id;
                                            pill.Tagg = tg;
                                            pill.TagId = tg.Id;
                                            pill.TagName = tg.Title;
                                            pill.HasTag = true;
                                            tg.HasPillar = true;
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            var lst = Pillars.Where(t => ((t.DirectionType == tg.DirectionType) || t.BaseType == PillarBaseType.SinglePillar) && !t.HasTag).ToList();
                            foreach (var pill in lst)
                            {
                                //同向误差
                                if (tg.Center.Y <= pill.CenterPoint.Y + txwcha && tg.Center.Y >= pill.CenterPoint.Y - txwcha)
                                {
                                    //垂直向误差 水平的 统计向上的
                                    if (tg.Center.X >= pill.TopLeft.X - chuizhiwucha && tg.Center.X <= pill.CenterPoint.X)
                                    {
                                        tg.NearPillar = pill;
                                        tg.PillarId = pill.Id;
                                        pill.Tagg = tg;
                                        pill.TagId = tg.Id;
                                        pill.TagName = tg.Title;
                                        pill.HasTag = true;
                                        tg.HasPillar = true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            
        }

        /// <summary>
        /// 水平 向下找  垂直 向右
        /// </summary>
        private void ThirdExtendTextPillar()
        {
            if (Pillars?.Count > 0 && _jwwmojitaggs.Count > 0)
            {
                var spillarlst = Pillars.Where(t => !t.HasTag).ToList();
                var staggs = _jwwmojitaggs.Where(t => !t.HasPillar).ToList();
                if (spillarlst.Count > 0 && staggs.Count > 0)
                {
                    var txwcha =  2*JwConstants.TextParseMaxDistance / Drawing.Scale;
                    var chuizhiwucha =2* JwConstants.TextParseChuizhiMaxDistance / Drawing.Scale;
                    foreach (var tg in staggs)
                    {
                        if (tg.DirectionType == BeamDirectionType.Horizontal)
                        {
                            var lst = Pillars.Where(t => t.DirectionType == tg.DirectionType && !t.HasTag).ToList();
                            if (lst.Count > 0)
                            {
                                foreach (var pill in lst)
                                {
                                    //同向误差
                                    if (tg.Center.X <= pill.CenterPoint.X + txwcha && tg.Center.X >= pill.CenterPoint.X - txwcha)
                                    {
                                        //垂直向误差 水平的 统计向上的
                                        if (tg.Center.Y <= pill.CenterPoint.Y  && tg.Center.Y >= pill.BottomLeft.Y- chuizhiwucha)
                                        {
                                            tg.NearPillar = pill;
                                            tg.PillarId = pill.Id;
                                            pill.Tagg = tg;
                                            pill.TagId = tg.Id;
                                            pill.TagName = tg.Title;
                                            pill.HasTag = true;
                                            tg.HasPillar = true;
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            var lst = Pillars.Where(t => ((t.DirectionType == tg.DirectionType) || t.BaseType == PillarBaseType.SinglePillar) && !t.HasTag).ToList();
                            foreach (var pill in lst)
                            {
                                //同向误差
                                if (tg.Center.Y <= pill.CenterPoint.Y + txwcha && tg.Center.Y >= pill.CenterPoint.Y - txwcha)
                                {
                                    //垂直向误差 水平的 统计向上的
                                    if (tg.Center.X <= pill.TopRight.X + chuizhiwucha && tg.Center.X >= pill.CenterPoint.X)
                                    {
                                        tg.NearPillar = pill;
                                        tg.PillarId = pill.Id;
                                        pill.Tagg = tg;
                                        pill.TagId = tg.Id;
                                        pill.TagName = tg.Title;
                                        pill.HasTag = true;
                                        tg.HasPillar = true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        private void LastTextPillar()
        {
            if (Pillars?.Count > 0 && _jwwmojitaggs.Count > 0)
            {
                var spillarlst = Pillars.Where(t => !t.HasTag).ToList();
                var staggs = _jwwmojitaggs.Where(t => !t.HasPillar).ToList();
                if (spillarlst.Count > 0 && staggs.Count > 0)
                {
                    var txwcha = 2 * JwConstants.TextParseMaxDistance / Drawing.Scale;
                    var chuizhiwucha = 2 * JwConstants.TextParseChuizhiMaxDistance / Drawing.Scale;
                    foreach (var tg in staggs)
                    {
                        if (tg.DirectionType == BeamDirectionType.Horizontal)
                        {
                            var lst = Pillars.Where(t => t.DirectionType == tg.DirectionType && !t.HasTag).ToList();
                            if (lst.Count > 0)
                            {
                                foreach (var pill in lst)
                                {
                                    //同向误差
                                    if (tg.Center.X <= pill.TopRight.X && tg.Center.X >= pill.TopLeft.X)
                                    {
                                        //垂直向误差 水平的 统计向上的
                                        if (tg.Center.Y <= pill.CenterPoint.Y && tg.Center.Y >= pill.BottomLeft.Y - chuizhiwucha)
                                        {
                                            tg.NearPillar = pill;
                                            tg.PillarId = pill.Id;
                                            pill.Tagg = tg;
                                            pill.TagId = tg.Id;
                                            pill.TagName = tg.Title;
                                            pill.HasTag = true;
                                            tg.HasPillar = true;
                                        }
                                        //垂直向误差 水平的 统计向上的
                                        else if (tg.Center.Y <= pill.TopLeft.Y + chuizhiwucha && tg.Center.Y >= pill.CenterPoint.Y)
                                        {
                                            tg.NearPillar = pill;
                                            tg.PillarId = pill.Id;
                                            pill.Tagg = tg;
                                            pill.TagId = tg.Id;
                                            pill.TagName = tg.Title;
                                            pill.HasTag = true;
                                            tg.HasPillar = true;
                                        }

                                    }
                                }
                            }
                        }
                        else
                        {
                            var lst = Pillars.Where(t => ((t.DirectionType == tg.DirectionType) || t.BaseType == PillarBaseType.SinglePillar) && !t.HasTag).ToList();
                            foreach (var pill in lst)
                            {
                                //同向误差
                                if (tg.Center.Y <= pill.TopLeft.Y && tg.Center.Y >= pill.BottomLeft.Y )
                                {
                                    //you
                                    if (tg.Center.X <= pill.TopRight.X + chuizhiwucha && tg.Center.X >= pill.CenterPoint.X)
                                    {
                                        tg.NearPillar = pill;
                                        tg.PillarId = pill.Id;
                                        pill.Tagg = tg;
                                        pill.TagId = tg.Id;
                                        pill.TagName = tg.Title;
                                        pill.HasTag = true;
                                        tg.HasPillar = true;
                                    }
                                    //垂直向误差 水平的 统计向上的
                                    else if (tg.Center.X >= pill.TopLeft.X - chuizhiwucha && tg.Center.X <= pill.CenterPoint.X)
                                    {
                                        tg.NearPillar = pill;
                                        tg.PillarId = pill.Id;
                                        pill.Tagg = tg;
                                        pill.TagId = tg.Id;
                                        pill.TagName = tg.Title;
                                        pill.HasTag = true;
                                        tg.HasPillar = true;
                                    }
                                }
                            }
                        }
                    }
                }
                //2026年3月17日
                MarkBeam = (int)Drawing.Settings.Ktype;
            }
        }

        /// <summary>
        /// 2026年4月20日只有是G或者J才进行修正 其他的按照实际测量值进行计算 待修改
        /// beam调用AbsolutePD 生成hole加工集合
        /// </summary>
        private void Revision()
        {
            int mkkk = (int)Drawing.Settings.Ktype;
            var mkkkk = mkkk / 2;
            foreach (var b in Beams)
            {
                double wd = 0;
                if (b.DirectionType == BeamDirectionType.Horizontal)
                {
                    b.AbsolutePD = Math.Round(b.TopLeft.X, 6);//不用更改数据库从新生成间隔数据
                    wd=b.TopRight.X - b.TopLeft.X;
                    b.WidthScale = Math.Round(wd * Drawing.Scale, 0);
                    b.Width = Math.Round(wd, 2);
                }
                else if(b.DirectionType==BeamDirectionType.Vertical)
                {
                    b.AbsolutePD = Math.Round(b.BottomLeft.Y, 6);//不用更改数据库从新生成间隔数据
                    wd=b.TopLeft.Y - b.BottomLeft.Y;
                    b.HeightScale = Math.Round(wd * Drawing.Scale, 0);
                    b.Height = Math.Round(wd, 2);
                }
                double xcd = 0;
                //foreach(var c in b.jwBeamMarks)
                //{
                //    xcd= xcd+(c.HasError ? c.PreCenterCorrect : c.PreCenterDistance);
                //}
                xcd = b.EndCenter - b.StartCenter;
                var s = b.StartTelosType == KongzuType.Center ? "B" : b.StartTelosType.ToString();
                var e = b.EndTelosType == KongzuType.Center ? "B" : b.EndTelosType.ToString();
                b.XXLength =Math.Round( Math.Round(xcd, 2) * Drawing.Scale,0);
                b.Length = Math.Max(b.HeightScale, b.WidthScale);
                    //if (b.StartTelosType == KongzuType.B)
                //{
                //    bml = bml + 50 ;

                //}
                //if (b.StartTelosType == KongzuType.G)
                //{

                //    bml = bml - 55;
                //    //startx = this.xstartx + 55 / Drawing.Scale;
                //}
                //if (b.StartTelosType == KongzuType.J)
                //{
                //    bml = bml - 3 ;
                //    //startx = this.xstartx + 3 / Drawing.Scale;
                //}
                //if (b.EndTelosType == KongzuType.B)
                //{
                //    bml = bml + 50;
                //    //endx = xendx + 50 / Drawing.Scale;
                //}
                //if (b.EndTelosType == KongzuType.G)
                //{
                //    bml = bml - 55;
                //    //endx = this.xendx - 55 / Drawing.Scale;
                //}
                //if (b.EndTelosType == KongzuType.J)
                //{
                //    bml = bml - 3 ;
                //    //endx = xendx - 3 / Drawing.Scale;
                //}

                
                //if (b.DirectionType == BeamDirectionType.Horizontal)
                //{
                //    b.Width = Math.Round(bml / Drawing.Scale, 2);
                //}
                //if (b.DirectionType == BeamDirectionType.Vertical)
                //{
                //    b.Height = Math.Round(bml / Drawing.Scale, 2);
                //}

                double y = b.XXLength % mkkkk;

                int q = (int)b.XXLength / mkkkk;
                var zmu = NormalizePrefix(s, e);
                if (y == 0)
                {
                    b.InitialBeamCode = string.Format("{0}{1}A", zmu, q);
                    //b.BeamCode = string.Format("{0}{1}A", zmu, q);
                }
                else
                {
                    b.InitialBeamCode = string.Format("{0}{1}+{2}", zmu, q, Math.Round(y, 0));
                    //b.BeamCode = string.Format("{0}{1}+{2}", zmu, q, Math.Round(y, 0));
                }
            }
            //2025年12月7日 针对相同的梁符号进行abcd后缀处理
            //var grouped = Beams.GroupBy(t => t.InitialBeamCode).Where(g => g.Count() > 1);

            //foreach (var group in grouped)
            //{
            //    char suffix = 'A';
            //    foreach (var beam in group)
            //    {
            //        if(suffix=='I'|| suffix == 'O')
            //        {
            //            suffix++;
            //        }
            //        //beam.BeamCode= beam.BeamCode.TrimEnd('A');
            //        beam.BeamCode = $"{group.Key.TrimEnd('A')}{suffix}";
            //        suffix++;
            //    }
            //}
            //2026年4月18日 修改梁符号
            var grouped = Beams.GroupBy(t => t.InitialBeamCode).ToList();
            foreach(var group in grouped)
            {
                if (group.Count() == 1)
                {
                    group.First().BeamCode = group.Key;
                }
                else
                {
                    var subGroups = group
        .GroupBy(b => b.GetBeamSignature())
        .ToList();
                    string basecode=group.Key;
                    if (basecode.EndsWith("A"))
                    {
                        basecode = basecode[..^1];
                    }
                    if (subGroups.Count > 1)
                    {
                        for (int i = 0; i < subGroups.Count; i++)
                        {

                            string code = basecode;

                            //if (i > 0)
                            //{
                            //    //code += GetSuffix(i - 1);
                            //    code += JwExtend.GetSuffix(i - 1);
                            //}
                            if (code.Contains("+"))
                            {
                                code += JwExtend.GetSuffixK(i);
                            }
                            else
                            {
                                code += JwExtend.GetSuffix(i);
                            }
                                

                            foreach (var b in subGroups[i])
                                b.BeamCode = code;
                        }
                    }
                    else
                    {
                        foreach (var b in subGroups[0])
                            b.BeamCode = basecode;
                    }
                        
                }
            }
        }

        List<JwDownPillarMark> tempmarks;

        List<JwDownPillarMark> DownPillarMarks = new List<JwDownPillarMark>();

        /// <summary>
        /// 2026年3月15日 将使用block的地方替换为centerpoint
        /// </summary>
        public void parseDownPillars()
        {
            brParseBySetting();
             tempmarks = new List<JwDownPillarMark>();
            for (int i = 0; i < brXians.Count; i++)
            {
                var nowxian=brXians[i];
                if (!nowxian.IsSelected)
                {
                    for (int j = i + 1; j < brXians.Count; j++)
                    {
                        JwLineIntersector lineIntersector = new JwLineIntersector();
                        var erxian = brXians[j];
                        if (!nowxian.IsSelected && !erxian.IsSelected)
                        {
                            if (lineIntersector.ComputeIntersect(nowxian, brXians[j]) == 1)
                            {
                                nowxian.IsSelected = true;
                                erxian.IsSelected = true;
                                JwDownPillarMark pillarMark = new JwDownPillarMark();
                                pillarMark.Id = Guid.NewGuid().ToString();
                                pillarMark.CenterPoint = lineIntersector.IntersectionPoint;
                                pillarMark.Line1 = nowxian;
                                pillarMark.Line2 = erxian;
                                tempmarks.Add(pillarMark);
                                break;
                            }
                        }

                    }
                    nowxian.IsSelected = true;
                }
            }

            if (Beams?.Count > 0&&tempmarks.Count>0)
            {
                foreach (var beam in Beams)
                {
                    var bno = tempmarks.Where(t => !t.HasBeam).ToList();
                    if (bno?.Count > 0) {
                        foreach (var bq in bno)
                        {
                            if (beam.Contains(bq.CenterPoint))
                            {
                                bq.HasBeam = true;
                                bq.OwerBeam = beam;
                                beam.AddAnyHole(bq.CenterPoint, HoleCreateFrom.DownPillar);
                            }
                            
                        }
                    }
                }
            }

            if (tempmarks?.Count > 0) {
                foreach (var item in tempmarks)
                {
                    if (item.HasBeam)
                    {
                        if (item.OwerBeam.DirectionType == BeamDirectionType.Horizontal)
                        {
                            if (Math.Abs(item.CenterPoint.Y - item.OwerBeam.Center) <= 0.02)
                            {
                                item.IsInBeamCenter = true;
                            }
                            //if (item.CenterPoint.Y == item.OwerBeam.Center)
                            //{
                            //    item.IsInBeamCenter = true;
                            //}
                        }
                        else
                        {
                            if (Math.Abs(item.CenterPoint.X - item.OwerBeam.Center) <= 0.02)
                            {
                                item.IsInBeamCenter = true;
                            }
                        }
                    }
                }
            }

            //条件一 必须是在梁内，
            var centermarks = tempmarks.Where(t => t.IsInBeamCenter).ToList();
            //条件二 判断是否有上柱，待增加 柱类增加 是否有下柱标识
            //遍历所有柱，进行判断
            
            List<JwBlock> alb= new List<JwBlock>();
            List<JWPoint> alcp = new List<JWPoint>();
            DownPillarMarks = tempmarks;
            if (Pillars?.Count > 0)
            {
                foreach (var p in Pillars)
                {
                    alcp.AddRange(p.CenterPoints);
                }
                if (alcp.Count > 0)
                {
                    foreach (var downitem in centermarks)
                    {
                        var z = alcp.Count(t => t.IsEqualsWithError(downitem.CenterPoint, Drawing.Scale));
                        //blocks.Where(t=>t.)

                        if (z > 0)
                        {
                            downitem.HasPillar = true;
                        }

                    }
                }
            }
            //foreach (var p in Pillars)
            //{
            //    alb.AddRange(p.Blocks);
            //}
            //if (alb.Count > 0)
            //{
            //    foreach (var downitem in centermarks)
            //    {
            //        //blocks.Where(t=>t.)
            //        var z = alb.Count(t => t.Contains(downitem.CenterPoint));
            //        if (z > 0)
            //        {
            //            downitem.HasPillar = true;
            //        }

            //    }
            //}

            var nopillarcentermarks =centermarks.Where(t=>!t.HasPillar).ToList();


            foreach (var beam in nopillarcentermarks) {

                JwLinkPart jbb = new JwLinkPart();
                jbb.Directed = beam.OwerBeam.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Up : TaggDirect.Left;
                jbb.BujianName = "B";
                jbb.GouJianType = GouJianType.B;
                //jbb.BjCenterPoint = new JWPoint
                //{
                //    X = Math.Round(a.CenterPoint.X, 0),
                //    Y = Math.Round(a.CenterPoint.Y, 0)
                //};
                jbb.BjCenterPoint = beam.CenterPoint;
                jbb.ParentBeam = beam.OwerBeam;
                jbb.BeamId = beam.OwerBeam.Id;
                jbb.IsDownPillar = true;

                if (AllLinkPart.Where(t => t.BjCenterPoint.IsEqualsWithError(jbb.BjCenterPoint, Drawing.Scale)).Count() == 0)
                {
                    beam.OwerBeam.AddAnyHole(beam.CenterPoint, HoleCreateFrom.Pillar, null, false, false);
                    beam.OwerBeam.LinkParts.Add(jbb);
                    AllLinkPart.Add(jbb);
                    JwLinkPart jb1 = new JwLinkPart();
                    jb1.BujianName = "B";
                    jb1.GouJianType = GouJianType.B;
                    jb1.BeamId = beam.OwerBeam.Id;
                    jb1.IsDownPillar = true;
                    jb1.Directed = beam.OwerBeam.DirectionType == BeamDirectionType.Horizontal ? TaggDirect.Down : TaggDirect.Right;
                    jb1.BjCenterPoint = beam.CenterPoint;
                    jb1.ParentBeam = beam.OwerBeam;
                    beam.OwerBeam.LinkParts.Add(jb1);
                    AllLinkPart.Add(jb1);
                }
            }


            var zz = centermarks.Count;

        }

        private void StatisticalBBGquantity()
        {
            GouJianZongshu = AllLinkPart.Count;
            string allgjmsg = string.Format("BBG all count is :{0}{1}", GouJianZongshu, Environment.NewLine);
            Log.Debug("{Msg}", allgjmsg);
            Log.Debug("{Msg}", string.Format("duli bb is {0}{1}", IndependentLinkPart.Count, Environment.NewLine));
            BBCount = AllLinkPart.Where(t => t.GouJianType == GouJianType.B).Count();
            BGCount = AllLinkPart.Where(t => t.GouJianType == GouJianType.BG).Count();
            Log.Debug("{Msg}", string.Format("bb is {0}{1}", BBCount, Environment.NewLine));
            Log.Debug("{Msg}", string.Format("bg is {0}{1}", BGCount, Environment.NewLine));
        }

        private void Getmian(JwXian xian, JWMian mian)
        {
            beamxiantempids.Add(xian.Id);
            var z = beamxianIds.Except(beamxiantempids).ToList();
            foreach (var x in z)
            {
                var obj = beamxians.FirstOrDefault(t => t.Id == x);
                if (!object.ReferenceEquals(obj, null))
                //if (obj != null)
                {
                    if (xian.Isxiangjiao(obj))
                    {
                        if (!obj.IsSelected)
                        {

                            bool isadd = true;
                            foreach (var xobj in mian.Xians)
                            {
                                if (obj == xobj)
                                {
                                    isadd = false;
                                    break;
                                }
                            }
                            if (isadd)
                            {
                                obj.IsSelected = true;
                                mian.Xians.Add(obj);
                                Getmian(obj, mian);
                            }

                        }
                    }
                }

            }
        }

        /// <summary>
        /// 切割使用 增加到总的alllinkpart
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void AddLinkPartEvent(object sender, AddLinkPartArgs e)
        {
            if (AllLinkPart != null)
            {
                if(e.LinkPart != null)
                {
                    var c=AllLinkPart.Where(t=>t.BjCenterPoint==e.LinkPart.BjCenterPoint&&t.Directed==e.LinkPart.Directed).ToList();
                    if(c.Count()==0)
                    {
                        AllLinkPart.Add(e.LinkPart);
                    }
                }
            }
        }

        List<JwXian> Lianjies;

        private void lianjiexianByJwwsen() 
        {
            Lianjies = new List<JwXian>();
            if (LianjieLst.Count > 0)
            {
                foreach (var sen in LianjieLst)
                {
                    JWPoint ps = new JWPoint(sen.m_start_x, sen.m_start_y);
                    JWPoint pe = new JWPoint(sen.m_end_x, sen.m_end_y);
                    JwXian j = new JwXian(ps, pe);
                    Lianjies.Add(j);
                }
            }
        }

        private List<JwChengduiXian> _tempchengduixians = new List<JwChengduiXian>();


        /// <summary>
        /// 先判断成对出现的线条
        /// Drawing.Settings.LianjieParsingMethod 两种检索解析方法
        /// </summary>
        private void parsenLianjie()
        {
            lianjiexianByJwwsen();

            tempmarks = new List<JwDownPillarMark>();

            if (Lianjies.Count > 0)
            {
                
                for (int i = 0; i < Lianjies.Count; i++)
                {
                    var nowxian = Lianjies[i];
                    if (!nowxian.IsSelected)
                    {
                        for (int j = i + 1; j < Lianjies.Count; j++)
                        {
                            JwLineIntersector lineIntersector = new JwLineIntersector();
                            var erxian = Lianjies[j];
                            if (!nowxian.IsSelected && !erxian.IsSelected)
                            {
                                if (lineIntersector.ComputeIntersect(nowxian, erxian) == 1)
                                {
                                    nowxian.IsSelected = true;
                                    erxian.IsSelected = true;
                                    JwChengduiXian z = new JwChengduiXian
                                    {
                                        XianOne = nowxian,
                                        XianTwo = erxian
                                    };
                                    z.Xians = new List<JwXian> { nowxian, erxian };
                                    _tempchengduixians.Add(z);
                                    break;
                                }
                            }

                        }
                        nowxian.IsSelected = true;
                    }
                }
            }
            if (_tempchengduixians.Count > 0)
            {
                findlianjie();


                var zq = LianjieSingles.Count;
            }

        }

        private List<string> _lianjiebeamids = new List<string>();

        /// <summary>
        /// 对成对的 交叉线进一步筛选
        /// Drawing.Settings.LianjieParsingMethod
        /// 第一层先区分 绘制表示的链接方式
        /// 第二层区分BR 还是VPL
        /// </summary>
        private void findlianjie()
        {
            if (Drawing.Settings.LjCompentType == LianjieCompentType.BR8)
            {
                if (Drawing.Settings.LianjieParsingMethod == LianjieParsingMethod.CenterPoint)
                {
                    foreach (var p in _tempchengduixians)
                    {
                        p.GroupId = Guid.NewGuid().ToString();
                        //判断 duixian 是否是链接交叉 符合这些特性
                        processCenterChengdui(p);
                    }
                }
                else if (Drawing.Settings.LianjieParsingMethod == LianjieParsingMethod.OnBeam)
                {
                    foreach (var p in _tempchengduixians)
                    {
                        p.GroupId = Guid.NewGuid().ToString();
                        //判断 duixian 是否是链接交叉 符合这些特性
                        processChengduiXian(p);
                    }
                }
            }
            else
            {
                if (Drawing.Settings.LianjieParsingMethod == LianjieParsingMethod.CenterPoint)
                {
                    foreach (var p in _tempchengduixians)
                    {
                        p.GroupId = Guid.NewGuid().ToString();
                        //判断 duixian 是否是链接交叉 符合这些特性
                        processCenterVPLChengdui(p);
                    }
                }
                else if (Drawing.Settings.LianjieParsingMethod == LianjieParsingMethod.OnBeam)
                {
                    foreach (var p in _tempchengduixians)
                    {
                        p.GroupId = Guid.NewGuid().ToString();
                        //判断 duixian 是否是链接交叉 符合这些特性
                        processChengduiXian(p);
                    }
                }
            }
            
        }

        public List<JwLianjieSingle> LianjieSingles = new List<JwLianjieSingle>();


        /// <summary>
        /// 2025年6月5日 暂时走不下去
        /// 成对取max的length为双方的长度
        /// </summary>
        /// <param name="jwChengduiXian"></param>
        private void processChengduiXian(JwChengduiXian jwChengduiXian)
        {
            double maxlg = 0;
            JwLianjieSingle jwLianjie = findBeam3(jwChengduiXian.XianOne);
            if (jwLianjie.IsCreateSuccess)
            {
                jwLianjie.GroupId = jwChengduiXian.GroupId;
                LianjieSingles.Add(jwLianjie);
                //maxlg=Math.Max(maxlg, jwLianjie.Length);

            }
            JwLianjieSingle jwLianjies = findBeam3(jwChengduiXian.XianTwo);
            if (jwLianjies.IsCreateSuccess)
            {
                jwLianjies.GroupId = jwChengduiXian.GroupId;
                LianjieSingles.Add(jwLianjies);
                //maxlg = Math.Max(maxlg, jwLianjies.Length);
            }
             if (Math.Abs(jwLianjies.Length - jwLianjie.Length) <= 30)
{
    var minLength = Math.Min(jwLianjies.Length, jwLianjie.Length);
                jwLianjies.Length = minLength;
                jwLianjie.Length = minLength;
}
            //jwLianjies.Length = maxlg;
            //jwLianjie.Length = maxlg;
        }

        private void processCenterChengdui(JwChengduiXian jwChengduiXian)
        {
            //JwLianjieSingle jwLianjie = findBeam(xian);
            //if (jwLianjie.IsCreateSuccess)
            //{
            //    LianjieSingles.Add(jwLianjie);
            //}
            double maxlg = 0;
            JwLianjieSingle jwLianjie=findCenter(jwChengduiXian.XianOne);
            if (jwLianjie.IsCreateSuccess)
            {
                jwLianjie.GroupId = jwChengduiXian.GroupId;
                LianjieSingles.Add(jwLianjie);
                //maxlg = Math.Max(maxlg, jwLianjie.Length);
            }
            JwLianjieSingle jwLianjie1= findCenter(jwChengduiXian.XianTwo);

            if (jwLianjie1.IsCreateSuccess)
            {
                LianjieSingles.Add(jwLianjie1);
                jwLianjie1.GroupId = jwChengduiXian.GroupId;
                //maxlg = Math.Max(maxlg, jwLianjie1.Length);
            }
            if (Math.Abs(jwLianjie1.Length - jwLianjie.Length) <= 30)
            {
                var minLength = Math.Min(jwLianjie1.Length, jwLianjie.Length);
                jwLianjie1.Length = minLength;
                jwLianjie.Length = minLength;
            }
            //jwLianjie.Length = maxlg;
            //jwLianjie1.Length = maxlg;
        }

        private void processCenterVPLChengdui(JwChengduiXian jwChengduiXian)
        {
            //JwLianjieSingle jwLianjie = findBeam(xian);
            //if (jwLianjie.IsCreateSuccess)
            //{
            //    LianjieSingles.Add(jwLianjie);
            //}
            double maxlg = 0;
            JwLianjieSingle jwLianjie = findVPLCenter(jwChengduiXian.XianOne);
            if (jwLianjie.IsCreateSuccess)
            {
                jwLianjie.GroupId = jwChengduiXian.GroupId;
                LianjieSingles.Add(jwLianjie);
                maxlg = Math.Max(maxlg, jwLianjie.Length);
            }
            JwLianjieSingle jwLianjie1 = findVPLCenter(jwChengduiXian.XianTwo);

            if (jwLianjie1.IsCreateSuccess)
            {
                LianjieSingles.Add(jwLianjie1);
                jwLianjie1.GroupId = jwChengduiXian.GroupId;
                maxlg = Math.Max(maxlg, jwLianjie1.Length);
            }
            jwLianjie.Length = maxlg;
            jwLianjie1.Length = maxlg;
        }

        /// <summary>
        /// 暂时缺少对*4*2的判断
        /// 如果是VPL 不额外打孔更改计算逻辑
        /// </summary>
        /// <param name="xian"></param>
        /// <returns></returns>
        private JwLianjieSingle findCenter(JwXian xian)
        {
            var youxiaotouchs = Touchs.Where(t => !t.WinnerBeam.IsParentBeam).ToList();
            xian.Reorder();//按照x排序
            JwLianjieSingle jwLianjieSingle = new JwLianjieSingle(Drawing);
            jwLianjieSingle.IsCreateSuccess = false;
            var f = Touchs.FirstOrDefault(t => xian.Pone.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
            double banjing = JwConstants.EllipseSpacing / (2 * Drawing.Scale);
            double pinyi = JwConstants.PianchaLianjieValue / Drawing.Scale;
            double realy = 0;
            double realx = 0;
            double endrealy = 0;
            double endrealx = 0;
            JwHole starthole;
            JwHole endhole;
            ZhengfuType starttype, endtype;
            if (f!=null)
            {
                var l=Touchs.FirstOrDefault(t=>xian.Ptwo.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
                if(l!=null)
                {
                    jwLianjieSingle.IsCreateSuccess = true;
                    //说明为中心连接
                    var pinbeam = f.WinnerBeam;
                    if (pinbeam.DirectionType == BeamDirectionType.Horizontal)
                    {
                        realx = f.JieChuPoint.X+pinyi;
                        //判断孔上下 所以比对Y值
                        if (xian.Ptwo.Y > pinbeam.Center)
                        {
                            //水平梁上方
                            realy = pinbeam.Center + banjing;
                            starttype = ZhengfuType.Add;
                            jwLianjieSingle.StartPosition = LianjiePosition.Up;
                        }
                        else
                        {
                            realy = pinbeam.Center - banjing;
                            starttype = ZhengfuType.Reduce;
                            jwLianjieSingle.StartPosition = LianjiePosition.Down;
                            //水平梁下方
                        }
                        
                        //2026年7月18日
                        starthole = f.JwHoleG.AppendHole(false,f.WinnerBeam);
                        starthole.Beam = f.WinnerBeam;
                                   //starthole.Direct=starttype;
                        starthole.IsPairedChanged = false;
                        f.WinnerBeam.Holes.Add(starthole);
                        if (f.WinnerBeam.IsParentBeam)
                        {
                            var clst = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == f.WinnerBeam.Id).ToList();
                            var sf = clst.FirstOrDefault(t => t.Contains(starthole.Location));
                            if (sf != null)
                            {
                                starthole.Beam = sf;
                                sf.Holes.Add(starthole);
                            }
                        }
                        //var ff = f.WinnerBeam.jwQiegeZus.Find(t => Math.Round(t.Qiegezb, 2) == Math.Round(f.LoserBeam.Center, 2));
                        //    if (ff != null)
                        //    {
                        //        ff.AJwBeam.holesorder();
                        //        ff.AJwBeam.Holes.First().HasBhLinkHole = true;
                        //    //2026年7月18日
                        //    ff.AJwBeam.Holes.Add(starthole);
                        //}
                    }
                    else
                    {
                        //垂直梁
                        realx = f.JieChuPoint.X + banjing;
                        if (xian.Ptwo.Y > xian.Pone.Y)
                        {
                            //水平梁上方
                            realy = f.LoserBeam.Center + (84 / Drawing.Scale);
                            f.JwHoleG.HasBhLinkHole = true;
                            //2026年7月18日
                            //2026年7月18日
                            starthole = f.JwHoleG.AppendHole(false,f.WinnerBeam);
                            starthole.Beam = f.WinnerBeam;
                            //starthole.Direct = starttype;
                            starthole.IsPairedChanged = false;
                            f.WinnerBeam.Holes.Add(starthole);
                            if (f.WinnerBeam.IsParentBeam)
                            {
                                var clst = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == f.WinnerBeam.Id).ToList();
                                var sf = clst.FirstOrDefault(t => t.Contains(starthole.Location));
                                if (sf != null)
                                {
                                    starthole.Beam = sf;
                                    sf.Holes.Add(starthole);
                                }
                            }
                            //if (f.WinnerBeam.IsParentBeam)
                            //{
                            //    var ff = f.WinnerBeam.jwQiegeZus.Find(t => Math.Round(t.Qiegezb, 2) == Math.Round(f.LoserBeam.Center, 2));
                            //    if (ff != null)
                            //    {
                            //        //f.RJwBeam.EndSide.KongZu.HasPreLinkHole = true;
                            //        ff.AJwBeam.holesorder();
                            //        ff.AJwBeam.Holes.First().HasBhLinkHole = true;
                            //        //2026年7月18日
                            //        ff.AJwBeam.Holes.Add(starthole);
                            //    }
                            //}
                            
                        }
                        else
                        {
                            //水平梁下方
                            realy = f.LoserBeam.Center - pinyi;
                            f.JwHoleG.HasPreLinkHole = true;
                            //2026年7月18日
                            //2026年7月18日
                            starthole = f.JwHoleG.AppendHole(true, f.WinnerBeam);
                            starthole.Beam = f.WinnerBeam;
                            f.WinnerBeam.Holes.Add(starthole);
                            if (f.WinnerBeam.IsParentBeam)
                            {
                                var clst = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == f.WinnerBeam.Id).ToList();
                                var sf = clst.FirstOrDefault(t => t.Contains(starthole.Location));
                                if (sf != null)
                                {
                                    starthole.Beam = sf;
                                    sf.Holes.Add(starthole);
                                }
                            }
                            //if (f.WinnerBeam.IsParentBeam)
                            //{
                            //    var ff = f.WinnerBeam.jwQiegeZus.Find(t => Math.Round(t.Qiegezb, 2) == Math.Round(f.LoserBeam.Center, 2));
                            //    if (ff != null)
                            //    {
                            //        //f.RJwBeam.EndSide.KongZu.HasPreLinkHole = true;
                            //        ff.RJwBeam.holesorder();
                            //        ff.RJwBeam.Holes.Last().HasPreLinkHole = true;//2026年7月18日
                            //        ff.RJwBeam.Holes.Add(starthole);
                            //    }
                            //}
                            
                        }
                    }
                    if(l.WinnerBeam.DirectionType==BeamDirectionType.Horizontal)
                    {
                        //判断孔上下 所以比对Y值
                        if (xian.Pone.Y > l.WinnerBeam.Center)
                        {
                            //水平梁上方
                            endrealy = l.WinnerBeam.Center + banjing;
                            endtype = ZhengfuType.Add;
                            jwLianjieSingle.EndPosition = LianjiePosition.Up;
                        }
                        else
                        {
                            endrealy = l.WinnerBeam.Center - banjing;
                            endtype = ZhengfuType.Reduce;
                            jwLianjieSingle.EndPosition = LianjiePosition.Down;
                            //水平梁下方
                        }
                        //垂直梁左侧
                        endrealx = l.LoserBeam.Center - (84 / Drawing.Scale);
                        l.JwHoleG.HasPreLinkHole = true;
                        //2026年7月18日
                        //2026年7月18日
                        endhole = l.JwHoleG.AppendHole(true, l.WinnerBeam);
                        endhole.Beam = l.WinnerBeam;
                        //endhole.Direct = endtype;
                        endhole.IsPairedChanged = false;
                        l.WinnerBeam.Holes.Add(endhole);
                        if (l.WinnerBeam.IsParentBeam)
                        {
                            var clst = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == l.WinnerBeam.Id).ToList();
                            var sf = clst.FirstOrDefault(t => t.Contains(endhole.Location));
                            if (sf != null)
                            {
                                endhole.Beam = sf;
                                sf.Holes.Add(endhole);
                            }
                        }
                        //var ff = l.WinnerBeam.jwQiegeZus.Find(t => Math.Round(t.Qiegezb, 2) == Math.Round(l.LoserBeam.Center, 2));
                        //if (ff != null)
                        //{
                        //    //f.RJwBeam.EndSide.KongZu.HasPreLinkHole = true;
                        //    ff.RJwBeam.holesorder();
                        //    ff.RJwBeam.Holes.Last().HasPreLinkHole = true;
                        //    ff.RJwBeam.Holes.Add(endhole);
                        //}
                        //if (xian.Pone.X > xian.Ptwo.X)
                        //{
                        //    //垂直梁右侧
                        //    endrealx = l.LoserBeam.Center + (84 / Drawing.Scale);
                        //    l.JwHoleG.HasBhLinkHole = true;
                        //    //var ff = l.WinnerBeam.jwQiegeZus.Find(t => Math.Round(t.Qiegezb, 2) == Math.Round(l.LoserBeam.Center, 2));
                        //    //if (ff != null)
                        //    //{
                        //    //    //f.RJwBeam.EndSide.KongZu.HasPreLinkHole = true;
                        //    //    ff.RJwBeam.holesorder();
                        //    //    ff.RJwBeam.Holes.First().HasBhLinkHole = true;
                        //    //}
                        //}
                        //else
                        //{

                        //}
                    }
                    else
                    {
                        //垂直梁
                        endrealx = l.WinnerBeam.Center - banjing;
                        //if (xian.Pone.X > l.WinnerBeam.Center)
                        //{
                        //    //垂直梁右侧
                        //    endrealx = l.WinnerBeam.Center + banjing;
                        //    //endtype = ZhengfuType.Add;
                        //    jwLianjieSingle.EndPosition = LianjiePosition.Right;
                        //}
                        //else
                        //{
                        //    //垂直梁左侧
                        //    endrealx = l.WinnerBeam.Center - banjing;
                        //    //endtype = ZhengfuType.Reduce;
                        //    jwLianjieSingle.EndPosition = LianjiePosition.Left;
                        //}
                        jwLianjieSingle.EndPosition = LianjiePosition.Left;
                        if (xian.Pone.Y > xian.Ptwo.Y)
                        {
                            //水平梁上方
                            endrealy = l.LoserBeam.Center + pinyi;
                            //l.JwHoleG.HasBhLinkHole = true;
                            //2026年7月18日
                            endhole = l.JwHoleG.AppendHole(false, l.WinnerBeam);
                            endhole.Beam = l.WinnerBeam;
                            //endhole.Direct = endtype;
                            endhole.IsPairedChanged = false;
                            l.WinnerBeam.Holes.Add(endhole);
                            if (l.WinnerBeam.IsParentBeam)
                            {
                                var clst = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == l.WinnerBeam.Id).ToList();
                                var sf = clst.FirstOrDefault(t => t.Contains(endhole.Location));
                                if (sf != null)
                                {
                                    endhole.Beam = sf;
                                    sf.Holes.Add(endhole);
                                }
                            }
                            //if (l.WinnerBeam.IsParentBeam)
                            //{
                            //    var ff = l.WinnerBeam.jwQiegeZus.Find(t => Math.Round(t.Qiegezb, 2) == Math.Round(l.LoserBeam.Center, 2));
                            //    if (ff != null)
                            //    {
                            //        //f.RJwBeam.EndSide.KongZu.HasPreLinkHole = true;
                            //        ff.AJwBeam.holesorder();
                            //        ff.AJwBeam.Holes.First().HasBhLinkHole = true;
                            //        ff.AJwBeam.Holes.Add(endhole);
                            //    }

                            //}

                        }
                        else
                        {
                            //水平梁下方
                            endrealy = l.LoserBeam.Center - pinyi;
                            
                            l.JwHoleG.HasPreLinkHole = true;
                            
                            //2026年7月18日
                            endhole = l.JwHoleG.AppendHole(true, l.WinnerBeam);
                            endhole.Beam = l.WinnerBeam;

                            //endhole.Direct = endtype;
                            endhole.IsPairedChanged = false;
                            l.WinnerBeam.Holes.Add(endhole);
                            if (l.WinnerBeam.IsParentBeam)
                            {
                                var clst = Beams.Where(t => t.IsQiegeBeam && t.ParentBeam?.Id == l.WinnerBeam.Id).ToList();
                                var sf = clst.FirstOrDefault(t => t.Contains(endhole.Location));
                                if (sf != null)
                                {
                                    endhole.Beam = sf;
                                    sf.Holes.Add(endhole);
                                }
                            }
                            //if (l.WinnerBeam.IsParentBeam)
                            //{
                            //    var ff = l.WinnerBeam.jwQiegeZus.Find(t => Math.Round(t.Qiegezb, 2) == Math.Round(l.LoserBeam.Center, 2));
                            //    l.WinnerBeam.Holes.Add(endhole);
                            //    if (ff != null)
                            //    {
                            //        //f.RJwBeam.EndSide.KongZu.HasPreLinkHole = true;
                            //        ff.RJwBeam.holesorder();
                            //        ff.RJwBeam.Holes.Last().HasPreLinkHole = true;
                            //        ff.RJwBeam.Holes.Add(endhole);
                            //    }
                            //}
                            
                        }
                    }
                    jwLianjieSingle.Start = new JwPointBeam(Drawing)
                    {
                        RealPoint = new JWPoint(realx, realy),
                        Hole= starthole,
                        //Direct= starttype,
                        HasChange=false,
                        Position= jwLianjieSingle.StartPosition

                    };
                    holeOwners.Add(starthole,new HoleOwnerInfo { IsStart=true,Lianjie=jwLianjieSingle});
                    jwLianjieSingle.StartHoleOriginal = jwLianjieSingle.StartHole = starthole;

                    jwLianjieSingle.End = new JwPointBeam(Drawing)
                    {
                        RealPoint = new JWPoint(endrealx, endrealy),
                        Hole = endhole,
                        //Direct = endtype,
                        HasChange = false,
                        Position = jwLianjieSingle.EndPosition
                    };
                    jwLianjieSingle.EndHoleOriginal=jwLianjieSingle.EndHole = endhole;

                    jwLianjieSingle.IsCreateSuccess = true;
                    holeOwners.Add(endhole, new HoleOwnerInfo { IsStart = false, Lianjie = jwLianjieSingle });
                    //var pdlst = l.WinnerBeam.Holes.Where(t => t.HoleCenter < point.Y).OrderByDescending(t => t.HoleCenter).ToList();
                    var lg=JwExtend.Distance(jwLianjieSingle.Start.RealPoint, jwLianjieSingle.End.RealPoint);
                    var dl = Math.Round(lg, 1) * Drawing.Scale;
                    dl = dl - 220;//减部件长度
                    jwLianjieSingle.Length = Math.Round(dl, 0);
                    if (xian.Ptwo.Y > xian.Pone.Y)
                    {
                        jwLianjieSingle.YAdd = true;
                    }
                    else
                    {
                        jwLianjieSingle.YAdd = false;
                    }
                }
                else
                {

                }
            }
            return jwLianjieSingle;
        }

        private JwLianjieSingle findVPLCenter(JwXian xian)
        {
            double bfsuojin = (JwConstants.BeamWidth / 2 + JwConstants.Gjianju + JwConstants.Gjubian+JwConstants.Kongjing) / Drawing.Scale;
            double vplww = JwConstants.VPLCompentWidth / Drawing.Scale;
            var youxiaotouchs = Touchs.Where(t => !t.WinnerBeam.IsParentBeam).ToList();
            xian.Reorder();//按照x排序
            JwLianjieSingle jwLianjieSingle = new JwLianjieSingle(Drawing);
            jwLianjieSingle.IsCreateSuccess = false;
            var f = Touchs.FirstOrDefault(t => xian.Pone.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
            double banjing = JwConstants.EllipseSpacing / (2 * Drawing.Scale);
            double pinyi = JwConstants.PianchaLianjieValue / Drawing.Scale;
            double realy = 0;
            double realx = 0;
            double endrealy = 0;
            double endrealx = 0;
            JwHole starthole;
            JwHole endhole;
            ZhengfuType starttype, endtype;
            if (f != null)
            {
                var l = Touchs.FirstOrDefault(t => xian.Ptwo.IsEqualsWithError(t.JieChuPoint, Drawing.Scale));
                if (l != null)
                {
                    jwLianjieSingle.IsCreateSuccess = true;
                    //说明为中心连接
                    var pinbeam = f.WinnerBeam;
                    if (pinbeam.DirectionType == BeamDirectionType.Horizontal)
                    {
                        realx = f.JieChuPoint.X + vplww;
                        //判断孔上下 所以比对Y值 
                        if (xian.Ptwo.Y > xian.Pone.Y)
                        {
                            realy = pinbeam.Center + bfsuojin;
                            jwLianjieSingle.VPLStartPosition=BeamEndPosition.下右;
                        }
                        else
                        {
                            realy=pinbeam.Center - bfsuojin;
                            jwLianjieSingle.VPLStartPosition = BeamEndPosition.上右;
                        }
                        jwLianjieSingle.StartPosition = LianjiePosition.Right;
                    }
                    else
                    {
                        //垂直梁
                        realx = pinbeam.Center + bfsuojin;

                        if (xian.Ptwo.Y > xian.Pone.Y)
                        {
                            //水平梁上方
                            realy = f.LoserBeam.Center + vplww;
                            jwLianjieSingle.StartPosition = LianjiePosition.Up;
                            jwLianjieSingle.VPLStartPosition = BeamEndPosition.左上;
                        }
                        else
                        {
                            realy = f.LoserBeam.Center - vplww;
                            jwLianjieSingle.StartPosition = LianjiePosition.Down;
                            jwLianjieSingle.VPLStartPosition = BeamEndPosition.左下;
                        }

                    }
                    if (l.WinnerBeam.DirectionType == BeamDirectionType.Horizontal)
                    {
                        endrealx = l.LoserBeam.Center - vplww;
                        jwLianjieSingle.EndPosition = LianjiePosition.Left;
                        if (xian.Ptwo.Y > xian.Pone.Y)
                        {
                            endrealy = l.WinnerBeam.Center - bfsuojin;
                            jwLianjieSingle.VPLEndPosition = BeamEndPosition.上左;
                        }
                        else
                        {
                            endrealy = l.WinnerBeam.Center + bfsuojin;
                            jwLianjieSingle.VPLEndPosition = BeamEndPosition.下左;
                        }
                        
                    }
                    else
                    {
                        //垂直梁
                        endrealx = l.WinnerBeam.Center -bfsuojin;
                        if (xian.Ptwo.Y > xian.Pone.Y)
                        {
                            endrealy = l.JieChuPoint.Y - vplww;
                            jwLianjieSingle.EndPosition = LianjiePosition.Down;
                            jwLianjieSingle.VPLEndPosition = BeamEndPosition.右下;
                        }
                        else
                        {
                            endrealy = l.JieChuPoint.Y+ vplww; 
                            jwLianjieSingle.StartPosition = LianjiePosition.Up;
                            jwLianjieSingle.VPLEndPosition = BeamEndPosition.右上;
                        }
                        
                    }
                    jwLianjieSingle.Start = new JwPointBeam(Drawing)
                    {
                        RealPoint = new JWPoint(realx, realy),
                        Hole = null,
                        //Direct= starttype,
                        HasChange = false,
                        Position = jwLianjieSingle.StartPosition

                    };
                    jwLianjieSingle.Start.RealPointOriginal= jwLianjieSingle.Start.RealPoint;
                    jwLianjieSingle.End = new JwPointBeam(Drawing)
                    {
                        RealPoint = new JWPoint(endrealx, endrealy),
                        Hole = null,
                        //Direct = endtype,
                        HasChange = false,
                        Position = jwLianjieSingle.EndPosition
                    };
                    jwLianjieSingle.End.RealPointOriginal = jwLianjieSingle.End.RealPoint;
                    jwLianjieSingle.IsCreateSuccess = true;
                    var lg = JwExtend.Distance(jwLianjieSingle.Start.RealPoint, jwLianjieSingle.End.RealPoint);
                    var dl = Math.Round(lg, 1) * Drawing.Scale;
                    dl = dl - 220;//减部件长度
                    jwLianjieSingle.Length = Math.Round(dl, 0);
                    if (xian.Ptwo.Y > xian.Pone.Y)
                    {
                        jwLianjieSingle.YAdd = true;
                    }
                    else
                    {
                        jwLianjieSingle.YAdd = false;
                    }
                }
                else
                {

                }
            }
            return jwLianjieSingle;
        }

        private List<JwAddedHoleMark> _tempaddmarks = new List<JwAddedHoleMark>();

        public List<JwAddedHoleMark> AddMarks;

        /// <summary>
        /// 前提 默认此处无孔
        /// </summary>
        private void ewaikongHandle()
        {
            AddMarks=new List<JwAddedHoleMark>();
            ewaikongXians();
            if (_jwewaikong.Count > 0)
            {

                for (int i = 0; i < _jwewaikong.Count; i++)
                {
                    var nowxian = _jwewaikong[i];
                    if (!nowxian.IsSelected)
                    {
                        for (int j = i + 1; j < _jwewaikong.Count; j++)
                        {
                            JwLineIntersector lineIntersector = new JwLineIntersector();
                            var erxian = _jwewaikong[j];
                            if (!nowxian.IsSelected && !erxian.IsSelected)
                            {
                                if (lineIntersector.ComputeIntersect(nowxian, erxian) == 1)
                                {
                                    nowxian.IsSelected = true;
                                    erxian.IsSelected = true;
                                    JwAddedHoleMark jwAdded=new JwAddedHoleMark();
                                    jwAdded.Id = Guid.NewGuid().ToString();
                                    jwAdded.CenterPoint = lineIntersector.IntersectionPoint;
                                    jwAdded.Line1 = nowxian;
                                    jwAdded.Line2 = erxian;
                                    _tempaddmarks.Add(jwAdded);
                                    break;
                                }
                            }

                        }
                        nowxian.IsSelected = true;
                    }
                }

                if (Beams?.Count > 0 && _tempaddmarks.Count > 0)
                {
                    foreach (var beam in Beams)
                    {
                        var bno = _tempaddmarks.Where(t => !t.HasBeam).ToList();
                        if (bno?.Count > 0)
                        {
                            foreach (var bq in bno)
                            {
                                if (beam.Contains(bq.CenterPoint))
                                {
                                    bq.HasBeam = true;
                                    bq.OwerBeam  = beam;
                                    JWPoint holeCenter;
                                    if (beam.DirectionType == BeamDirectionType.Horizontal)
                                    {
                                        holeCenter = new JWPoint(bq.CenterPoint.X, beam.Center);
                                    }
                                    else
                                    {
                                        holeCenter = new JWPoint(beam.Center, bq.CenterPoint.Y);
                                    }
                                    bq.HoleCenter = holeCenter;
                                    beam.AddAnyHoleReturn(bq.HoleCenter, HoleCreateFrom.AddedHole, bq.CenterPoint);
                                    //暂时只增加了孔 没有增加金物的逻辑
                                    AddMarks.Add(bq);
                                }

                            }
                        }
                    }
                }

            }
        }

        List<JwXian> _jwewaikong;
        private void ewaikongXians()
        {
            _jwewaikong = new List<JwXian>();
            if (EwaiSensLst.Count > 0)
            {
                foreach (var sen in EwaiSensLst)
                {
                    JWPoint ps = new JWPoint(sen.m_start_x, sen.m_start_y);
                    JWPoint pe = new JWPoint(sen.m_end_x, sen.m_end_y);
                    JwXian j = new JwXian(ps, pe);
                    _jwewaikong.Add(j);
                }
            }
        }

        /// <summary>
        /// 处理连接线平移
        /// </summary>
        private void determineIfTranslationIsNeeded()
        {
            double py = Math.Round(JwConstants.LianjiePianyiPanding / Drawing.Scale, 4);
            if (LianjieSingles?.Count > 0)
            {
                foreach (var lianjie in LianjieSingles)
                {
                    if (lianjie.IsCreateSuccess)
                    {
                        var b = lianjie.Start.ShengfangBeam;
                        JWPoint startjiaodian;
                        if (b.DirectionType== BeamDirectionType.Horizontal)
                        {
                            //start为x轴增加
                            //end为x轴减少
                            
                            if (lianjie.YAdd)
                            {
                                //梁的上面线
                                var btopline=new JwXian(b.TopLeft, b.TopRight);
                                startjiaodian = offsetParallel(new JwXian(lianjie.Start.RealPoint,lianjie.End.RealPoint), btopline, py, OffsetMode.OffsetX,true);
                            }
                            else
                            {
                                //比对梁的下面线交叉
                                var bbottomline = new JwXian(b.BottomLeft, b.BottomRight);
                                startjiaodian = offsetParallel(new JwXian(lianjie.Start.RealPoint, lianjie.End.RealPoint), bbottomline, py, OffsetMode.OffsetX,false);
                            }                            
                        }
                        else
                        {
                            //如果胜放为垂直 加减与Yadd保持一致
                            var referenceline=new JwXian(b.TopRight, b.BottomRight);
                            startjiaodian = offsetParallel(new JwXian(lianjie.Start.RealPoint, lianjie.End.RealPoint), referenceline, py, OffsetMode.OffsetY,lianjie.YAdd);
                        }
                        var c = lianjie.End.ShengfangBeam;
                        JWPoint endjiaodian;
                        if (c.DirectionType == BeamDirectionType.Horizontal)
                        {
                            if(lianjie.YAdd)
                            {
                                //比对梁的下面线交叉
                                var cbottomline = new JwXian(c.BottomLeft, c.BottomRight);
                                endjiaodian = offsetParallel(new JwXian(lianjie.Start.RealPoint, lianjie.End.RealPoint), cbottomline, py, OffsetMode.OffsetX, false);
                                
                            }
                            else
                            {
                                //梁的上面线
                                var ctopline = new JwXian(c.TopLeft, c.TopRight);
                                endjiaodian = offsetParallel(new JwXian(lianjie.Start.RealPoint, lianjie.End.RealPoint), ctopline, py, OffsetMode.OffsetX, true);
                            }
                        }
                        else
                        {
                            var referenceline = new JwXian(c.TopLeft, c.BottomLeft);
                            endjiaodian = offsetParallel(new JwXian(lianjie.Start.RealPoint, lianjie.End.RealPoint), referenceline, py, OffsetMode.OffsetY, !lianjie.YAdd);
                        }
                        // var offsetPoint = offsetParallel(new JwXian(lianjie.Start.RealPoint, lianjie.End.RealPoint), null, 10, OffsetMode.OffsetX);
                    }
                }
            }
        }

        /// <summary>
        /// 平移交叉判定
        /// </summary>
        /// <param name="L1"></param>
        /// <param name="L2"></param>
        /// <param name="dist"></param>
        /// <param name="mode"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        private JWPoint offsetParallel(JwXian L1, JwXian L2, double dist, OffsetMode mode,bool isadd)
        {
            double dx = L1.Pone.X - L1.Pone.X;
            double dy = L1.Ptwo.Y - L1.Ptwo.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);

            if (len < 1e-9)
                throw new Exception("线段长度为 0");

            double offsetX = 0;
            double offsetY = 0;
            JWPoint pone, ptwo,jiaocha;
            if (mode == OffsetMode.OffsetX)
            {
                // ⭐ 将真实距离 dist 转换成 ΔX
                offsetX = dist * Math.Abs(dy) / len;
            }
            else
            {
                // ⭐ 将真实距离 dist 转换成 ΔY
                offsetY = dist * Math.Abs(dx) / len;
            }
            if(isadd)
            {
                // +dist 偏移
                 pone = new JWPoint(L1.Pone.X + offsetX, L1.Pone.Y + offsetY);
                 ptwo = new JWPoint(L1.Ptwo.X + offsetX, L1.Ptwo.Y + offsetY);
            }
            else
            {
                // -dist 偏移
                pone = new JWPoint(L1.Pone.X - offsetX, L1.Pone.Y - offsetY);
                ptwo = new JWPoint(L1.Ptwo.X - offsetX, L1.Ptwo.Y - offsetY);
            }
            JwXian offsetLine = new JwXian(pone, ptwo);
            JwLineIntersector lineIntersector = new JwLineIntersector();
            if (lineIntersector.ComputeIntersect(offsetLine, L2) == 1)
            {
                jiaocha = lineIntersector.IntersectionPoint;
            }
            else
            {
                jiaocha = null;
            }
            //// 求交点
            //var p_plus = SegmentIntersection(a1_plus, a2_plus, L2.Start, L2.End);
            //var p_minus = SegmentIntersection(a1_minus, a2_minus, L2.Start, L2.End);

            //return (p_plus, p_minus);
            return jiaocha;
        }

        private void JudgementSpacing()
        {
            Beams.ForEach(t =>
            {
                t.LianjieHolesCount = t.Holes.Count(t => t.FirstCreateFrom == HoleCreateFrom.Lianjie);
            });
            var lst = Beams.Where(t => t.LianjieHolesCount > 1).ToList();
            foreach(var b in lst)
            {
                var xianglinlst = FindHolePairs(b.Holes.Where(t => t.FirstCreateFrom == HoleCreateFrom.Lianjie).ToList());
                foreach(var cd in xianglinlst)
                {
                    // 假设我们要替换 A → B
                    if (holeOwners.TryGetValue(cd.A, out var owner))
                    {
                        cd.A.IsPairedChanged = true;

                        if (owner.IsStart)
                            owner.Lianjie.ReplaceStartHole(cd.B);
                        else
                            owner.Lianjie.ReplaceEndHole(cd.B);
                    }
                }
            }
        }

        Dictionary<JwHole, HoleOwnerInfo> holeOwners = new Dictionary<JwHole, HoleOwnerInfo>();

        private List<(JwHole A, JwHole B)> FindHolePairs(List<JwHole> holes)
        {
            if (holes == null || holes.Count < 2)
                return new List<(JwHole, JwHole)>();

            // 1. 按 HoleCenter 排序
            var ordered = holes.OrderBy(h => h.HoleCenter).ToList();

            var result = new List<(JwHole, JwHole)>();

            // 2. 扫描相邻 hole
            for (int i = 0; i < ordered.Count - 1; i++)
            {
                var h1 = ordered[i];
                var h2 = ordered[i + 1];

                double diff = Math.Abs(h2.HoleCenter - h1.HoleCenter);
                if (diff != 0) { 
                // 3. 差值小于 43 → 视为成对
                if (diff < Math.Round(JwConstants.LianjieSpacing/Drawing.Scale,2))
                {
                    h1.PairedHole = h2;
                    h2.PairedHole = h1;
                    result.Add((h1, h2));
                }
                }
            }

            return result;
        }

        private JwLianjieSingle findBeam3(JwXian xian)
        {
            try
            {
                if (xian == null) return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };
                try { xian.Reorder(); } catch { }

                var fist = xian.Pone; var last = xian.Ptwo;
                if (fist == null || last == null) return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };

                var sTouch = FindTouchForPoint(fist); var eTouch = FindTouchForPoint(last);
                if (sTouch == null || eTouch == null) return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };
                if (Drawing.Settings.LjCompentType == LianjieCompentType.BR8)
                {
                    var s = BuildPointBeamAndHoleSafe(fist, sTouch, true);
                    var e = BuildPointBeamAndHoleSafe(last, eTouch, false);
                    if (s.pb == null || s.hole == null || e.pb == null || e.hole == null)
                        return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };

                    if (Drawing.Settings.LjCompentType == LianjieCompentType.VPL)
                    {
                        return BuildVPLLianjieSingleSafe(s, e);
                    }
                    return BuildLianjieSingleSafe(s, e);
                }
                else
                {
                    var s = BuildVPLPointBeamAndHoleSafe(fist, sTouch, true);
                    var e = BuildVPLPointBeamAndHoleSafe(last, eTouch, false);
                    if (s.pb == null || s.hole == null || e.pb == null || e.hole == null)
                        return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };

                    return BuildVPLLianjieSingleSafe(s, e);
                    
                }
            }
            catch (Exception ex) {
                Suppressed("連結の識別", ex, $"line=({xian?.Pone?.X},{xian?.Pone?.Y})-({xian?.Ptwo?.X},{xian?.Ptwo?.Y})");
                return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };
            }
        }

        private JwTouch FindTouchForPoint(JWPoint pt)
        {
            try
            {
                if (pt == null || Touchs == null) return null;
                foreach (var t in Touchs)
                {
                    if (t == null) continue;
                    try
                    {
                        if (t.LoserBeam == null || !t.LoserBeam.ContainShenglue(pt)) continue;
                        var v = t.JwBeamVertical; if (v == null) continue;
                        double bb = Math.Round(v.IsShuipingLoser ? pt.X : pt.Y, 2);
                        if (double.IsNaN(v.InitialLoser)) continue;
                        if (Math.Abs(v.InitialLoser - bb) <= 0.05) return t;
                    }
                    catch (Exception ex) { Suppressed("接触点の検索", ex, $"pt=({pt.X},{pt.Y})"); continue; }
                }
            }
            catch (Exception ex) { Suppressed("接触点の検索", ex, $"pt=({pt?.X},{pt?.Y})"); }
            return null;
        }

        private JwLianjieSingle BuildLianjieSingleSafe(
            (JwPointBeam pb, JwHole hole, double x, double y) start,
            (JwPointBeam pb, JwHole hole, double x, double y) end)
        {
            try
            {
                if (start.pb == null || end.pb == null) return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };

                var lj = new JwLianjieSingle(Drawing)
                {
                    Start = start.pb,
                    End = end.pb,
                    StartPosition = start.pb.Position,
                    EndPosition = end.pb.Position,
                    StartHole = start.hole,
                    EndHole = end.hole,
                    StartHoleOriginal = start.hole,
                    EndHoleOriginal = end.hole,
                    IsCreateSuccess = true
                };

                try { start.pb.Hole = start.hole; } catch { }
                try { end.pb.Hole = end.hole; } catch { }
                try { start.pb.RealPoint = start.pb.RealPointOriginal = new JWPoint(start.x, start.y); } catch { }
                try { end.pb.RealPoint = end.pb.RealPointOriginal = new JWPoint(end.x, end.y); } catch { }

                try { if (start.hole != null && !holeOwners.ContainsKey(start.hole)) holeOwners.Add(start.hole, new HoleOwnerInfo { IsStart = true, Lianjie = lj }); } catch { }
                try { if (end.hole != null && !holeOwners.ContainsKey(end.hole)) holeOwners.Add(end.hole, new HoleOwnerInfo { IsStart = false, Lianjie = lj }); } catch { }

                try
                {
                    var a = start.pb.RealPoint; var b = end.pb.RealPoint;
                    double dist = (a != null && b != null) ? JwExtend.Distance(a, b) : 0;
                    if (double.IsNaN(dist) || double.IsInfinity(dist)) dist = 0;
                    double dl = Math.Round(dist, 1) * Drawing.Scale - 220;
                    lj.Length = Math.Round(dl / 10.0) * 10;
                }
                catch (Exception ex) { Suppressed("連結長さの計算", ex); lj.Length = 0; }

                return lj;
            }
            catch (Exception ex) { Suppressed("連結の生成", ex); return new JwLianjieSingle(Drawing) { IsCreateSuccess = false }; }
        }

        private JwLianjieSingle BuildVPLLianjieSingleSafe(
            (JwPointBeam pb, JwHole hole, double x, double y) start,
            (JwPointBeam pb, JwHole hole, double x, double y) end)
        {
            try
            {
                if (start.pb == null || end.pb == null) return new JwLianjieSingle(Drawing) { IsCreateSuccess = false };
                
                var lj = new JwLianjieSingle(Drawing)
                {
                    Start = start.pb,
                    End = end.pb,
                    StartPosition = start.pb.Position,
                    EndPosition = end.pb.Position,
                    StartHole = start.hole,
                    EndHole = end.hole,
                    StartHoleOriginal = start.hole,
                    EndHoleOriginal = end.hole,
                    IsCreateSuccess = true
                };

                //try { start.pb.Hole = start.hole; } catch { }
                //try { end.pb.Hole = end.hole; } catch { }
                try { start.pb.RealPoint = start.pb.RealPointOriginal = new JWPoint(start.x, start.y); } catch { }
                try { end.pb.RealPoint = end.pb.RealPointOriginal = new JWPoint(end.x, end.y); } catch { }

                //try { if (start.hole != null && !holeOwners.ContainsKey(start.hole)) holeOwners.Add(start.hole, new HoleOwnerInfo { IsStart = true, Lianjie = lj }); } catch { }
                //try { if (end.hole != null && !holeOwners.ContainsKey(end.hole)) holeOwners.Add(end.hole, new HoleOwnerInfo { IsStart = false, Lianjie = lj }); } catch { }

                try
                {
                    var a = start.pb.RealPoint; var b = end.pb.RealPoint;
                    double dist = (a != null && b != null) ? JwExtend.Distance(a, b) : 0;
                    if (double.IsNaN(dist) || double.IsInfinity(dist)) dist = 0;
                    double dl = Math.Round(dist, 1) * Drawing.Scale - 220;
                    lj.Length = Math.Round(dl / 10.0) * 10;
                    lj.VPLEndPosition = end.pb.VPLPosition;
                    lj.VPLStartPosition = start.pb.VPLPosition;
                }
                catch (Exception ex) { Suppressed("連結長さの計算", ex); lj.Length = 0; }

                return lj;
            }
            catch (Exception ex) { Suppressed("連結の生成", ex); return new JwLianjieSingle(Drawing) { IsCreateSuccess = false }; }
        }


        private (JwPointBeam pb, JwHole hole, double x, double y) BuildPointBeamAndHoleSafe(JWPoint pt, JwTouch touch, bool isStart)
        {
            try
            {
                if (pt == null || touch == null) return (null, null, 0, 0);
                double scale = (Drawing.Scale == 0 || double.IsNaN(Drawing.Scale)) ? 1 : Drawing.Scale;
                double banjing = JwConstants.EllipseSpacing / (2 * scale);
                double touchbanjing = JwConstants.PianchaLianjieValue / scale;

                var pb = new JwPointBeam(Drawing, pt, touch, isStart);
                var winner = touch.WinnerBeam; if (winner == null) return (pb, null, 0, 0);

                double x = 0, y = 0;
                if (winner.DirectionType == BeamDirectionType.Horizontal)
                {
                    double center = winner.Center;
                    pb.Position = (pt.Y > center) ? LianjiePosition.Up : LianjiePosition.Down;
                    y = center + (pb.Position == LianjiePosition.Up ? banjing : -banjing);

                    var p = winner.Holes?.Where(h => h != null && h.FirstCreateFrom != HoleCreateFrom.Lianjie)
                                .Where(h => isStart ? h.HoleCenter > pt.X : h.HoleCenter < pt.X)
                                .OrderBy(h => h.HoleCenter * (isStart ? 1 : -1)).FirstOrDefault();

                    double offset = isStart ? touchbanjing : -touchbanjing;
                    x = (p != null && Math.Abs(p.HoleCenter - touch.BFCenter) * Drawing.Scale <= 168)
                        ? (p.Location?.X ?? touch.JieChuPoint?.X ?? 0) + offset
                        : (touch.JieChuPoint?.X ?? 0) + offset;

                    var hole = CreateHoleSafe(touch, x, center, isStart);
                    return (pb, hole, x, y);
                }
                else if(winner.DirectionType==BeamDirectionType.Vertical)
                {
                    double center = winner.Center;
                    pb.Position = isStart ? LianjiePosition.Right : LianjiePosition.Left;
                    x = center + (isStart ? banjing : -banjing);

                    var loserCenter = touch.LoserBeam?.Center ?? double.NaN;
                    var p = winner.Holes?.Where(h => h != null && h.FirstCreateFrom != HoleCreateFrom.Lianjie)
                                .Where(h => double.IsNaN(loserCenter) ? false : (pt.Y > loserCenter ? h.HoleCenter > pt.Y : h.HoleCenter < pt.Y))
                                .OrderBy(h => h.HoleCenter * (pt.Y > loserCenter ? 1 : -1)).FirstOrDefault();

                    y = (p != null && Math.Abs(p.HoleCenter - touch.BFCenter) * Drawing.Scale <= 168)
                        ? (p.Location?.Y ?? touch.JieChuPoint?.Y ?? 0) + (pt.Y > loserCenter ? touchbanjing : -touchbanjing)
                        : (touch.JieChuPoint?.Y ?? 0) + (pt.Y > loserCenter ? touchbanjing : -touchbanjing);

                    var hole = CreateHoleSafe(touch, center, y, isStart);
                    return (pb, hole, x, y);
                }
                else
                {
                    return (null, null, 0, 0);
                }
            }
            catch (Exception ex) { Suppressed("穴位置の計算", ex, $"pt=({pt?.X},{pt?.Y}) start={isStart}"); return (null, null, 0, 0); }
        }

        /// <summary>
        /// 针对vpl 修改
        /// </summary>
        /// <param name="pt"></param>
        /// <param name="touch"></param>
        /// <param name="isStart"></param>
        /// <returns></returns>
        private (JwPointBeam pb, JwHole hole, double x, double y) BuildVPLPointBeamAndHoleSafe(JWPoint pt, JwTouch touch, bool isStart)
        {
            try
            {
                double bfsuojin = (JwConstants.BeamWidth / 2 + JwConstants.Gjianju + JwConstants.Gjubian + JwConstants.Kongjing) / Drawing.Scale;
                double vplww = JwConstants.VPLCompentWidth / Drawing.Scale;
                if (pt == null || touch == null) return (null, null, 0, 0);
                double scale = (Drawing.Scale == 0 || double.IsNaN(Drawing.Scale)) ? 1 : Drawing.Scale;
                double banjing = JwConstants.EllipseSpacing / (2 * scale);
                double touchbanjing = JwConstants.PianchaLianjieValue / scale;

                var pb = new JwPointBeam(Drawing, pt, touch, isStart);
                var winner = touch.WinnerBeam; if (winner == null) return (pb, null, 0, 0);
                
                var loser = touch.LoserBeam; if (loser == null) return (pb, null, 0, 0);
                var hole = new JwHole(Drawing);
                double x = 0, y = 0;
                double center = loser.Center;
                double sfcenter = winner.Center;
                if (winner.DirectionType == BeamDirectionType.Horizontal)
                {
                    if (isStart)
                    {
                        pb.Position = LianjiePosition.Right;
                        if (touch.LoserIsStart)
                        {
                            y = sfcenter + bfsuojin;
                            pb.VPLPosition = BeamEndPosition.下右;
                        }
                        else
                        {
                            y = sfcenter - bfsuojin;
                            pb.VPLPosition = BeamEndPosition.上右;
                        }
                    }
                    else
                    {
                        pb.Position = LianjiePosition.Left;
                        if (touch.LoserIsStart)
                        {
                            y = sfcenter + bfsuojin;
                            pb.VPLPosition = BeamEndPosition.下左;
                        }
                        else
                        {
                            y = sfcenter - bfsuojin;
                            pb.VPLPosition = BeamEndPosition.上左;
                        }
                    }
                    x = isStart ? loser.Center + vplww : loser.Center - vplww;
                    //pb.Position = isStart ? LianjiePosition.Right : LianjiePosition.Left;
                    //y = touch.LoserIsStart ? sfcenter + bfsuojin : sfcenter - bfsuojin;
                    

                    return (pb, hole, x, y);
                }
                else if (winner.DirectionType == BeamDirectionType.Vertical)
                {
                    pb.Position = (pt.Y > center) ? LianjiePosition.Up : LianjiePosition.Down;
                    y = (pt.Y > center) ? loser.Center + vplww : loser.Center - vplww;
                    x = touch.LoserIsStart ? sfcenter + bfsuojin : sfcenter - bfsuojin;
                    if (touch.LoserIsStart)
                    {
                        if (pt.Y > center)
                        {
                            pb.VPLPosition = BeamEndPosition.左上;
                        }
                        else
                        {
                            pb.VPLPosition = BeamEndPosition.左下;
                        }
                    }
                    else
                    {
                        if (pt.Y > center)
                        {
                            pb.VPLPosition = BeamEndPosition.右上;
                        }
                        else
                        {
                            pb.VPLPosition = BeamEndPosition.右下;
                        }
                    }
                        return (pb, hole, x, y);
                }
                else
                {
                    return (null, null, 0, 0);
                }
            }
            catch (Exception ex) { Suppressed("穴位置の計算", ex, $"pt=({pt?.X},{pt?.Y}) start={isStart}"); return (null, null, 0, 0); }
        }


        private JwHole CreateHoleSafe(JwTouch touch, double x, double y, bool isStart)
        {
            try
            {
                if (touch == null) return null;
                var hole = new JwHole(Drawing, x, y) { HoleCenter = (touch.WinnerBeam?.DirectionType == BeamDirectionType.Horizontal) ? x : y };
                JwBeam beam = touch.HasQiege ? (isStart ? touch.QiegeZu?.AJwBeam : touch.QiegeZu?.RJwBeam) : touch.WinnerBeam;
                if (beam == null) return hole;
                hole.Beam = beam;
                if (beam.Holes == null) beam.Holes = new List<JwHole>();
                if (!beam.Holes.Contains(hole)) beam.Holes.Add(hole);
                return hole;
            }
            catch (Exception ex) { Suppressed("穴の生成", ex, $"({x},{y}) start={isStart}"); return null; }
        }



    }
}