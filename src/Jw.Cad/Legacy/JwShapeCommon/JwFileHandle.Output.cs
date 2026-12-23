using JwCore;
using JwShapeCommon.Model;

namespace JwShapeCommon
{
    /// <summary>
    /// 解析结果的输出：画布（JwCanvas）与数据库实体。
    /// </summary>
    public partial class JwFileHandle
    {
        #region 画布

        public JWPoint? TopLeft { get; set; }

        public JWPoint? TopRight { get; set; }

        public JWPoint? BottomLeft { get; set; }

        public JWPoint? BottomRight { get; set; }

        public double? Width { get; set; }

        public double? Height { get; set; }

        public bool HasCanvas { get; set; }

        public JwCanvas? jwCanvas { get; set; }

        /// <summary>
        /// 生成画布：范围取已识别的所有点的外接矩形；没有任何点时用 ±500 的虚拟范围（HasCanvas = false）。
        /// </summary>
        public JwCanvas CreateCanvas()
        {
            HasCanvas = JwAllPoints.Count > 0;
            double minX = -500, maxX = 500, minY = -500, maxY = 500;
            if (HasCanvas)
            {
                minX = JwAllPoints.Min(t => t.X);
                maxX = JwAllPoints.Max(t => t.X);
                minY = JwAllPoints.Min(t => t.Y);
                maxY = JwAllPoints.Max(t => t.Y);
            }

            TopLeft = new JWPoint(minX, maxY);
            TopRight = new JWPoint(maxX, maxY);
            BottomLeft = new JWPoint(minX, minY);
            BottomRight = new JWPoint(maxX, minY);
            Width = TopRight.X - TopLeft.X;
            Height = TopLeft.Y - BottomLeft.Y;

            jwCanvas = new JwCanvas(Drawing, TopLeft, TopRight, BottomLeft, BottomRight, Beams, JwAllPoints, Width, Height, Pillars, ParentQieGeBeam);
            if (HasCanvas)
            {
                jwCanvas.LinkParts = AllLinkPart;
                jwCanvas.LianjieSingles = LianjieSingles;
                jwCanvas.JwDownPillarDatas = DownPillarMarks;
                jwCanvas.Directeds = Directeds;
                jwCanvas.FloorName = _floorName;
            }
            return jwCanvas;
        }

        #endregion

        #region 数据库实体

        public JwProjectSubData? _subData { get; set; }

        public List<JwBeamData> _beamdatas = new List<JwBeamData>();

        public List<JwHoleData> _holeDatas = new List<JwHoleData>();

        public List<JwBeamVerticalData> _jwbvdatas = new List<JwBeamVerticalData>();

        public List<JwPillarData> _beampillarDatas = new List<JwPillarData>();

        public List<JwLinkPartData> _linkPartDatas = new List<JwLinkPartData>();

        public List<JwLianjieData> _lianjieDatas = new List<JwLianjieData>();

        public List<JwDownPillarData> _downPillarDatas = new List<JwDownPillarData>();

        public List<JwCutting> _cuttingDatas = new List<JwCutting>();

        public List<JwAddedHoleMarkData> _addMarkDatas = new List<JwAddedHoleMarkData>();

        /// <summary>
        /// 生成数据库实体（须在 CreateCanvas 之后调用：楼层的位置与尺寸取自画布范围）。
        /// 被切断的父梁不保存。下階柱、切断、追加穴的数据也一并保存，以便重新绘制到 jw。
        /// </summary>
        public void CreateData()
        {
            _subData = new JwProjectSubData
            {
                JwProjectMainDataId = _projectMaindata!.Id,
                FloorName = _floorName,
                BCount = BBCount,
                BGCount = BGCount,
                PillarCount = PillarCount,
                KPillarCount = KPillarCount,
                SinglePillarCount = SinglePillarCount,
                Biaochi = _scale.ToString(),
                BeamCount = Beams.Count,
                HorizontalBeamsCount = HorizontalBeams.Count,
                VerticalBeamsCount = VerticalBeams.Count,
                Location = TopLeft!.ToPoint(),
                Width = Width!.Value,
                Height = Height!.Value,
                Scale = _scale,
                KPillarType = Drawing.Settings.Ktype,
                LianjieCompentType = Drawing.Settings.LjCompentType,
                MinimalStrategy = Drawing.Settings.MinimalStrategy
            };
            if (MarkBeam.HasValue)
            {
                _subData.MarkBeam = MarkBeam;
            }
            string subId = _subData.Id;

            foreach (var beam in Beams.Where(b => !b.IsParentBeam))
            {
                var beamData = beam.ToDbData();
                beamData.JwProjectSubDataId = subId;
                beamData.FloorName = _floorName;
                beamData.BeamSignature = beam.GetBeamSignature();

                foreach (var hole in beam.Holes)
                {
                    var holeData = hole.ToData();
                    holeData.JwBeamDataId = beamData.Id;
                    _holeDatas.Add(holeData);
                }
                foreach (var loser in beam.Baifangs ?? Enumerable.Empty<JwBeamVertical>())
                {
                    var verticalData = loser.ToData();
                    verticalData.JwBeamDataId = beamData.Id;
                    _jwbvdatas.Add(verticalData);
                }
                _beamdatas.Add(beamData);
            }

            foreach (var pillar in Pillars ?? Enumerable.Empty<JwPillar>())
            {
                var data = pillar.ToPillarData();
                data.JwProjectSubDataId = subId;
                _beampillarDatas.Add(data);
            }

            foreach (var part in AllLinkPart)
            {
                var data = part.ToData();
                data.JwProjectSubDataId = subId;
                if (string.IsNullOrEmpty(part.BeamId))
                {
                    data.BeamId = string.Empty;
                }
                data.Scale = _scale;
                _linkPartDatas.Add(data);
            }

            foreach (var lianjie in LianjieSingles)
            {
                var data = lianjie.ToDbData();
                data.JwProjectSubDataId = subId;
                data.ProjectSubName = _subData.FloorName;
                _lianjieDatas.Add(data);
            }

            foreach (var mark in DownPillarMarks)
            {
                var data = mark.ToData();
                data.JwProjectSubDataId = subId;
                _downPillarDatas.Add(data);
            }

            foreach (var cutting in Directeds)
            {
                var data = cutting.ToData();
                if (data != null)
                {
                    data.JwProjectSubDataId = subId;
                    _cuttingDatas.Add(data);
                }
            }

            foreach (var mark in AddMarks)
            {
                var data = mark.ToData();
                data.JwProjectSubDataId = subId;
                _addMarkDatas.Add(data);
            }
        }

        /// <summary>删除指定形状（画面上选中删除）</summary>
        public void DeleteSquare(ControlSelectedSquareArgs e)
        {
            if (e == null || string.IsNullOrEmpty(e.Id)) return;
            switch (e.DrawShapeType)
            {
                case DrawShapeType.Pillar:
                    Pillars?.RemoveAll(t => t.Id == e.Id);
                    break;
                case DrawShapeType.Beam:
                    _beamdatas.RemoveAll(t => t.Id == e.Id);
                    break;
                case DrawShapeType.LinkPart:
                    _linkPartDatas.RemoveAll(t => t.Id == e.Id);
                    break;
            }
        }

        #endregion
    }
}
