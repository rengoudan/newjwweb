using JwCore;
using JwwHelper;

namespace JwShapeCommon
{
    /// <summary>
    /// 图元分类：读取到的 jww 图元按「颜色 = 用途」的业务约定分配到各识别步骤。
    ///   梁色的线        → 梁（矩形）
    ///   BR 色的线       → 下階柱标记（×）
    ///   连结色的线      → 连结（成对的交叉线）
    ///   追加穴色的线    → 追加穴标记（×）
    ///   柱色的线/solid  → 柱（按「柱的绘制方式」二选一）
    ///   切断色的 solid  → 切断标记（三角形）
    ///   梁符号文字色    → 柱符号文字
    /// 块（ブロック）定义中的柱 solid、切断 solid/线另按块编号收集，供引用该块的位置使用。
    /// </summary>
    public partial class JwFileHandle
    {
        #region 原始图元

        public List<JwwSen> SenLst = new List<JwwSen>();

        public List<JwwSolid> SolidLst = new List<JwwSolid>();

        public List<JwwMoji> MojiLst = new List<JwwMoji>();

        /// <summary>图纸上的块引用</summary>
        public List<JwwBlock> JWWBlockLst = new List<JwwBlock>();

        #endregion

        #region 按用途筛选后的图元

        private List<JwwSen> _beamSens = new List<JwwSen>();
        private List<JwwSen> _downPillarSens = new List<JwwSen>();
        private List<JwwSen> _lianjieSens = new List<JwwSen>();
        private List<JwwSen> _addedHoleSens = new List<JwwSen>();
        private List<JwwSen> _pillarSens = new List<JwwSen>();
        private List<JwwSolid> _pillarSolids = new List<JwwSolid>();
        private List<JwwSolid> _cuttingSolids = new List<JwwSolid>();
        private List<JwwMoji> _tagMojis = new List<JwwMoji>();

        /// <summary>
        /// 柱与切断使用同一颜色（此时切断三角形混在柱 solid 里，由柱识别后剩下的三角形充当切断标记）。
        /// 只在图纸含 solid 时判定，否则为 false。
        /// </summary>
        private bool _pillarAndCuttingSameColor;

        /// <summary>块编号 → 块定义内的柱 solid（嵌套块会共用被引用块的同一个 List 实例）</summary>
        private readonly Dictionary<int, List<JwwSolid>> _blockPillarSolids = new Dictionary<int, List<JwwSolid>>();

        /// <summary>块编号 → 块定义内的切断三角形 solid</summary>
        private readonly Dictionary<int, List<JwwSolid>> _blockCuttingSolids = new Dictionary<int, List<JwwSolid>>();

        /// <summary>块编号 → 块定义内的切断线</summary>
        private readonly Dictionary<int, List<JwwSen>> _blockCuttingSens = new Dictionary<int, List<JwwSen>>();

        private int _currentBlockNumber = -1;

        #endregion

        private void ClassifyEntities(JwwReader reader)
        {
            foreach (var definition in reader.DataListList)
            {
                _blockPillarSolids.Add(definition.m_nNumber, new List<JwwSolid>());
                _currentBlockNumber = definition.m_nNumber;
                definition.EnumerateDataList(CollectBlockEntity);
            }

            foreach (var data in reader.DataList)
            {
                switch (data)
                {
                    case JwwSen sen: SenLst.Add(sen); break;
                    case JwwSolid solid: SolidLst.Add(solid); break;
                    case JwwMoji moji: MojiLst.Add(moji); break;
                    case JwwBlock block: JWWBlockLst.Add(block); break;
                }
            }

            if (SenLst.Count > 0)
            {
                _beamSens = SensOfColor(Drawing.Settings.BeamParseColor.ColorNumber);
                _downPillarSens = SensOfColor(Drawing.Settings.BRParseColore);
                _lianjieSens = SensOfColor(Drawing.Settings.LianjieParseColor.ColorNumber);    // 2025年5月20日
                _addedHoleSens = SensOfColor(Drawing.Settings.EWaiKongColor.ColorNumber);      // 2026年4月25日
                if (Drawing.Settings.PillarDrawingMethod == PillarDrawingMethod.Line)          // 2026年3月7日
                {
                    _pillarSens = SensOfColor(Drawing.Settings.BeamPillarParseColor.ColorNumber);
                }
            }

            if (SolidLst.Count > 0)
            {
                _pillarAndCuttingSameColor = Drawing.Settings.BeamPillarParseColor.ColorNumber == Drawing.Settings.BeamSplitParseColor.ColorNumber;
                _pillarSolids = Drawing.Settings.BeamPillarParseColor != null
                    ? SolidLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamPillarParseColor.ColorNumber).ToList()
                    : SolidLst;
                _cuttingSolids = Drawing.Settings.BeamSplitParseColor != null
                    ? SolidLst.Where(t => t.m_nPenColor == Drawing.Settings.BeamSplitParseColor.ColorNumber).ToList()
                    : SolidLst;
            }

            if (MojiLst.Count > 0)
            {
                _tagMojis = SelectPillarLabelMojis(MojiLst); // 2026年11月29日 按文字内容（C1、C3-280 等）识别，不再依赖颜色
            }
        }

        private List<JwwSen> SensOfColor(int color) => SenLst.Where(t => t.m_nPenColor == color).ToList();

        /// <summary>
        /// 枚举块定义内图元的回调（返回 true 继续枚举）。
        /// </summary>
        private bool CollectBlockEntity(JwwData data)
        {
            if (_currentBlockNumber == -1) return false;

            int pillarColor = Drawing.Settings.BeamPillarParseColor.ColorNumber;
            int cuttingColor = Drawing.Settings.BeamSplitParseColor.ColorNumber;
            switch (data)
            {
                case JwwBlock nested:
                    // 嵌套块：当前块直接共用被引用块的柱 solid 列表（同一实例，之后向任一方追加，两者都可见）
                    if (_blockPillarSolids.TryGetValue(nested.m_nNumber, out var shared))
                    {
                        _blockPillarSolids[_currentBlockNumber] = shared;
                    }
                    break;
                case JwwSolid solid:
                    // 柱与切断同色时，同一个 solid 两边都收
                    if (solid.m_nPenColor == pillarColor) GetOrAdd(_blockPillarSolids, _currentBlockNumber).Add(solid);
                    if (solid.m_nPenColor == cuttingColor) GetOrAdd(_blockCuttingSolids, _currentBlockNumber).Add(solid);
                    break;
                case JwwSen sen:
                    if (sen.m_nPenColor == cuttingColor) GetOrAdd(_blockCuttingSens, _currentBlockNumber).Add(sen);
                    break;
            }
            return true;
        }

        private static List<T> GetOrAdd<T>(Dictionary<int, List<T>> map, int key)
        {
            if (!map.TryGetValue(key, out var list))
            {
                map[key] = list = new List<T>();
            }
            return list;
        }
    }
}
