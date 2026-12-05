using JwShapeCommon.Compat; // 旧版 using Sunny.UI 带来的 First()/Last() 语义，见 SunnyCollectionsCompat
using JwCore;
using JwShapeCommon.Model;
using JwwHelper;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace JwShapeCommon
{

    /// <summary>
    /// BEAM 确定矩形 上边 下边 左边 右边
    /// </summary>
    public class JwBeam: JwSquareBase, IDrawToJww
    {
        /// <summary>
        /// 梁的方向
        /// </summary>
        //public string Id { get; set; }

        private List<JWPoint> points;

        public List<JwLinkPart> LinkParts { get; set; }

        public List<JwPillar> BeamPillars { get; set; }

        public List<JwBlock> ZhuBlocks { get; set; }

        public virtual string BeamCode { get; set; }

        /// <summary>
        /// 2026年4月17日 初始beamcode 由端 及900/910 单一逻辑生成
        /// </summary>
        public string InitialBeamCode { get; set; }

        public bool HasQiegeStart { get; set; }

        /// <summary>
        /// topleft
        /// </summary>
        public JWPoint? StartXinPoint { get; set; }

        public KongzuType StartTelosType { get; set; }

        public KongzuType EndTelosType { get; set; }

        public bool HasStartSide { get; set; }

        public bool HasEndSide { get; set; }

        public JwBeamSide? StartSide { get; set; }

        public JwBeamSide? EndSide { get; set; }


        public bool HasQiegeEnd { get; set; }

        /// <summary>
        ///  水平 为 topright 垂直为 bottomleft
        /// </summary>
        public JWPoint? EndXinPoint { get; set; }

        /// <summary>
        /// 中心起点值 水平的话 为X 垂直的 为Y  
        /// </summary>
        public double StartCenter { get; set; }

        /// <summary>
        /// 中心终点
        /// </summary>
        public double EndCenter { get; set; }

        /// <summary>
        /// 每个beam都有的中线的值 ，水平的为Y 垂直的为X
        /// beam 初始是可以判定宽度的  两个方面梁的固定宽度  和center一致暂时不需要
        /// </summary>
        public double CenterLine { get; set; }

        public double Length { get; set; }

        public double XXLength { get; set; }

        public string GongQu { get; set; } = "";

        public JwBeam ParentBeam { get; set; }



        public JwBeam(JwDrawing drawing) : base(drawing)
        {
            Id = Guid.NewGuid().ToString();
            LinkParts = new List<JwLinkPart>();
            BeamPillars = new List<JwPillar>();
            ZhuBlocks = new List<JwBlock>();
        }

        /// <summary>
        /// 由识别出的mian 生成beam梁
        /// </summary>
        /// <param name="mian"></param>
        public JwBeam(JwDrawing drawing, JWMian mian) : base(drawing)
        {
            Id=Guid.NewGuid().ToString();
            LinkParts = new List<JwLinkPart>();
            BeamPillars = new List<JwPillar>();
            ZhuBlocks = new List<JwBlock>();
            parseBymian(mian);
            desginScale();
        }

        public JwBeam(JwDrawing drawing, JWMian mian,bool isjiaodian) : base(drawing)
        {
            Id = Guid.NewGuid().ToString();
            LinkParts = new List<JwLinkPart>();
            BeamPillars = new List<JwPillar>();
            ZhuBlocks = new List<JwBlock>();
            StartTelosType = KongzuType.B;
            EndTelosType = KongzuType.B;
            //if (mian.IsJiaoduPiancha)
            //{
            //    createBeamBaseData(mian);
            //}
            //else
            //{
            //    parseBymian(mian, isjiaodian);
            //}
            createBeamBaseData(mian);
            desginScale();
        }

        public JwBeam(JwBeam parenbeam,JWPoint start,JWPoint end) : base(parenbeam.Drawing)
        {
            Id= Guid.NewGuid().ToString();
            parenbeam.IsParentBeam = true;
            if (parenbeam.DirectionType == BeamDirectionType.Horizontal)
            {
                TopLeft = start;
                TopRight = end;
                BottomLeft =new JWPoint(start.X, parenbeam.BottomLeft.Y);
                BottomRight = new JWPoint(end.X, BottomLeft.Y);
            }
            else
            {
                TopLeft = start;
                BottomLeft = end;
                TopRight = new JWPoint(parenbeam.TopRight.X, start.Y);
                BottomRight = new JWPoint(parenbeam.TopRight.X, end.Y);
            }
            IsQiegeBeam = true;
            LinkParts = new List<JwLinkPart>();
            BeamPillars = new List<JwPillar>();
            ZhuBlocks=new List<JwBlock>();
            JisuanWidthHeight();
        }


        /// <summary>
        /// 链接间隙为6
        /// </summary>
        /// <param name="parenbeam"></param>
        /// <param name="start"></param>
        /// <param name="end"></param>
        /// <param name="qiegestart">头是否为 切割  标记J端位置</param>
        /// <param name="qiegeen">end 是否为J端</param>
        public JwBeam(JwBeam parenbeam, JWPoint start, JWPoint end,bool qiegestart,bool qiegeend) : base(parenbeam.Drawing)
        {
            double wc = 30 / Drawing.Scale;
            Id = Guid.NewGuid().ToString();
            parenbeam.IsParentBeam = true;
            List<JWPoint> qglst = new List<JWPoint>();

            bool isdengyustart = false;
            bool isdengyuend = false;
            List<JwHole> yhs;
            if (parenbeam.DirectionType == BeamDirectionType.Horizontal)
            {
                yhs = parenbeam.Holes.Where(t => t.Location.X > (start.X+wc) && t.Location.X < (end.X-wc) && !t.IsStart && !t.IsEnd).ToList();

                this.Holes.AddRange(yhs);
                if (qiegestart)
                {
                    isdengyuend=true;
                    TopLeft = new JWPoint(start.X+3/Drawing.Scale,start.Y);
                    
                    BottomLeft = new JWPoint(TopLeft.X, parenbeam.BottomLeft.Y);
                    
                    qglst.Add(new JWPoint(start.X, parenbeam.CenterPoint.Y));
                    StartTelosType = KongzuType.J;
                    HasStartSide = true;
                    StartXinPoint = new JWPoint(start.X, parenbeam.Center);
                    JWPoint kongzucenter = new JWPoint(start.X + JwConstants.Kongjing / (2*Drawing.Scale), parenbeam.CenterPoint.Y);
                    //this.AddAnyHole(kongzucenter, HoleCreateFrom.FengeJ,StartXinPoint,true,false);
                    this.AddAnyHole(kongzucenter, start.X, true, false);
                    this.HasQiegeStart = true;
                    this.StartSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    StartCenter = start.X;//中心点为切割点
                }
                else
                {
                    TopLeft = start;
                    BottomLeft = new JWPoint(TopLeft.X, parenbeam.BottomLeft.Y);
                    HasStartSide = true;
                    StartTelosType = parenbeam.StartTelosType;
                    if (parenbeam.StartTelosType == KongzuType.G)
                    {
                        this.HasBFG = true;
                    }
                    StartCenter = parenbeam.StartCenter;//和父保持一致
                    var z = parenbeam.Holes.Find(t => t.IsStart);
                    var nfsh = Holes.Find(t => t.IsStart);
                    if (z != null && nfsh == null)
                    {
                        Holes.Add(z);
                    }
                    //hol
                }
                if(qiegeend)
                {
                    isdengyuend = true;
                    TopRight = new JWPoint(end.X - 3d / Drawing.Scale, end.Y);
                    BottomRight = new JWPoint(TopRight.X, BottomLeft.Y);
                    qglst.Add(new JWPoint(end.X, parenbeam.CenterPoint.Y));
                    EndTelosType = KongzuType.J;
                    HasEndSide = true;
                    EndXinPoint = new JWPoint( parenbeam.CenterPoint.X,end.Y);
                    JWPoint kongzucenter = new JWPoint(end.X - JwConstants.Kongjing / (2 * Drawing.Scale), parenbeam.Center);
                    this.AddAnyHole(kongzucenter, end.X, false, true);
                    //this.AddAnyHole(kongzucenter, HoleCreateFrom.FengeJ,EndXinPoint,false,true);
                    this.HasQiegeEnd = true;
                    this.EndSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    EndCenter = end.X;//中心点及为切割点

                }
                else
                {
                    TopRight = end;
                    BottomRight = new JWPoint(TopRight.X, BottomLeft.Y);
                    HasEndSide = true;
                    EndTelosType = parenbeam.EndTelosType;
                    if (parenbeam.EndTelosType == KongzuType.G)
                    {
                        this.HasBFG = true;
                    }
                    EndCenter = parenbeam.EndCenter;//和父保持一致
                    var lasth = parenbeam.Holes.Find(t => t.IsEnd);
                    var nfsh = Holes.Find(t => t.IsEnd);

                    if (lasth != null && nfsh == null)
                    {
                        Holes.Add(lasth);
                    }
                }

                

            }
            else
            {
                yhs = parenbeam.Holes.Where(t => t.Location.Y > (start.Y+wc) && t.Location.Y < (end.Y-wc) && !t.IsStart && !t.IsEnd).ToList();

                this.Holes.AddRange(yhs);
                //var hls = parenbeam.Holes.Where(t => t.Location.Y >= start.Y && t.Location.Y <= end.Y).ToList();
                //this.Holes.AddRange(hls);
                if (qiegeend)
                {
                    TopLeft = new JWPoint(end.X, end.Y - 3 / Drawing.Scale);
                    TopRight = new JWPoint(parenbeam.TopRight.X, TopLeft.Y);
                    qglst.Add(new JWPoint(parenbeam.CenterPoint.X, end.Y));
                    EndTelosType = KongzuType.J;
                    EndXinPoint = new JWPoint(parenbeam.Center, end.Y);
                    JWPoint kongzucenter = new JWPoint(parenbeam.Center, end.Y - JwConstants.Kongjing / (2 * Drawing.Scale));

                    this.AddAnyHole(kongzucenter, end.Y, false,true);
                    this.HasEndSide = true;
                    this.EndSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    EndCenter = end.Y;//终点为切割点
                }
                else
                {
                    TopLeft = end;
                    TopRight = new JWPoint(parenbeam.TopRight.X, TopLeft.Y);
                    HasEndSide= true; 
                    EndTelosType = parenbeam.EndTelosType;
                    EndCenter = parenbeam.EndCenter;
                    var lasth = parenbeam.Holes.Find(t => t.IsEnd);
                    var nfsh=Holes.Find(t=>t.IsEnd);

                    if (lasth != null&& nfsh==null)
                    {
                        Holes.Add(lasth);
                    }
                }
                if (qiegestart)
                {

                    BottomLeft = new JWPoint(start.X, start.Y + 3 / Drawing.Scale);
                    BottomRight = new JWPoint(TopRight.X, BottomLeft.Y);
                    qglst.Add(new JWPoint(parenbeam.CenterPoint.X, start.Y));
                    StartTelosType = KongzuType.J;
                    StartXinPoint = new JWPoint(parenbeam.CenterPoint.X, start.Y);
                    JWPoint kongzucenter = new JWPoint(parenbeam.CenterPoint.X, start.Y + JwConstants.Kongjing / (2 * Drawing.Scale));
                    //this.AddAnyHole(kongzucenter, HoleCreateFrom.FengeJ,StartXinPoint,true,false);
                    this.AddAnyHole(kongzucenter, start.Y, true, false);
                    this.HasStartSide = true;
                    this.StartSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    StartCenter = start.Y;
                }
                else
                {
                    BottomLeft = start;
                    BottomRight = new JWPoint(parenbeam.TopRight.X, start.Y);
                    HasEndSide= true;
                    StartTelosType = parenbeam.StartTelosType;
                    StartCenter = parenbeam.StartCenter;
                    var z = parenbeam.Holes.Find(t => t.IsStart);
                    var nfsh = Holes.Find(t => t.IsStart);
                    if (z != null&&nfsh==null)
                    {
                        Holes.Add(z);
                    }
                }
                //TopLeft = start;
                //BottomLeft = end;
                //TopRight = new JWPoint(parenbeam.TopRight.X, start.Y);
                //BottomRight = new JWPoint(parenbeam.TopRight.X, end.Y);
                //if (qiegestart)
                //{
                //    TopLeft = new JWPoint(start.X,start.Y-3/Drawing.Scale);
                //    TopRight = new JWPoint(parenbeam.TopRight.X, TopLeft.Y);
                //    qglst.Add(new JWPoint(parenbeam.CenterPoint.X, start.Y));
                //    StartTelosType = KongzuType.J;
                //    StartXinPoint = new JWPoint(parenbeam.CenterPoint.X, start.Y);
                //    JWPoint kongzucenter = new JWPoint(parenbeam.CenterPoint.X, start.Y - JwConstants.Kongjing / 2);

                //    JwKongZu sside = new JwKongZu
                //    {
                //        KongNum = 2,
                //        SuoShuMian = KongzuSuoshuMian.All,
                //        Position = kongzucenter,
                //        BeamId = Id,
                //        Sourec = KongzuSuoshuMian.Center
                //    };
                //    this.AddHole(sside);
                //    this.HasStartSide = true;
                //    this.StartSide = new JwBeamSide
                //    {
                //        KongZu = sside,
                //        SideType = KongzuType.J
                //    };
                //}
                //else
                //{
                //    TopLeft = start;
                //    TopRight = new JWPoint(parenbeam.TopRight.X, TopLeft.Y);
                //    StartTelosType = KongzuType.B;
                //}
                //if (qiegeend)
                //{

                //    BottomLeft = new JWPoint(end.X, end.Y + 3 / Drawing.Scale);
                //    BottomRight = new JWPoint(TopRight.X, BottomLeft.Y);
                //    qglst.Add(new JWPoint(parenbeam.CenterPoint.X, end.Y));
                //    EndTelosType= KongzuType.J;
                //    EndXinPoint = new JWPoint(parenbeam.CenterPoint.X, end.Y);
                //    JWPoint kongzucenter = new JWPoint(parenbeam.CenterPoint.X, start.Y + JwConstants.Kongjing / 2);

                //    JwKongZu sside = new JwKongZu
                //    {
                //        KongNum = 2,
                //        SuoShuMian = KongzuSuoshuMian.All,
                //        Position = kongzucenter,
                //        BeamId = Id,
                //        Sourec = KongzuSuoshuMian.Center
                //    };
                //    this.AddHole(sside);
                //    this.HasEndSide = true;
                //    this.EndSide = new JwBeamSide
                //    {
                //        KongZu = sside,
                //        SideType = KongzuType.J
                //    };
                //}
                //else
                //{
                //    BottomLeft = end;
                //    BottomRight=new JWPoint(parenbeam.TopRight.X,end.Y);
                //    EndTelosType = KongzuType.B;
                //}
            }
            IsQiegeBeam = true;
            LinkParts = new List<JwLinkPart>();
            BeamPillars = new List<JwPillar>();
            ZhuBlocks = new List<JwBlock>();
            JisuanWidthHeight();
            foreach(var lk in parenbeam.LinkParts)
            {
                if (this.Contains(lk.BjCenterPoint))
                {
                    this.LinkParts.Add(lk);
                }
            }
            JwLinkPart jbb = new JwLinkPart();
            jbb.Directed = TaggDirect.Up;
            jbb.GouJianType = GouJianType.BG;
            jbb.BujianName = "BG";
            var bflst=parenbeam.Baifangs.Where(t=>t.Center>=start.X&&t.Center<=end.X).ToList();
            this.Baifangs.AddRange(bflst);
            //jbb.BjCenterPoint = new JWPoint
            //{
            //    X=end.X+
            //}
            //{
            //    X = ,
            //    Y = Math.Round(l.Center, 2)
            //};
            //jbb.ParentBeam = l;
            //jbb.BeamId = l.Id;
            //jbb.BBeam = c;
            //var existbb = l.LinkParts.Where(t => t.BjCenterPoint == jbb.BjCenterPoint && t.Directed == TaggDirect.Up).ToList();

        }


        /// <summary>
        /// 2026年10月23日 
        /// 第一遍 qiegestart fasle qiegeend 为true
        /// 如果qiegeend为fasle
        /// </summary>
        /// <param name="parenbeam"></param>
        /// <param name="start"></param>
        /// <param name="end"></param>
        /// <param name="qiegestart"></param>
        /// <param name="qiegeend"></param>
        public JwBeam(JwBeam parenbeam,double start,double end,bool qiegestart,bool qiegeend) : base(parenbeam.Drawing)
        {
            Id = Guid.NewGuid().ToString();
            parenbeam.IsParentBeam = true;
            double wc = 30 / Drawing.Scale;
            List<JWPoint> qglst = new List<JWPoint>();
            bool isdengyustart = false;
            bool isdengyuend = false;
            List<JwHole> yhs;
            if (parenbeam.DirectionType == BeamDirectionType.Horizontal)
            {
                yhs = parenbeam.Holes.Where(t => t.Location.X > (start + wc) && t.Location.X < (end - wc) && !t.IsStart && !t.IsEnd).ToList();

                this.Holes.AddRange(yhs);
                double topy = parenbeam.TopLeft.Y;
                double bottomy = parenbeam.BottomLeft.Y;
                if (qiegestart)
                {
                    isdengyuend = true;
                    var left=start+3d/ Drawing.Scale;
                    TopLeft = new JWPoint(left, topy);

                    BottomLeft = new JWPoint(left, bottomy);

                    qglst.Add(new JWPoint(start, parenbeam.CenterPoint.Y));
                    StartTelosType = KongzuType.J;
                    HasStartSide = true;
                    StartXinPoint = new JWPoint(start, parenbeam.Center);
                    JWPoint kongzucenter = new JWPoint(start + JwConstants.Kongjing / (2 * Drawing.Scale), parenbeam.CenterPoint.Y);
                    //this.AddAnyHole(kongzucenter, HoleCreateFrom.FengeJ,StartXinPoint,true,false);
                    this.AddAnyHole(kongzucenter, start, true, false);
                    this.HasQiegeStart = true;
                    this.StartSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    StartCenter = start;//中心点为切割点 水平为 x
                }
                else
                {
                    TopLeft = new JWPoint(start,topy);
                    BottomLeft = new JWPoint(start, bottomy);
                    HasStartSide = true;
                    StartTelosType = parenbeam.StartTelosType;
                    if (parenbeam.StartTelosType == KongzuType.G)
                    {
                        this.HasBFG = true;
                    }
                    StartCenter = parenbeam.StartCenter;//和父保持一致
                    var z = parenbeam.Holes.Find(t => t.IsStart);
                    var nfsh = Holes.Find(t => t.IsStart);
                    if (z != null && nfsh == null)
                    {
                        Holes.Add(z);
                    }
                }
                if (qiegeend)
                {
                    isdengyuend = true;
                    var right=end-3d/ Drawing.Scale;
                    TopRight = new JWPoint(right, topy);
                    BottomRight = new JWPoint(right, bottomy);
                    qglst.Add(new JWPoint(end, parenbeam.CenterPoint.Y));
                    EndTelosType = KongzuType.J;
                    HasEndSide = true;
                    EndXinPoint = new JWPoint(end,parenbeam.CenterPoint.Y);
                    JWPoint kongzucenter = new JWPoint(end - JwConstants.Kongjing / (2 * Drawing.Scale), parenbeam.Center);
                    this.AddAnyHole(kongzucenter, end, false, true);
                    //this.AddAnyHole(kongzucenter, HoleCreateFrom.FengeJ,EndXinPoint,false,true);
                    this.HasQiegeEnd = true;
                    this.EndSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    EndCenter = end;//中心点及为切割点
                }
                else
                {
                    TopRight = new JWPoint(end,topy);
                    BottomRight = new JWPoint(end, bottomy);
                    HasEndSide = true;
                    EndTelosType = parenbeam.EndTelosType;
                    if (parenbeam.EndTelosType == KongzuType.G)
                    {
                        this.HasBFG = true;
                    }
                    EndCenter = parenbeam.EndCenter;//和父保持一致
                    var lasth = parenbeam.Holes.Find(t => t.IsEnd);
                    var nfsh = Holes.Find(t => t.IsEnd);

                    if (lasth != null && nfsh == null)
                    {
                        Holes.Add(lasth);
                    }
                }
            }
            else
            {
                yhs = parenbeam.Holes.Where(t => t.Location.Y > (start + wc) && t.Location.Y < (end - wc) && !t.IsStart && !t.IsEnd).ToList();

                this.Holes.AddRange(yhs);
                var leftx=parenbeam.TopLeft.X;
                var rightx=parenbeam.TopRight.X;
                if (qiegestart)
                {
                    var bottomy=start+3d/ Drawing.Scale;
                    BottomLeft = new JWPoint(leftx,bottomy);
                    BottomRight = new JWPoint(rightx, bottomy);
                    qglst.Add(new JWPoint(parenbeam.CenterPoint.X, start));
                    StartTelosType = KongzuType.J;
                    StartXinPoint = new JWPoint(parenbeam.CenterPoint.X, start);
                    JWPoint kongzucenter = new JWPoint(parenbeam.CenterPoint.X, start + JwConstants.Kongjing / (2 * Drawing.Scale));
                    //this.AddAnyHole(kongzucenter, HoleCreateFrom.FengeJ,StartXinPoint,true,false);
                    this.AddAnyHole(kongzucenter, start, true, false);
                    this.HasStartSide = true;
                    this.StartSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    StartCenter = start;
                }
                else
                {
                    BottomLeft = new JWPoint(leftx,start);
                    BottomRight = new JWPoint(rightx,start);
                    HasEndSide = true;
                    StartTelosType = parenbeam.StartTelosType;
                    if (parenbeam.StartTelosType == KongzuType.G)
                    {
                        this.HasBFG = true;
                    }
                    StartCenter = parenbeam.StartCenter;
                    var z = parenbeam.Holes.Find(t => t.IsStart);
                    var nfsh = Holes.Find(t => t.IsStart);
                    if (z != null && nfsh == null)
                    {
                        Holes.Add(z);
                    }
                }
                if (qiegeend) 
                {
                    var topy=end-3d/ Drawing.Scale;
                    TopLeft = new JWPoint(leftx, topy);
                    TopRight = new JWPoint(rightx,topy);
                    qglst.Add(new JWPoint(parenbeam.CenterPoint.X, end));
                    EndTelosType = KongzuType.J;
                    EndXinPoint = new JWPoint(parenbeam.Center, end);
                    JWPoint kongzucenter = new JWPoint(parenbeam.Center, end - JwConstants.Kongjing / (2 * Drawing.Scale));

                    this.AddAnyHole(kongzucenter, end, false, true);
                    this.HasEndSide = true;
                    this.EndSide = new JwBeamSide
                    {
                        KongZu = this.Holes.Last(),
                        SideType = KongzuType.J
                    };
                    EndCenter = end;//终点为切割点
                }
                else
                {
                    TopLeft = new JWPoint(leftx,end);
                    TopRight = new JWPoint(rightx,end);
                    HasEndSide = true;
                    EndTelosType = parenbeam.EndTelosType;
                    if (parenbeam.EndTelosType == KongzuType.G)
                    {
                        this.HasBFG = true;
                    }
                    EndCenter = parenbeam.EndCenter;
                    var lasth = parenbeam.Holes.Find(t => t.IsEnd);
                    var nfsh = Holes.Find(t => t.IsEnd);

                    if (lasth != null && nfsh == null)
                    {
                        Holes.Add(lasth);
                    }
                }
            }
            IsQiegeBeam = true;
            LinkParts = new List<JwLinkPart>();
            BeamPillars = new List<JwPillar>();
            ZhuBlocks = new List<JwBlock>();
            JisuanWidthHeight();
            foreach (var lk in parenbeam.LinkParts)
            {
                if (this.Contains(lk.BjCenterPoint))
                {
                    this.LinkParts.Add(lk);
                }
            }
            JwLinkPart jbb = new JwLinkPart();
            jbb.Directed = TaggDirect.Up;
            jbb.GouJianType = GouJianType.BG;
            jbb.BujianName = "BG";
            var bflst = parenbeam.Baifangs.Where(t => t.Center >= Math.Round(start,2) && t.Center <= Math.Round(end,2)).ToList();
            this.Baifangs.AddRange(bflst);
            this.ParentBeam = parenbeam;
        }

        private void desginScale()
        {
            var w = Math.Round(this.Width, 2);
            var h=Math.Round(this.Height, 2);
            WidthScale = w * Drawing.Scale;
            HeightScale= h * Drawing.Scale;
        }
        
        /// <summary>
        /// first 水平垂直判断- 生成默认 起始中心属性
        /// 判断接触和切割的时候进行修改 起始中心属性
        /// </summary>
        /// <param name="mian"></param>
        private void parseBymian(JWMian mian)
        {
            points = new List<JWPoint>();
            foreach (var x in mian.Xians)
            {
                points.AddRange(x.GetXianPoints());
            }
            points = points.Distinct(new JwPointComparint()).ToList();

            TopLeft = points.OrderBy(t => t.X).ThenByDescending(t => t.Y).ToList().First();
            TopRight = points.OrderByDescending(t => t.X).ThenByDescending(t => t.Y).ToList().First();
            BottomLeft = points.OrderBy(t => t.X).ThenBy(t => t.Y).ToList().First();
            BottomRight = points.OrderByDescending(t => t.X).ThenBy(t => t.Y).First();
            JisuanWidthHeight();
            //默认起始 梁起 +50 终-50 /除去scale
            if (DirectionType == BeamDirectionType.Horizontal)
            {
                StartCenter = TopLeft.X + (50 / Drawing.Scale);
                EndCenter = TopRight.X - (50 / Drawing.Scale);
            }
            if(DirectionType == BeamDirectionType.Vertical) 
            {
                StartCenter = BottomLeft.Y + (50 / Drawing.Scale);
                EndCenter = TopLeft.Y - (50 / Drawing.Scale);
            }
        }

        /// <summary>
        /// jwmian里的point是经过极角排序后的
        /// 2026年10月23日 在此处 处理默认B端的结束中心点位置
        /// 2026年10月21日 梁符号不对的情况因为在处理垂直的结束中心点 应该减 不应该加
        /// </summary>
        /// <param name="mian"></param>
        /// <param name="frompoints"></param>
        private void parseBymian(JWMian mian,bool frompoints)
        {
            points = new List<JWPoint>();
            points = mian.Points;
            points = points.Distinct(new JwPointComparint()).ToList();

            TopLeft = points[0].Jiangjingdu(Drawing.Precision);
            TopRight=points[1].Jiangjingdu(Drawing.Precision);
            BottomRight=points[2].Jiangjingdu(Drawing.Precision);
            BottomLeft = points[3].Jiangjingdu(Drawing.Precision);
            CenterPoint = new JWPoint();
            CenterPoint.X = points.Average(t => t.X);
            //CenterPoint.X=Math.Round(CenterPoint.X,2);
            CenterPoint.Y = points.Average(t => t.Y);
            Jiaodu = mian.Jiaodu;
            //JisuanWidthHeight();
            if (mian.Jiaodu == 0 || mian.Jiaodu == 180)
            {
                Width = Math.Round(mian.Width * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Height = Math.Round(mian.Height * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                DirectionType = BeamDirectionType.Horizontal;
                TopLeft = points.OrderBy(t => t.X).ThenByDescending(t => t.Y).ToList().First().Jiangjingdu(Drawing.Precision);
                TopRight = points.OrderByDescending(t => t.X).ThenByDescending(t => t.Y).ToList().First().Jiangjingdu(Drawing.Precision);
                BottomLeft = points.OrderBy(t => t.X).ThenBy(t => t.Y).ToList().First().Jiangjingdu(Drawing.Precision);
                BottomRight = points.OrderByDescending(t => t.X).ThenBy(t => t.Y).First().Jiangjingdu(Drawing.Precision);
                StartCenter = Math.Round((TopLeft.X + (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                EndCenter = Math.Round((TopRight.X - (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Center = CenterPoint.Y;
            }
            //默认起始 梁起 +50 终-50 /除去scale
            else if (mian.Jiaodu == -90||mian.Jiaodu==90)
            {
                Height = Math.Round(mian.Width * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Width = Math.Round(mian.Height * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                DirectionType = BeamDirectionType.Vertical;
                TopLeft = points.OrderBy(t => t.X).ThenByDescending(t => t.Y).ToList().First().Jiangjingdu(Drawing.Precision);
                TopRight = points.OrderByDescending(t => t.X).ThenByDescending(t => t.Y).ToList().First().Jiangjingdu(Drawing.Precision);
                BottomLeft = points.OrderBy(t => t.X).ThenBy(t => t.Y).ToList().First().Jiangjingdu(Drawing.Precision);
                BottomRight = points.OrderByDescending(t => t.X).ThenBy(t => t.Y).First().Jiangjingdu(Drawing.Precision);
                StartCenter = Math.Round((BottomLeft.Y + (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                EndCenter = Math.Round((TopLeft.Y - (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Center = CenterPoint.X;
            }
            else
            {
                Width = Math.Round(mian.Width * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Height = Math.Round(mian.Height * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                if (mian.Jiaodu < 0)
                {
                    DirectionType = BeamDirectionType.Youshang;
                }
                else
                {
                    DirectionType = BeamDirectionType.YouXia;
                }
            }
            
        }

        private void createBeamBaseData(JWMian main)
        {
            double w2 = main.Length / 2d;
            double h2 = main.Height / 2d;

            double cx = main.CenterPoint.X;
            double cy = main.CenterPoint.Y;

            // 未旋转前的矩形四点（长边水平）
            JWPoint[] pts =
            {
        new JWPoint(cx - w2, cy - h2), // 左上
        new JWPoint(cx + w2, cy - h2), // 右上
        new JWPoint(cx + w2, cy + h2), // 右下
        new JWPoint(cx - w2, cy + h2)  // 左下
    };

            // 旋转角度
            double rad = main.Jiaodu * (double)Math.PI / 180d;
            double cos = Math.Cos(rad);
            double sin = Math.Sin(rad);
          
            // 绕中心点旋转
            for (int i = 0; i < pts.Length; i++)
            {
                double dx = pts[i].X - cx;
                double dy = pts[i].Y - cy;

                pts[i] = new JWPoint(
                    cx + dx * cos - dy * sin,
                    cy + dx * sin + dy * cos
                );
            }

            // 按 Y 从大到小排序（上 → 下，因为 Y 大在上）
            var sorted = pts.OrderByDescending(p => p.Y).ToList();

            // 上面两个点（Y 最大的两个），再按 X 从小到大（左 → 右）
            var top = sorted.Take(2).OrderBy(p => p.X).ToList();

            // 下面两个点（Y 较小的两个），再按 X 从小到大（左 → 右）
            var bottom = sorted.Skip(2).OrderBy(p => p.X).ToList();  // 左 → 右
            this.TopLeft = top[0].Jiangjingdu(Drawing.Precision);
            this.TopRight = top[1].Jiangjingdu(Drawing.Precision);
            this.BottomLeft = bottom[0].Jiangjingdu(Drawing.Precision);
            this.BottomRight = bottom[1].Jiangjingdu(Drawing.Precision);
            this.CenterPoint = main.CenterPoint.Jiangjingdu(Drawing.Precision);
            this.Jiaodu= main.Jiaodu;
            if (Jiaodu == 0 || Jiaodu == 180)
            {
                Width = Math.Round(main.Width * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Height = Math.Round(main.Height * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                
                DirectionType = BeamDirectionType.Horizontal;
                StartCenter = Math.Round((TopLeft.X + (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                EndCenter = Math.Round((TopRight.X - (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Center = CenterPoint.Y;
            }
            else if(Jiaodu==90)
            {
                //var sorted = pts.OrderByDescending(p => p.Y).ToList();

                //// 上面两个点（Y 最大的两个），再按 X 从小到大（左 → 右）
                //var top = sorted.Take(2).OrderBy(p => p.X).ToList();

                //// 下面两个点（Y 较小的两个），再按 X 从小到大（左 → 右）
                //var bottom = sorted.Skip(2).OrderBy(p => p.X).ToList();  // 左 → 右
                //this.TopLeft = top[0];//.Jiangjingdu(Drawing.Precision);
                //this.TopRight = top[1];//.Jiangjingdu(Drawing.Precision);
                //this.BottomLeft = bottom[0];//.Jiangjingdu(Drawing.Precision);
                //this.BottomRight = bottom[1];//.Jiangjingdu(Drawing.Precision);
                //this.CenterPoint = main.CenterPoint.Jiangjingdu(Drawing.Precision);
                Height = Math.Round(main.Width * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Width = Math.Round(main.Height * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                DirectionType = BeamDirectionType.Vertical;
                StartCenter = Math.Round((BottomLeft.Y + (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                EndCenter = Math.Round((TopLeft.Y - (50 / Drawing.Scale)) * Drawing.Scale, Drawing.Precision - 2) / Drawing.Scale;
                Center = CenterPoint.X;
            }
            //else if(Jiaodu<90)
            //{

            //}
            else
            {
                Width = main.Width;
                Height= main.Height;
                DirectionType = BeamDirectionType.QingXie;
                Length= main.Length;
                Jiaodu= main.Jiaodu;
                //var sorted = main.Points.OrderByDescending(p => p.Y).ToList();

                //// 上面两个点（Y 最大的两个），再按 X 从小到大（左 → 右）
                //var top = sorted.Take(2).OrderBy(p => p.X).ToList();

                //// 下面两个点（Y 较小的两个），再按 X 从小到大（左 → 右）
                //var bottom = sorted.Skip(2).OrderBy(p => p.X).ToList();  // 左 → 右
                //this.TopLeft = top[0];//.Jiangjingdu(Drawing.Precision);
                //this.TopRight = top[1];//.Jiangjingdu(Drawing.Precision);
                //this.BottomLeft = bottom[0];//.Jiangjingdu(Drawing.Precision);
                //this.BottomRight = bottom[1];//.Jiangjingdu(Drawing.Precision);
                //this.CenterPoint = main.CenterPoint.Jiangjingdu(Drawing.Precision);
            }

        }

        public void ChangeStartCenter()
        {
            if(DirectionType==BeamDirectionType.Horizontal)
            {
                TopLeft.X = StartCenter + (55 / Drawing.Scale);
                BottomLeft.X = StartCenter + (55 / Drawing.Scale);
            }
            if (DirectionType == BeamDirectionType.Vertical) {
                BottomLeft.Y = StartCenter + (55 / Drawing.Scale);
                BottomRight.Y = StartCenter + (55 / Drawing.Scale);
            }
            rejisuan();
        }

        public void ChangeEndCenter()
        {
            if (DirectionType == BeamDirectionType.Horizontal)
            {
                TopRight.X = EndCenter - (55 / Drawing.Scale);
                BottomRight.X = EndCenter - (55 / Drawing.Scale);
            }
            if (DirectionType == BeamDirectionType.Vertical)
            {
                TopLeft.Y = EndCenter - (55 / Drawing.Scale);
                TopRight.Y = EndCenter - (55 / Drawing.Scale);
            }
            rejisuan();
        }

        private void rejisuan()
        {
            Width = TopRight.X - TopLeft.X;
            Height = TopLeft.Y - BottomLeft.Y;
        }

        public bool HasQieGe=false;

        public int QieGeCount = 0;

        public List<JWPoint> QieGePoints = new List<JWPoint>();

        /// <summary>
        /// 是否为父beam  只有切割 才为True
        /// </summary>
        public bool IsParentBeam = false;

        /// <summary>
        /// 是否  是切割后的beam
        /// </summary>
        public bool IsQiegeBeam = false;

        /// <summary>
        /// 2026年3月28日 是否有败方G
        /// </summary>
        public bool HasBFG = false;

        /// <summary>
        /// 2026年5月15日 标识 是否需要导出csv
        /// </summary>
        public bool HasCsv = true; 

        /// <summary>
        /// 同上 在选择查看梁的时候 如果上面的属性为true则允许设置此
        /// </summary>
        public BaiFangGTBDistanceType BaiFangGTBDistance = BaiFangGTBDistanceType.A35;

        public List<JwBeamVertical> Baifangs= new List<JwBeamVertical>();

        public List<JwKongZu> Kongzus=new List<JwKongZu>();

        /// <summary>
        /// 测试完了后 替代上面方法
        /// </summary>
        public List<JwHole> Holes=new List<JwHole>();

        public override string ToString()
        {
            //var z = Math.Round(Math.Max(Width, Height), 2) * Drawing.Scale;
            return  string.Format("{0}-length is {1}", BeamCode, Length);
        }

        public JwBeamData ToDbData()
        {
            JwBeamData data = new JwBeamData();
            data.Location = this.TopLeft?.ToPoint();
            data.Scale=Drawing.Scale;
            data.Width = this.Width;
            data.Height = this.Height;
            data.Length = this.Length;//Math.Max(WidthScale, HeightScale);//取长的
            data.DirectionType = this.DirectionType;
            data.BeamCode=this.BeamCode;
            data.HasQieGe=this.HasQieGe;
            data.QieGeCount=this.QieGeCount;
            data.IsParentBeam=this.IsParentBeam;
            data.IsQiegeBeam = this.IsQiegeBeam;
            data.XXLength=this.XXLength;
            data.HasEndSide=this.HasEndSide;
            data.HasStartSide=this.HasStartSide;
            data.StartTelosType=this.StartTelosType;
            data.EndTelosType=this.EndTelosType;
            data.StartCenter=this.StartCenter;
            data.EndCenter=this.EndCenter;
            data.GongQu = this.GongQu;
            data.HasBFG=this.HasBFG;
            data.BaiFangGTBDistance=this.BaiFangGTBDistance;
            data.InitialBeamCode=this.InitialBeamCode;
            data.HasCsv=this.HasCsv;
            data.Jiaodu=this.Jiaodu;
            data.CenterPoint = this.CenterPoint.ToPoint();
            return data;
        }

        /// <summary>
        /// 2025年4月5日
        /// 水平的为X 最左 垂直为Y 最上？下把 最小
        /// 增加方法 重置hole 相对距离
        /// </summary>
        public double AbsolutePD
        {
            get
            {
                return _absolutePd;
            }
            set
            {
                _absolutePd = value;
                if (this.DirectionType == BeamDirectionType.Horizontal || this.DirectionType == BeamDirectionType.Vertical)
                {
                    holeorder();
                    //if (!_hasOrdered)
                    //{
                    //    holeorder();
                    //    _hasOrdered = true;
                    //}
                }
                
            }
        }
        private double _absolutePd;

        public List<JwBeamMarkPoint> jwBeamMarks = new List<JwBeamMarkPoint>();

        public List<JwHoleMachining> JwHoleMachinings = new List<JwHoleMachining>();

        /// <summary>
        /// 用来避免重复对absolutepd 赋值导致的 list重复
        /// </summary>
        private bool _hasOrdered = false;

        /// <summary>
        /// 方法在对absolutepd赋值的时候调用，目前仅在加载渲染显示后调用
        /// 针对连接线 也在赋值过程里对 孔
        /// </summary>
        public void holesorder()
        {
            if (this.DirectionType == BeamDirectionType.Horizontal)
            {
                this.Holes = this.Holes.OrderBy(t => t.Location.X).ToList();
            }
            if (this.DirectionType == BeamDirectionType.Vertical)
            {
                this.Holes = this.Holes.OrderBy(t => t.Location.Y).ToList();
            }
        }


        //beam 增加一个新类 并有相对的data类对应

        //存有 相对开始距离  需要打孔的位置 上下中 或者all

        /// <summary>
        /// 2026年11月21日 最近一次 holeorder 时未找到终点孔（终端类型非 B）。此时终点加工被跳过，需人工确认。
        /// </summary>
        public bool MissingEndHole { get; private set; }

        public void holeorder()
        {
            jwBeamMarks = new List<JwBeamMarkPoint>();
            JwHoleMachinings = new List<JwHoleMachining>();

            Holes = (DirectionType == BeamDirectionType.Horizontal)
                ? Holes.OrderBy(h => h.Location.X).ToList()
                : Holes.OrderBy(h => h.Location.Y).ToList();

            double sb = 0, precb = 0;
            var starthole = Holes.Find(h => h.IsStart);
            var endhole = Holes.Find(h => h.IsEnd);
            var centerholes = Holes.Where(h => !h.IsStart && !h.IsEnd).ToList();

            var es = new JwBeamMarkPoint(this, false, true);
            es.PreBeamStartDistance = Math.Round(es.Coordinate - sb, 2);
            jwBeamMarks.Add(es);

            var endx = new JwBeamMarkPoint(this, true, false, true);

            if (endhole == null && EndTelosType == KongzuType.B)
            {
                endx.Coordinate = es.Coordinate - 50 / Drawing.Scale;
                endx.coordinated();
                double ce = (es.Coordinate - precb) * Drawing.Scale;
                var fh = Holes.Find(h => h.Location.IsEqualsWithError(endx.Point, Drawing.Scale));
                endhole = fh ?? (ce >= 150
                    ? new JwHole(Drawing, true, endx.Point, KongzuType.BC) { KongNum = 4 }
                    : new JwHole(Drawing, true, endx.Point, KongzuType.BP) { KongNum = 2, IsBias = true });
                endx.HasAppend = true;
                endx.AppendHole = endhole;
            }
            else if (endhole != null)
            {
                endx.HasAppend = true;
                endx.AppendHole = endhole;
            }

            var bs = new JwBeamMarkPoint(this, true);
            jwBeamMarks.Add(bs);
            sb = bs.Coordinate;

            var cbs = new JwBeamMarkPoint(this, true, true, false);
            if (StartTelosType == KongzuType.B)
            {
                cbs.Coordinate = sb + 50 / Drawing.Scale;
                cbs.coordinated();
                if (centerholes.Count > 0)
                {
                    double fcc = (DirectionType == BeamDirectionType.Horizontal)
                        ? centerholes[0].Location.X
                        : centerholes[0].Location.Y;
                    double ce = (fcc - sb) * Drawing.Scale;
                    cbs.IsBias = true;
                    starthole = ce >= 150
                        ? new JwHole(Drawing, true, cbs.Point, KongzuType.BC) { KongNum = 4, IsStart = true }
                        : new JwHole(Drawing, true, cbs.Point, KongzuType.BP) { KongNum = 2, IsStart = true, IsBias = true };
                    if (!Holes.Any(h => h.IsStart)) Holes.Add(starthole);
                }
            }
            else
            {
                cbs.Coordinate = StartCenter;
                cbs.coordinated();
            }

            cbs.PreBeamStartDistance = Math.Round(cbs.Coordinate - sb, 2);
            jwBeamMarks.Add(cbs);
            precb = cbs.Coordinate;

            if (starthole != null)
            {
                cbs.HasAppend = true;
                cbs.AppendHole = starthole;
                double firstLoc = (DirectionType == BeamDirectionType.Horizontal)
                    ? starthole.Location.X
                    : starthole.Location.Y;
                addMachining(sb, firstLoc, starthole, true, false);
            }

            foreach (var h in centerholes)
            {
                if (!h.IsMachining) continue;
                double loc = (DirectionType == BeamDirectionType.Horizontal)
                    ? h.Location.X
                    : h.Location.Y;
                var mark = new JwBeamMarkPoint(this, true, false, false)
                {
                    Coordinate = loc,
                    PreCenterDistance = Math.Round(loc - precb, 1),
                    PreBeamStartDistance = Math.Round(loc - sb, 1),
                    AppendHole = h,
                    HasAppend = true
                };
                jwBeamMarks.Add(mark);
                precb = loc;
                if (h.FirstCreateFrom == HoleCreateFrom.Lianjie)
                    addLianjieMachining(sb, loc, h);
                else
                    addMachining(sb, loc, h, false, false);
            }

            if (EndTelosType != KongzuType.B)
            {
                endx.Coordinate = EndCenter;
                endx.coordinated();
                if (endhole != null)
                {
                    endx.HasAppend = true;
                    endx.AppendHole = endhole;
                }
            }

            // 2026年11月21日 与起点侧（if (starthole != null)）对称地做空值保护。
            // 终端类型非 B 且没有终点孔时（如以梁色绘制的小符号被识别成梁），原来在此处 NullReferenceException 使整个解析失败。
            // 现在跳过终点加工并标记，由 JwFileHandle 在解析结束时汇总提示。
            MissingEndHole = endx.AppendHole == null;
            if (endx.AppendHole != null)
            {
                double lastLoc = (DirectionType == BeamDirectionType.Horizontal)
                    ? endx.AppendHole.Location.X
                    : endx.AppendHole.Location.Y;

                addMachining(sb, lastLoc, endx.AppendHole, false, true);
            }

            endx.PreBeamStartDistance = Math.Round(endx.Coordinate - sb, 2);
            endx.PreCenterDistance = Math.Round(endx.Coordinate - precb, 2);
            checkAddMark(endx);

            //XXLength = jwBeamMarks.Sum(m => m.PreCenterDistance);
        }

        private void checkAddMark(JwBeamMarkPoint mark)
        {
            var maxb = this.EndCenter;
            var minb = this.StartCenter;
            if (StartTelosType == KongzuType.B)
            {
                minb = minb - 50 / Drawing.Scale;
            }
            if (EndTelosType == KongzuType.B)
            {
                maxb = maxb + 50 / Drawing.Scale;
            }
            if (mark.Coordinate <= maxb && mark.Coordinate >= minb)
            {
                var z = this.jwBeamMarks.Find(t => Math.Round(t.Coordinate, 2) == Math.Round(mark.Coordinate, 2));
                if (z == null)
                {
                    this.jwBeamMarks.Add(mark);
                }
            }
        }

        /// <summary>
        /// 记录加工点位信息
        /// </summary>
        /// <param name="ks">梁开始坐标 </param>
        /// <param name="location">hole孔组中心点 判断完的xy</param>
        /// <param name="hole">hole</param>
        /// <param name="isbis">是否偏心2</param>
        /// <param name="isstart"></param>
        /// <param name="isend"></param>
        public void addMachining(double ks,double location,JwHole hole,bool isstart=false,bool isend=false)
        {
            if (hole != null)
            {
                var wc = Math.Round((JwConstants.Kongjing / Drawing.Scale) / 2, 2);
                var holerealleft = location - wc;
                var holerealright = location + wc;
                //处理加工点位-存在链接点 仅bottom增加 bottom对应 加工的right 还是left 需要确认 目前认定left
                JwHoleMachining machiningleft = new JwHoleMachining(Drawing)
                {
                    Id = Guid.NewGuid().ToString(),
                    RelativeStartDistance = Math.Round((holerealleft - ks), 2) * Drawing.Scale,
                    RealLocation = holerealleft,
                    HasLeft = hole.HasBottom,
                    HasRight = hole.HasTop,
                    HasTop = hole.HasCenter,
                    HoleCreateFrom = hole.FirstCreateFrom
                };
                //JwHoleMachinings.Add(machiningleft);
                JwHoleMachining machiningright = new JwHoleMachining(Drawing)
                {
                    Id = Guid.NewGuid().ToString(),
                    RelativeStartDistance = Math.Round((holerealright - ks), 2) * Drawing.Scale,
                    RealLocation = holerealright,
                    HasLeft = hole.HasBottom,
                    HasRight = hole.HasTop,
                    HasTop = hole.HasCenter,
                    HoleCreateFrom = hole.FirstCreateFrom
                };
                //JwHoleMachinings.Add(machiningright);
                JwHoleMachining machiningsingle = new JwHoleMachining(Drawing)
                {
                    Id = Guid.NewGuid().ToString(),
                    RelativeStartDistance = Math.Round((location - ks), 2) * Drawing.Scale,
                    RealLocation = location,
                    HasLeft = hole.HasBottom,
                    HasRight = hole.HasTop,
                    HasTop = hole.HasCenter,
                    HoleCreateFrom = hole.FirstCreateFrom
                };


                JwHoleMachining machiningsingletopbottomg = new JwHoleMachining(Drawing)
                {
                    Id = Guid.NewGuid().ToString(),
                    RelativeStartDistance = Math.Round((location - ks), 2) * Drawing.Scale,
                    RealLocation = location,
                    HasLeft = true,
                    HasRight = true,
                    HasTop = false,
                    HoleCreateFrom = hole.FirstCreateFrom
                };

                switch (hole.HoleType)
                {
                    case KongzuType.BC:
                        //4孔
                        reifneedaddm(machiningleft);
                        reifneedaddm(machiningright);
                       
                        break;
                    case KongzuType.BP:
                        if (isstart)
                        {
                            //JwHoleMachinings.Add(machiningleft);
                            reifneedaddm(machiningleft);
                        }

                        if (isend)
                        {
                            reifneedaddm(machiningright);
                        }
                        break;
                    case KongzuType.J:
                        reifneedaddm(machiningsingle);
                        break;
                    case KongzuType.G:
                        machiningsingle.HasLeft = false;
                        machiningsingle.HasRight = false;
                        reifneedaddm(machiningsingle);
                        //2026年3月20日如果是开始 上下增加一组孔 x+offset
                        if (isstart)
                        {
                            if (this.BaiFangGTBDistance == BaiFangGTBDistanceType.A29)
                            {
                                
                                machiningsingletopbottomg.RealLocation = machiningsingle.RealLocation - 6 / Drawing.Scale;
                                machiningsingletopbottomg.RelativeStartDistance = machiningsingle.RelativeStartDistance - 6 ;

                            }
                            else
                            {
                                machiningsingletopbottomg.RealLocation = machiningsingle.RealLocation;
                                machiningsingletopbottomg.RelativeStartDistance = machiningsingle.RelativeStartDistance;
                            }
                            var addgbt = machiningsingletopbottomg.GTopBottomAddHole(true);
                            reifneedaddm(machiningsingletopbottomg);
                            reifneedaddm(addgbt);
                        }
                        //2026年3月20日如果是开始 上下增加一组孔 x-offset
                        if (isend)
                        {
                            if (this.BaiFangGTBDistance == BaiFangGTBDistanceType.A29)
                            {
                                machiningsingletopbottomg.RealLocation = machiningsingle.RealLocation + 6 / Drawing.Scale;
                                machiningsingletopbottomg.RelativeStartDistance = machiningsingle.RelativeStartDistance + 6;

                            }
                            else
                            {
                                machiningsingletopbottomg.RealLocation = machiningsingle.RealLocation;
                                machiningsingletopbottomg.RelativeStartDistance = machiningsingle.RelativeStartDistance;
                            }
                                var addgbt = machiningsingletopbottomg.GTopBottomAddHole(false);
                            reifneedaddm(machiningsingletopbottomg);
                            reifneedaddm(addgbt);
                        }

                        break;
                    case KongzuType.AddedHole:
                        reifneedaddm(machiningsingle);
                        break;
                    default:
                        //JwHoleMachinings.Add(machiningleft);
                        //JwHoleMachinings.Add(machiningright);
                        reifneedaddm(machiningleft);
                        reifneedaddm(machiningright);
                        break;
                }
            }
        }

        private void reifneedaddm(JwHoleMachining jwHoleMachining)
        {
            var maxb = this.EndCenter;
            var minb= this.StartCenter;
            if (StartTelosType == KongzuType.B)
            {
                minb = minb - 50 / Drawing.Scale;
            }
            if (EndTelosType == KongzuType.B)
            {
                maxb = maxb + 50 / Drawing.Scale;
            }

            // 2026年12月6日 手動追加の穴の面を記録（プレビューで色を変える）
            if (jwHoleMachining.HoleCreateFrom == HoleCreateFrom.Manual)
            {
                jwHoleMachining.ManualLeft = jwHoleMachining.HasLeft;
                jwHoleMachining.ManualRight = jwHoleMachining.HasRight;
                jwHoleMachining.ManualTop = jwHoleMachining.HasTop;
            }
            if (jwHoleMachining.RealLocation < maxb && jwHoleMachining.RealLocation > minb)
            {
                var z = JwHoleMachinings.Find(t => Math.Round(t.RealLocation, 2) == Math.Round(jwHoleMachining.RealLocation,2));
                if (z == null)
                {
                    this.JwHoleMachinings.Add(jwHoleMachining);
                }
                else
                {
                    // 合流：面ごとに、既に通常の穴がある面は通常の色のまま（手動の面は「その面に元々穴が無かった」ときだけ）
                    z.ManualLeft = z.ManualLeft || (jwHoleMachining.ManualLeft && !z.HasLeft);
                    z.ManualRight = z.ManualRight || (jwHoleMachining.ManualRight && !z.HasRight);
                    z.ManualTop = z.ManualTop || (jwHoleMachining.ManualTop && !z.HasTop);
                    if (!jwHoleMachining.ManualLeft && jwHoleMachining.HasLeft) z.ManualLeft = false;
                    if (!jwHoleMachining.ManualRight && jwHoleMachining.HasRight) z.ManualRight = false;
                    if (!jwHoleMachining.ManualTop && jwHoleMachining.HasTop) z.ManualTop = false;
                    z.HasLeft = z.HasLeft || jwHoleMachining.HasLeft;
                    z.HasRight = z.HasRight || jwHoleMachining.HasRight;
                    z.HasTop = z.HasTop || jwHoleMachining.HasTop;
                }
            }
            
        }

        /// <summary>
        /// lianjie打孔
        /// </summary>
        /// <param name="ks"></param>
        /// <param name="location"></param>
        /// <param name="hole"></param>
        public void addLianjieMachining(double ks, double location, JwHole hole)
        {
            if (hole != null)
            {
                //var location=hole.HoleCenter;
                var singleleft = Math.Round(location, 2);
                JwHoleMachining preleft = new JwHoleMachining(Drawing)
                {
                    Id = Guid.NewGuid().ToString(),
                    RelativeStartDistance = (singleleft-ks) * Drawing.Scale,
                    RealLocation = singleleft,
                    HasLeft = true,
                    HasRight=false,
                    HasTop= false,
                    HoleCreateFrom = hole.FirstCreateFrom
                };
                //JwHoleMachinings.Add(preleft);
                reifneedaddm(preleft);
            }
        }

        public List<JwQiegeZu> jwQiegeZus = new List<JwQiegeZu>();

        /// <summary>
        /// 导出加工csv
        /// 右上  左下
        /// </summary>
        /// <returns></returns>
        public string ToProcessCsv()
        {
            StringBuilder sb=new StringBuilder();
            sb.Append("START\r\n");
            sb.Append(string.Format("{0},{1}-,{2}-,{3},,, {4}, 0.0, {5}, {6}, 0, 0.0, 0.0\r\n", "", this.GongQu, "", "", "H-200x100x5.5x8", Length, "1"));
            sb.Append("0, 0, 0, , 0, 0\r\n");
            var rights=  JwHoleMachinings.Where(t => t.HasRight).OrderBy(t=>t.RelativeStartDistance).ToList();

            var lefts= JwHoleMachinings.Where(t => t.HasLeft).OrderBy(t => t.RelativeStartDistance).ToList();

            var tops= JwHoleMachinings.Where(t => t.HasTop).OrderBy(t => t.RelativeStartDistance).ToList();
            double ry = CsvFlangeOffset();
            if(rights.Count>0)
            {
                sb.Append("右面穴\r\n");
                AppendCsvHoleLines(sb, rights, -ry);
            }
            if(lefts.Count>0)
            {
                sb.Append("左面穴\r\n");
                AppendCsvHoleLines(sb, lefts, -ry);
            }

            double cy = CsvWebY();
            if(tops.Count>0)
            {
                sb.Append("上面穴\r\n");
                AppendCsvHoleLines(sb, tops, cy);
            }
            sb.Append("END\r\n");
            sb.Append("\r\n");
            //sb.Append(string.Format("{0},{1}-,{2}-,{3},,, {4}, 0.0, {5}, {6}, 0, 0.0, 0.0\r\n", "", Gongqu, Liangfuhao, Louceng, "H-200x100x5.5x8", SingleBeamLength.ToString("0.0"), benshu));
            //sb.Append("0, 0, 0, , 0, 0\r\n");
            //绘制上  对应csv的 右

            //foreach(var jfm in jwBeamMarks)
            //{
            //    if(jfm.HasAppend&&jfm.AppendHole!=null)
            //    {
            //        sb.Append(string.Format("1, {0}, {1}, , {2}, {3}\r\n", jfm.Point.X.ToString("0.00"), jfm.Point.Y.ToString("0.00"), jfm.AppendHole.KongNum, jfm.AppendHole.SuoShuMian.ToString("D")));
            //    }
            //    else
            //    {
            //        sb.Append(string.Format("1, {0}, {1}, , {2}, {3}\r\n", jfm.Point.X.ToString("0.00"), jfm.Point.Y.ToString("0.00"), 0, 0));
            //    }
            //}

            //绘制center 对应csv的 top

            //绘制下 对应csv的 left

            return sb.ToString();
        }

        /// <summary>
        /// 翼缘（右面/左面）孔的 Y 偏移量：翼缘面的 Y 原点在该面中线，输出值为 -(孔距/2 - 调整量)。
        /// </summary>
        private double CsvFlangeOffset() => JwConstants.Kongjing / 2 - Drawing.Export.CsvYAdjust;

        /// <summary>
        /// 腹板（上面）孔的 Y：原点在面的边缘（规格书第 19 页 ②），= 100 - 孔距/2 + 调整量。
        /// </summary>
        private double CsvWebY() => 100 - JwConstants.Kongjing / 2 + Drawing.Export.CsvYAdjust;

        /// <summary>
        /// 2026年11月21日 输出某一面的孔行，并去掉完全相同的行（同一位置不重复钻孔）。
        /// 原来的 Distinct(JwHoleMachiningComparint) 按 Id(GUID) 比较，实际不会去掉任何重复。
        /// </summary>
        private static void AppendCsvHoleLines(StringBuilder sb, IEnumerable<JwHoleMachining> holes, double y)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var h in holes)
            {
                var line = h.ToCsvString(y);
                if (seen.Add(line)) sb.Append(line);
            }
        }

        public string ToProcessCsv(string jiebie,string fuhao,int xh)
        {
            if (this.HasCsv)
            {
                var S = xh.ToString("D4");
                StringBuilder sb = new StringBuilder();
                sb.Append("START\r\n");
                sb.Append(string.Format("{0},{1},{2},{3},,, {4}, 0.0, {5}, {6}, 0, 0.0, 0.0\r\n", xh.ToString("D4"), "H-", this.BeamCode, "", "H-200x100x5.5x8", Length, "1"));
                sb.Append("0, 0, 0, , 0, 0\r\n");
                var rights = JwHoleMachinings.Where(t => t.HasRight).OrderBy(t => t.RelativeStartDistance).ToList();

                var lefts = JwHoleMachinings.Where(t => t.HasLeft).OrderBy(t => t.RelativeStartDistance).ToList();

                var tops = JwHoleMachinings.Where(t => t.HasTop).OrderBy(t => t.RelativeStartDistance).ToList();
                // 2026年11月21日 Y 的计算与预览（无参版）统一：原来这里是 ry + 调整量，
                // 使翼缘与腹板朝相反方向平移，且与预览显示的数据不一致
                double ry = CsvFlangeOffset();

                double cy = CsvWebY();
                sb.Append("右面穴\r\n");
                if (rights.Count > 0)
                {
                    AppendCsvHoleLines(sb, rights, -ry);
                }
                sb.Append("上面穴\r\n");
                if (tops.Count > 0)
                {
                    AppendCsvHoleLines(sb, tops, cy);
                }
                sb.Append("左面穴\r\n");
                if (lefts.Count > 0)
                {
                    AppendCsvHoleLines(sb, lefts, -ry);
                }
                sb.Append("END\r\n");
                sb.Append("\r\n");
                //sb.Append(string.Format("{0},{1}-,{2}-,{3},,, {4}, 0.0, {5}, {6}, 0, 0.0, 0.0\r\n", "", Gongqu, Liangfuhao, Louceng, "H-200x100x5.5x8", SingleBeamLength.ToString("0.0"), benshu));
                //sb.Append("0, 0, 0, , 0, 0\r\n");
                //绘制上  对应csv的 右

                //foreach(var jfm in jwBeamMarks)
                //{
                //    if(jfm.HasAppend&&jfm.AppendHole!=null)
                //    {
                //        sb.Append(string.Format("1, {0}, {1}, , {2}, {3}\r\n", jfm.Point.X.ToString("0.00"), jfm.Point.Y.ToString("0.00"), jfm.AppendHole.KongNum, jfm.AppendHole.SuoShuMian.ToString("D")));
                //    }
                //    else
                //    {
                //        sb.Append(string.Format("1, {0}, {1}, , {2}, {3}\r\n", jfm.Point.X.ToString("0.00"), jfm.Point.Y.ToString("0.00"), 0, 0));
                //    }
                //}

                //绘制center 对应csv的 top

                //绘制下 对应csv的 left

                return sb.ToString();
            }
            else
            {
                return "";
            }
        }

        /// <summary>
        /// 未做坐标系变换情况下的jww导出
        /// 可以尝试增加参数 实现导出不同类型的施工图
        /// </summary>
        /// <returns>返回jwwdata父类，jwwriter addata调用</returns>
        /// <exception cref="NotImplementedException"></exception>
        public List<JwwData> DrawToJww()
        {
            List<JwwData> jd = new List<JwwData>();
            //填充线
            jd.Add(CreateSenByTwoPoint(TopLeft, TopRight));
            jd.Add(CreateSenByTwoPoint(TopLeft, BottomLeft));
            jd.Add(CreateSenByTwoPoint(TopRight, BottomRight));
            jd.Add(CreateSenByTwoPoint(BottomLeft, BottomRight));
            //填充文字
            JwwMoji jwwMoji = new JwwMoji();
            jwwMoji.m_nPenColor = 1;
            jwwMoji.m_start_x = this.DirectionType==BeamDirectionType.Horizontal? (TopLeft.X+Width/2):(TopLeft.X-70/Drawing.Scale);
            jwwMoji.m_start_y = this.DirectionType == BeamDirectionType.Horizontal ? (TopLeft.Y + 70 / Drawing.Scale):(TopRight.Y-Height/2);
            jwwMoji.m_string = this.BeamCode;
            jwwMoji.m_end_x = this.DirectionType == BeamDirectionType.Horizontal ? TopLeft.X  : (TopLeft.X - 70 / Drawing.Scale);
            jwwMoji.m_end_y = this.DirectionType == BeamDirectionType.Horizontal ? (TopLeft.Y + 70 / Drawing.Scale) : TopRight.Y;
            //jwwMoji.m_nMojiShu += this.DirectionType == BeamDirectionType.Horizontal ? 1000 : 2000;
            jwwMoji.m_degKakudo= this.DirectionType == BeamDirectionType.Horizontal ? 0 : 90;
            jwwMoji.m_dKankaku = 0.2;
            jwwMoji.m_dSizeX = 2;
            jwwMoji.m_dSizeY = 3;
            jwwMoji.m_nPenColor = 4;
            jwwMoji.m_nPenStyle = 5;
            jd.Add(jwwMoji);
            //绘制中心辅助线
            if (Drawing.Events.DrawAuxiliaryLineEvent!=null)
            {
                Drawing.Events.DrawAuxiliaryLineEvent(this, new DrawAuxiliaryLineArgs
                {
                    DirectionType = this.DirectionType,
                    Auxiliary = Center
                }
                );
            }
            //填充形状






            return jd;
        }

        double banjing = 0;


        /// <summary>
        /// 使用和csv配置过的JwHoleMachining 进行绘制jww
        /// 然后另一个维度坐标值为center加减孔组半径来实现 56/2
        /// </summary>
        /// <returns></returns>
        public List<JwwData> DrawBeamWithHoleToJww(bool istop)
        {
            this.banjing = Drawing.Export.HoleDiameter / (2 * Drawing.Scale);
            List<JwwData> jd = new List<JwwData>();
            //填充线
            jd.Add(CreateSenByTwoPoint(TopLeft, TopRight));
            jd.Add(CreateSenByTwoPoint(TopLeft, BottomLeft));
            jd.Add(CreateSenByTwoPoint(TopRight, BottomRight));
            jd.Add(CreateSenByTwoPoint(BottomLeft, BottomRight));
            //填充文字
            JwwMoji jwwMoji = new JwwMoji();
            jwwMoji.m_nPenColor = (int)DrawShapeType.Beam;
            jwwMoji.m_start_x = this.DirectionType == BeamDirectionType.Horizontal ? (TopLeft.X + Width / 2) : (TopLeft.X - 70 / Drawing.Scale);
            jwwMoji.m_start_y = this.DirectionType == BeamDirectionType.Horizontal ? (TopLeft.Y + 70 / Drawing.Scale) : (TopRight.Y - Height / 2);
            jwwMoji.m_string = this.BeamCode;
            jwwMoji.m_end_x = this.DirectionType == BeamDirectionType.Horizontal ? TopLeft.X : (TopLeft.X - 70 / Drawing.Scale);
            jwwMoji.m_end_y = this.DirectionType == BeamDirectionType.Horizontal ? (TopLeft.Y + 70 / Drawing.Scale) : TopRight.Y;
            //jwwMoji.m_nMojiShu += this.DirectionType == BeamDirectionType.Horizontal ? 1000 : 2000;
            jwwMoji.m_degKakudo = this.DirectionType == BeamDirectionType.Horizontal ? 0 : 90;
            jwwMoji.m_dKankaku = 0.2;
            jwwMoji.m_dSizeX = 2;
            jwwMoji.m_dSizeY = 3;
            jwwMoji.m_nPenColor = 4;
            jwwMoji.m_nPenStyle = 5;
            jwwMoji.m_nLayer = (int)DrawShapeType.Text + 1;
            jd.Add(jwwMoji);
            //绘制中心辅助线
            if (Drawing.Events.DrawAuxiliaryLineEvent != null)
            {
                Drawing.Events.DrawAuxiliaryLineEvent(this, new DrawAuxiliaryLineArgs
                {
                    DirectionType = this.DirectionType,
                    Auxiliary = Center
                }
                );
            }
            //定义梁起始
            this.AbsolutePD = this.DirectionType == BeamDirectionType.Horizontal ? TopLeft.X :BottomLeft.Y;
            if (istop)
            {
                var tops= JwHoleMachinings.Where(t => t.HasRight).OrderBy(t => t.RelativeStartDistance).ToList();
                if(tops.Count>0)
                {
                    foreach(var th in tops)
                    {
                        if (this.DirectionType == BeamDirectionType.Horizontal)
                        {
                            jd.Add(createhole(th.RealLocation, Center + JwConstants.Kongjing / (2 * Drawing.Scale)));
                            jd.Add(createhole(th.RealLocation, Center - JwConstants.Kongjing / (2 * Drawing.Scale)));
                        }
                        else if (this.DirectionType == BeamDirectionType.Vertical)
                        {
                            jd.Add(createhole(Center + JwConstants.Kongjing / (2 * Drawing.Scale), th.RealLocation));
                            jd.Add(createhole(Center - JwConstants.Kongjing / (2 * Drawing.Scale), th.RealLocation));
                        }
                    }
                }   
            }
            else
            {
                var bottoms = JwHoleMachinings.Where(t => t.HasLeft).OrderBy(t => t.RelativeStartDistance).ToList();
                if (bottoms.Count > 0)
                {
                    foreach (var bh in bottoms)
                    {
                        if (this.DirectionType == BeamDirectionType.Horizontal)
                        {
                            jd.Add(createhole(bh.RealLocation, Center - JwConstants.Kongjing / (2 * Drawing.Scale)));
                            jd.Add(createhole(bh.RealLocation, Center + JwConstants.Kongjing / (2 * Drawing.Scale)));
                        }
                        else if (this.DirectionType == BeamDirectionType.Vertical)
                        {
                            jd.Add(createhole(Center - JwConstants.Kongjing / (2 * Drawing.Scale), bh.RealLocation));
                            jd.Add(createhole(Center + JwConstants.Kongjing / (2 * Drawing.Scale), bh.RealLocation));
                        }
                    }
                }
            }
            return jd;
        }

        private JwwEnko createhole(double x, double y)
        {
            JwwEnko enko = new JwwEnko();
            enko.m_nPenColor = 2;
            enko.m_dHankei = banjing;
            enko.m_radKaishiKaku = 0;
            enko.m_radEnkoKaku = 6.2831853;
            enko.m_radKatamukiKaku = 0;
            enko.m_dHenpeiRitsu = 1;
            enko.m_bZenEnFlg = 1;
            enko.m_start_x = x;
            enko.m_start_y = y;
            enko.m_nLayer= (int)DrawShapeType.Beam + 1;
            return enko;
        }

        /// <summary>
        /// 单独梁显示 也采用此方法
        /// left对应 实际的bottom right对应实际的top？？
        /// </summary>
        /// <returns></returns>
        public List<JwwData> DrawToJwwwSingle()
        {
            if(this.DirectionType!=BeamDirectionType.QingXie)
            {
                double yconst = 4;
                double topy = yconst + 2;
                double centery = yconst - yconst;
                double bottomy = -yconst - 2;
                double beamstartx = 0;
                var hodu = JwConstants.Lianghoudu / Drawing.Scale;
                List<JwwData> jd = new List<JwwData>();
                //填充线
                double lg = this.Length / Drawing.Scale;
                double xlg = this.XXLength / Drawing.Scale;
                double bms = this.jwBeamMarks.Find(t => t.IsBeamStart).Coordinate;
                double bme = this.jwBeamMarks.Find(t => t.IsBeamEnd).Coordinate;
                double constoffsetx = bms;
                //top
                jd.Add(DrawSen(beamstartx, topy, true, lg));
                jd.Add(DrawSen(beamstartx, topy, false, 1));
                jd.Add(DrawSen(beamstartx, topy - 1, true, lg));
                jd.Add(DrawSen(lg, topy, false, 1));
                var centertopy = topy - 1d / 2;
                jd.Add(DrawSen(beamstartx, centertopy - hodu / 2, true, lg, 2));
                jd.Add(DrawSen(beamstartx, centertopy + hodu / 2, true, lg, 2));
                var tdrawy = topy - 0.5;

                //center
                jd.Add(DrawSen(beamstartx, centery, true, lg));
                jd.Add(DrawSen(beamstartx, centery, false, 2));
                jd.Add(DrawSen(beamstartx, centery - 2, true, lg));
                jd.Add(DrawSen(lg, centery, false, 2));
                jd.Add(DrawSen(beamstartx, centery - hodu, true, lg, 2));
                jd.Add(DrawSen(beamstartx, centery - 2 + hodu, true, lg, 2));
                var centercentery = centery - 1d;

                JwwMoji duan = new JwwMoji();
                duan.m_start_x = beamstartx - 2;
                duan.m_start_y = (centery + centery - 2) * 3 / 4;
                duan.m_string = this.HasStartSide ? this.StartTelosType.ToString() : "B";
                duan.m_dSizeX = 200 / Drawing.Scale;
                duan.m_dSizeY = 200 / Drawing.Scale;
                jd.Add(duan);
                JwwMoji duanend = new JwwMoji();
                duanend.m_start_x = lg + 3;
                duanend.m_start_y = (centery + centery - 2) * 3 / 4;
                duanend.m_string = this.HasEndSide ? this.EndTelosType.ToString() : "B";
                duanend.m_dSizeX = 200 / Drawing.Scale;
                duanend.m_dSizeY = 200 / Drawing.Scale;
                jd.Add(duanend);

                //bottom
                jd.Add(DrawSen(beamstartx, bottomy, true, lg));
                jd.Add(DrawSen(beamstartx, bottomy, false, 1));
                jd.Add(DrawSen(beamstartx, bottomy - 1, true, lg));
                jd.Add(DrawSen(lg, bottomy, false, 1));
                var centerbottomy = bottomy - 1d / 2;
                jd.Add(DrawSen(beamstartx, centerbottomy - hodu / 2, true, lg, 2));
                jd.Add(DrawSen(beamstartx, centerbottomy + hodu / 2, true, lg, 2));
                foreach (var jhm in this.JwHoleMachinings)
                {
                    if (jhm.HasTop)
                    {
                        jd.AddRange(jhm.DrawToJww(constoffsetx, centercentery, jhm.ManualTop));
                    }
                    if (jhm.HasRight)
                    {
                        jd.AddRange(jhm.DrawToJww(constoffsetx, centertopy, jhm.ManualRight));
                    }
                    if (jhm.HasLeft)
                    {
                        jd.AddRange(jhm.DrawToJww(constoffsetx, centerbottomy, jhm.ManualLeft));
                    }
                }

                //梁长度显示
                double lcdbottomy = bottomy - yconst;
                jd.Add(chuizhifuzhuxian(beamstartx, lcdbottomy, yconst * 0.9));
                jd.Add(chuizhifuzhuxian(lg, lcdbottomy, yconst * 0.9));
                jd.AddRange(showprexindistance(beamstartx, lg, lcdbottomy));
                //中心点间距

                double startcente = this.StartCenter - constoffsetx;
                double endcente = this.EndCenter - constoffsetx;

                double downcentery = centery - yconst * 0.9;
                jd.Add(chuizhifuzhuxian(startcente, downcentery, yconst * 0.9 - 1));
                jd.Add(chuizhifuzhuxian(endcente, downcentery, yconst * 0.9 - 1));
                jd.AddRange(showprexindistance(startcente, endcente, downcentery));
                double zhongxinstartbj = centery - yconst * 0.8;
                jd.Add(chuizhifuzhuxian(startcente, zhongxinstartbj, yconst * 0.8 - 1));
                jd.Add(chuizhifuzhuxian(beamstartx, zhongxinstartbj, yconst * 0.8 - 1));
                jd.AddRange(showprexindistance(startcente, beamstartx, zhongxinstartbj));
                jd.Add(chuizhifuzhuxian(endcente, zhongxinstartbj, yconst * 0.8 - 1));
                jd.Add(chuizhifuzhuxian(lg, zhongxinstartbj, yconst * 0.8 - 1));
                jd.AddRange(showprexindistance(endcente, lg, zhongxinstartbj));

                double cdrawy = centery - 1;
                double cdrawendy = cdrawy + yconst;
                double precenter = 0;
                double ppp = 0;
                int i = 0;
                var zzlst = this.jwBeamMarks.OrderBy(t => t.Coordinate).ToList();
                foreach (var jmark in zzlst)
                {
                    if (jmark.IsCenter)
                    {
                        jd.Add(chuizhifuzhuxian(jmark.Coordinate - constoffsetx, cdrawy, cdrawendy + 1));
                        if (i != 0)
                        {
                            jd.AddRange(showprexindistance(ppp, jmark.Coordinate - constoffsetx, cdrawy + cdrawendy + 1));
                        }
                        ppp = jmark.Coordinate - constoffsetx;
                    }
                    jd.Add(chuizhifuzhuxian(jmark.Coordinate - constoffsetx, cdrawy, cdrawendy));
                    if (i != 0)
                    {
                        jd.AddRange(showprexindistance(precenter, jmark.Coordinate - constoffsetx, cdrawy + cdrawendy));
                    }
                    precenter = jmark.Coordinate - constoffsetx;
                    i++;
                }
                var jmtoplst = this.JwHoleMachinings.Where(t => t.HasRight).OrderBy(t => t.RealLocation).ToList();
                var jmcenterlst = this.JwHoleMachinings.Where(t => t.HasTop).OrderBy(t => t.RealLocation).ToList();
                if (this.StartTelosType == KongzuType.G)
                {
                    var ft = jmtoplst.First();
                    var fc = jmcenterlst.First();
                    jd.Add(chuizhifuzhuxian(fc.RealLocation - constoffsetx, cdrawy, cdrawendy));
                    jd.AddRange(showprexindistance(beamstartx, fc.RealLocation - constoffsetx, cdrawy + cdrawendy - 1));
                    jd.Add(chuizhifuzhuxian(ft.RealLocation - constoffsetx, tdrawy, 2.5));
                    jd.Add(chuizhifuzhuxian(beamstartx, tdrawy, 2.5));
                    jd.AddRange(showprexindistance(ft.RealLocation - constoffsetx, beamstartx, tdrawy + 2.5));
                }
                if (this.EndTelosType == KongzuType.G)
                {
                    var bt = jmtoplst.Last();
                    var bc = jmcenterlst.Last();
                    jd.Add(chuizhifuzhuxian(bc.RealLocation - constoffsetx, cdrawy, cdrawendy));
                    jd.AddRange(showprexindistance(lg, bc.RealLocation - constoffsetx, cdrawy + cdrawendy - 1));
                    jd.Add(chuizhifuzhuxian(lg, tdrawy, 2.5));
                    jd.Add(chuizhifuzhuxian(bt.RealLocation - constoffsetx, tdrawy, 2.5));
                    jd.AddRange(showprexindistance(bt.RealLocation - constoffsetx, lg, tdrawy + 2.5));
                }
                if (this.StartTelosType == KongzuType.J)
                {
                    //var ft = jmtoplst.First();
                    var fc = jmcenterlst.First();
                    jd.Add(chuizhifuzhuxian(fc.RealLocation - constoffsetx, cdrawy, cdrawendy));
                    jd.AddRange(showprexindistance(beamstartx, fc.RealLocation - constoffsetx, cdrawy + cdrawendy - 1));
                    //jd.Add(chuizhifuzhuxian(ft.RealLocation - constoffsetx, tdrawy, 2.5));
                    //jd.Add(chuizhifuzhuxian(beamstartx, tdrawy, 2.5));
                    //jd.AddRange(showprexindistance(ft.RealLocation - constoffsetx, beamstartx, tdrawy + 2.5));
                }
                if (this.EndTelosType == KongzuType.J)
                {
                    var bc = jmcenterlst.Last();
                    jd.Add(chuizhifuzhuxian(bc.RealLocation - constoffsetx, cdrawy, cdrawendy));
                    jd.AddRange(showprexindistance(lg, bc.RealLocation - constoffsetx, cdrawy + cdrawendy - 1));
                }
                return jd;
            }
            else
            {
                return DrawBeamWithHoleToJww(false);
            }
        }

        /// <summary>
        /// 从下向上划线
        /// </summary>
        /// <param name="x"></param>
        /// <param name="starty"></param>
        /// <param name="distance"></param>
        private JwwData chuizhifuzhuxian(double x,double starty,double distance)
        {
            JwwSen sen1 = new JwwSen();
            sen1.m_nPenStyle = 2;
            sen1.m_nPenColor = 4;
            sen1.m_start_x = x;
            sen1.m_start_y = starty;
            sen1.m_end_x = x;
            sen1.m_end_y = starty + distance;
            return sen1;
        }

        private List<JwwData> showprexindistance(double startx, double endy,double y, bool isbe = false)
        {
            List<JwwData> jd = new List<JwwData>();
            JwwSunpou sunpou = new JwwSunpou();
            //sunpou.m_nPenColor = 2;
            //sunpou.m_nPenStyle = 1;
            double sy = 0;
            if (isbe)
            {
                sy = y - 0.5;
            }
            else
            {
                sy = y;
            }
            sunpou.m_Sen.m_nPenColor = (short)(isbe ? 4 : 2);
            sunpou.m_Sen.m_nPenStyle = 2;
            sunpou.m_Sen.m_start_x = startx;
            sunpou.m_Sen.m_start_y = sy;
            sunpou.m_Sen.m_end_y = sy;
            sunpou.m_Sen.m_end_x = endy;

            sunpou.m_Moji.m_string = string.Format("{0}", Math.Round(Math.Abs(endy - startx) * Drawing.Scale, 0));
            double mjsx = 0;
            var z = Math.Abs(endy - startx);
            if (z >= 2)
            {
                mjsx = (endy + startx) / 2;
            }
            else
            {
                mjsx = startx;
            }
            sunpou.m_Moji.m_start_x = mjsx;
            sunpou.m_Moji.m_start_y = sy;
            sunpou.m_Moji.m_dSizeX = 0.5;
            sunpou.m_Moji.m_dSizeY = 0.5;
            jd.Add(sunpou);
            JwwTen ten = new JwwTen();
            ten.m_start_x = startx;
            ten.m_start_y = sy;
            jd.Add(ten);
            JwwTen ten1 = new JwwTen();
            ten1.m_start_x = endy;
            ten1.m_start_y = sy;
            jd.Add(ten1);
            return jd;
        }

        // ============================
        // 入口：获取梁的最终指纹（方向无关）
        // ============================
        public string GetBeamSignature()
        {
            string forward = GetBeamForwardSignature();
            string reverse = GetBeamReverseSignature();

            // 取字典序最小的作为最终指纹（方向无关）
            return string.Compare(forward, reverse, StringComparison.Ordinal) < 0
                ? forward
                : reverse;
        }

        // ============================
        // 正向指纹：Start → End
        // ============================
        private string GetBeamForwardSignature()
        {
            double len = Math.Round(this.Length, 3);

            var holes = this.JwHoleMachinings
                .OrderBy(h => h.RelativeStartDistance)
                .Select(h => GetHoleSignature(h))
                .ToList();

            string holeSig = string.Join(",", holes);

            return $"{this.StartTelosType}-{this.EndTelosType}|{holeSig}";
        }

        // ============================
        // 反向指纹：End → Start
        // ============================
        private  string GetBeamReverseSignature()
        {
            double len = Math.Round(this.Length, 3);

            var holes = this.JwHoleMachinings
                .Select(h => new
                {
                    Pos = Math.Round(len - h.RelativeStartDistance, 3),
                    h.HasLeft,
                    h.HasRight,
                    h.HasTop
                })
                .OrderBy(h => h.Pos)
                .Select(h => $"{h.Pos}|{(h.HasLeft ? 1 : 0)}{(h.HasRight ? 1 : 0)}{(h.HasTop ? 1 : 0)}")
                .ToList();

            string holeSig = string.Join(",", holes);

            return $"{this.EndTelosType}-{this.StartTelosType}|{holeSig}";
        }

        // ============================
        // 单个孔的指纹
        // ============================
        private  string GetHoleSignature(JwHoleMachining h)
        {
            return $"{Math.Round(h.RelativeStartDistance, 3)}|" +
                   $"{(h.HasLeft ? 1 : 0)}{(h.HasRight ? 1 : 0)}{(h.HasTop ? 1 : 0)}";
        }

        /// <summary>
        /// 按工区设置颜色
        /// 未设置为白色 不到处csv为灰色
        /// </summary>
        /// <returns></returns>
        public Color GetBeamColor()
        {
            if (this.HasCsv)
            {
                if (string.IsNullOrEmpty(this.GongQu))
                {
                    return Color.White;
                }
                else
                {
                    return JwShapeHelper.GetColor(this.GongQu);
                }
            }
            else
            {
                return Color.Gray;
            }
        }

        public List<JwTouch> BeamTouchs=new List<JwTouch>();

        public int LianjieHolesCount = 0;
    }

    public static class JwBeamExtensions
    {
        public static List<JwBeam> BeamSplite(this JwBeam beam)
        {
            List<JwBeam> relst = new List<JwBeam>();
            if (beam.HasQieGe)
            {
                beam.IsParentBeam = true;
                if (beam.DirectionType == BeamDirectionType.Horizontal)
                {
                    //升序
                    beam.QieGePoints = beam.QieGePoints.OrderBy(t => t.X).ToList();
                    JWPoint startp = beam.TopLeft;
                    List<double> qieges=new List<double>();
                    for (int i = 0; i < beam.QieGePoints.Count; i++)
                    {
                        qieges.Add(beam.QieGePoints[i].X);
                        JWPoint endp = new JWPoint(beam.QieGePoints[i].X, beam.TopLeft.Y);
                        var nb = new JwBeam(beam, startp, endp, qieges.Contains(startp.X), qieges.Contains(endp.X));
                        JwQiegeZu qiegeZu = new JwQiegeZu { Qiegezb = endp.X, RJwBeam = nb };
                        var pre = beam.jwQiegeZus.Last();
                        if (pre != null)
                        {
                            pre.AJwBeam = nb;
                        }
                        beam.jwQiegeZus.Add(qiegeZu);
                        int t = i + 1;
                        nb.BeamCode = beam.BeamCode + "-" + t.ToString();
                        relst.Add(nb);
                        startp = endp;
                    }
                    JWPoint enddp = beam.TopRight;
                    var edp = new JwBeam(beam, startp, enddp, true, false);
                    var pres = beam.jwQiegeZus.Last();
                    if (pres != null)
                    {
                        pres.AJwBeam = edp;
                    }
                    edp.BeamCode = beam.BeamCode + "-" + (beam.QieGePoints.Count + 1).ToString();
                    relst.Add(edp);
                }
                if (beam.DirectionType == BeamDirectionType.Vertical)
                {
                    //左上 和左下 自下向上
                    //升序
                    //beam.QieGePoints = beam.QieGePoints.OrderByDescending(t => t.Y).ToList();
                    beam.QieGePoints = beam.QieGePoints.OrderBy(t => t.Y).ToList();
                    //JWPoint startp = beam.TopLeft;
                    JWPoint startp = beam.BottomLeft;
                    List<double> qieges = new List<double>();
                    for (int i = 0; i < beam.QieGePoints.Count; i++)
                    {
                        qieges.Add(beam.QieGePoints[i].Y);
                        JWPoint endp = new JWPoint(beam.TopLeft.X, beam.QieGePoints[i].Y);
                        var nb = new JwBeam(beam, startp, endp, qieges.Contains(startp.Y), qieges.Contains(endp.Y));
                        int t = i + 1;
                        nb.BeamCode = beam.BeamCode + "-" + t.ToString();
                        JwQiegeZu qiegeZu = new JwQiegeZu { Qiegezb = endp.X, RJwBeam = nb };
                        var pre = beam.jwQiegeZus.Last();
                        if (pre != null)
                        {
                            pre.AJwBeam = nb;
                        }
                        beam.jwQiegeZus.Add(qiegeZu);
                        relst.Add(nb);

                        startp = endp;
                    }
                    JWPoint enddp = beam.TopLeft;
                    var endbeam = new JwBeam(beam, startp, enddp, true, false);
                    endbeam.BeamCode = beam.BeamCode + "-" + (beam.QieGePoints.Count + 1).ToString();
                    var pres = beam.jwQiegeZus.Last();
                    if (pres != null)
                    {
                        pres.AJwBeam = endbeam;
                    }
                    
                    relst.Add(endbeam);
                }
                //linkpart
                var qiegecenterpoints = new List<JWPoint>();
                foreach(var bp in  beam.QieGePoints)
                {
                    if (beam.DirectionType == BeamDirectionType.Horizontal)
                    {
                        var z = new JWPoint(bp.X, beam.Center);
                        qiegecenterpoints.Add(z);
                        var existbb = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Up).ToList();
                        if(existbb.Count==0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Up;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb }); 
                            }
                        }
                        else
                        {
                            existbb.ForEach(t=>t.IsLianjie=true);
                        }
                        var existbbdown = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Down).ToList();
                        if (existbbdown.Count == 0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Down;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb });
                            }
                        }
                        else
                        {
                            existbbdown.ForEach(t => t.IsLianjie = true);
                        }
                    }
                    else
                    {
                        var z = new JWPoint(beam.Center, bp.Y);
                        qiegecenterpoints.Add(new JWPoint(beam.CenterPoint.X, bp.Y));
                        var existbbleft = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Left).ToList();
                        if (existbbleft.Count == 0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Left;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb });
                            }
                        }
                        else
                        {
                            existbbleft.ForEach(t => t.IsLianjie = true);
                        }
                        var existbbright = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Right).ToList();
                        if (existbbright.Count == 0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Right;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb });
                            }
                        }
                        else
                        {
                            existbbright.ForEach(t => t.IsLianjie = true);
                        }
                    }
                }
                //foreach(var z in qiegecenterpoints)
                //{
                //    var existbb = beam.LinkParts.Where(t => t.BjCenterPoint == z && t.Directed == TaggDirect.Up).ToList();
                //}
            }
            
            return relst;
        }
        public static List<JwBeam> BeamSpliteDouble(this JwBeam beam)
        {
            List<JwBeam> relst = new List<JwBeam>();
            var zlst = beam.BeamTouchs;
            var maxDiff = JwConstants.MaxErrorValue / beam.Drawing.Scale;
            if (beam.HasQieGe)
            {
                beam.IsParentBeam = true;
                if (beam.DirectionType == BeamDirectionType.Horizontal)
                {
                    //升序
                    beam.QieGePoints = beam.QieGePoints.OrderBy(t => t.X).ToList();
                    double startx = beam.TopLeft.X;
                    List<double> qieges = new List<double>();
                    for (int i = 0; i < beam.QieGePoints.Count; i++)
                    {
                        var target = beam.QieGePoints[i].X;
                        var result = zlst
                            .Where(x => Math.Abs(x.BFCenter - target) < maxDiff)
                            .OrderBy(x => Math.Abs(x.BFCenter - target))
                            .FirstOrDefault();//处理分割于胜败中心不一致的问题
                        if (result != null)
                        {
                            beam.QieGePoints[i].X = result.BFCenter;
                        }
                        qieges.Add(beam.QieGePoints[i].X);
                        var endx= beam.QieGePoints[i].X;
                        var nb = new JwBeam(beam, startx, endx, qieges.Contains(startx), qieges.Contains(endx));
                        JwQiegeZu qiegeZu = new JwQiegeZu { Qiegezb = endx, RJwBeam = nb };
                        var pre = beam.jwQiegeZus.Last();
                        if (pre != null)
                        {
                            pre.AJwBeam = nb;
                        }
                        beam.jwQiegeZus.Add(qiegeZu);
                        int t = i + 1;
                        nb.BeamCode = beam.BeamCode + "-" + t.ToString();
                        var qll = zlst.Where(t => Math.Round(t.BFCenter,2) > Math.Round(nb.StartCenter,2) && Math.Round(t.BFCenter,2) < Math.Round(nb.EndCenter,2)).ToList();
                        
                        nb.BeamTouchs.AddRange(qll);
                        nb.BeamTouchs.ForEach(t => t.WinnerBeam = nb);
                        relst.Add(nb);
                        var ft = zlst.Find(t => Math.Round(t.BFCenter,2) == Math.Round(endx,2));
                        if (ft != null)
                        {
                            ft.QiegeZu = qiegeZu;
                            ft.HasQiege = true;
                        }
                        nb.ParentBeam = beam;
                        ///2026年11月11日  通过修改链接center 来处理 beam方式的同样需要修改
                        //if (!qieges.Contains(startx))
                        //{
                        //    if (nb.BeamTouchs!=null)
                        //    {
                        //        if(nb.BeamTouchs.Count>0)
                        //        {
                        //            var m = nb.BeamTouchs.Min(t => t.BFCenter);
                        //            var fxt = zlst.Find(t => Math.Round(t.BFCenter, 2) < Math.Round(m, 2) && t.BFCenter > Math.Round(startx, 2));
                        //            if (ft != null)
                        //            {
                        //                ft.QiegeZu = qiegeZu;
                        //                ft.HasQiege = true;
                        //                ft.WinnerBeam = nb;
                        //                nb.BeamTouchs.Add(ft);
                        //            }

                        //        }
                        //    }
                        //}


                        startx = endx;

                    }
                    var endright=beam.TopRight.X;
                    var edp = new JwBeam(beam, startx, endright, true, false);
                    edp.ParentBeam = beam;
                    var pres = beam.jwQiegeZus.Last();
                    if (pres != null)
                    {
                        pres.AJwBeam = edp;
                    }
                    edp.BeamCode = beam.BeamCode + "-" + (beam.QieGePoints.Count + 1).ToString();
                    var ql = zlst.Where(t => t.BFCenter >Math.Round(edp.StartCenter,2) && t.BFCenter < endright).ToList();
                    edp.BeamTouchs.AddRange(ql);
                    edp.BeamTouchs.ForEach(t => t.WinnerBeam = edp);
                    relst.Add(edp);
                }
                if (beam.DirectionType == BeamDirectionType.Vertical)
                {
                    //左上 和左下 自下向上
                    //升序
                    //beam.QieGePoints = beam.QieGePoints.OrderByDescending(t => t.Y).ToList();
                    beam.QieGePoints = beam.QieGePoints.OrderBy(t => t.Y).ToList();
                    //JWPoint startp = beam.TopLeft;
                    double starty = beam.BottomLeft.Y;
                    List<double> qieges = new List<double>();
                    for (int i = 0; i < beam.QieGePoints.Count; i++)
                    {
                        qieges.Add(beam.QieGePoints[i].Y);
                        var endy=beam.QieGePoints[i].Y;
                        var nb = new JwBeam(beam, starty, endy, qieges.Contains(starty), qieges.Contains(endy));
                        int t = i + 1;
                        nb.BeamCode = beam.BeamCode + "-" + t.ToString();
                        JwQiegeZu qiegeZu = new JwQiegeZu { Qiegezb = endy, RJwBeam = nb };
                        var pre = beam.jwQiegeZus.Last();
                        if (pre != null)
                        {
                            pre.AJwBeam = nb;
                        }
                        beam.jwQiegeZus.Add(qiegeZu);
                        var qll = zlst.Where(t => t.BFCenter > Math.Round(nb.StartCenter,2) && t.BFCenter < Math.Round(nb.EndCenter, 2)).ToList();
                        
                        nb.BeamTouchs.AddRange(qll);
                        nb.BeamTouchs.ForEach(t=>t.WinnerBeam= nb);

                        //if (!qieges.Contains(starty))
                        //{
                        //    var m = nb.BeamTouchs.Min(t => t.BFCenter);
                        //    var ft= zlst.Find(t => Math.Round(t.BFCenter, 2) < Math.Round(m, 2)&&t.BFCenter>Math.Round(starty,2));
                        //    if (ft != null)
                        //    {
                        //        ft.QiegeZu = qiegeZu;
                        //        ft.HasQiege = true;
                        //        ft.WinnerBeam= nb;
                        //        nb.BeamTouchs.Add(ft);
                        //    }
                        //}


                        relst.Add(nb);

                        starty = endy;
                    }
                    var endtop=beam.TopLeft.Y;
                    var endbeam = new JwBeam(beam, starty, endtop, true, false);
                    endbeam.BeamCode = beam.BeamCode + "-" + (beam.QieGePoints.Count + 1).ToString();
                    var pres = beam.jwQiegeZus.Last();
                    if (pres != null)
                    {
                        pres.AJwBeam = endbeam;
                    }
                    var ql = zlst.Where(t => t.BFCenter > Math.Round(endbeam.StartCenter,2) && t.BFCenter < Math.Round(endtop, 2)).ToList();
                    //ql.ForEach(t=>t.WinnerBeam=endbeam);
                    endbeam.BeamTouchs.AddRange(ql);
                    endbeam.BeamTouchs.ForEach(t => t.WinnerBeam = endbeam);
                    relst.Add(endbeam);
                }
                //linkpart
                var qiegecenterpoints = new List<JWPoint>();
                foreach (var bp in beam.QieGePoints)
                {
                    if (beam.DirectionType == BeamDirectionType.Horizontal)
                    {
                        var z = new JWPoint(bp.X, beam.Center);
                        qiegecenterpoints.Add(z);
                        var existbb = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Up).ToList();
                        if (existbb.Count == 0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Up;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb });
                            }
                        }
                        else
                        {
                            existbb.ForEach(t => t.IsLianjie = true);
                        }
                        var existbbdown = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Down).ToList();
                        if (existbbdown.Count == 0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Down;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb });
                            }
                        }
                        else
                        {
                            existbbdown.ForEach(t => t.IsLianjie = true);
                        }
                    }
                    else
                    {
                        var z = new JWPoint(beam.Center, bp.Y);
                        qiegecenterpoints.Add(new JWPoint(beam.CenterPoint.X, bp.Y));
                        var existbbleft = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Left).ToList();
                        if (existbbleft.Count == 0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Left;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb });
                            }
                        }
                        else
                        {
                            existbbleft.ForEach(t => t.IsLianjie = true);
                        }
                        var existbbright = beam.LinkParts.Where(t => t.BjCenterPoint.IsEqualsWithError(z, beam.Drawing.Scale) && t.Directed == TaggDirect.Right).ToList();
                        if (existbbright.Count == 0)
                        {
                            JwLinkPart jbb = new JwLinkPart();
                            jbb.Directed = TaggDirect.Right;
                            jbb.GouJianType = GouJianType.B;
                            jbb.BujianName = "B";
                            jbb.BjCenterPoint = z;
                            jbb.ParentBeam = beam;
                            jbb.BeamId = beam.Id;
                            jbb.IsLianjie = true;
                            beam.LinkParts.Add(jbb);
                            if (beam.Drawing.Events.AddLinkPartEvent != null)
                            {
                                beam.Drawing.Events.AddLinkPartEvent(beam, new AddLinkPartArgs { LinkPart = jbb });
                            }
                        }
                        else
                        {
                            existbbright.ForEach(t => t.IsLianjie = true);
                        }
                    }
                }
                //foreach(var z in qiegecenterpoints)
                //{
                //    var existbb = beam.LinkParts.Where(t => t.BjCenterPoint == z && t.Directed == TaggDirect.Up).ToList();
                //}
            }

            return relst;
        }
    }

    public class FourPoints
    {
        /// <summary>
        /// 左上
        /// </summary>
        public JWPoint TopLeft { get; set; }

        /// <summary>
        /// 右上
        /// </summary>
        public JWPoint TopRight { get; set; }

        /// <summary>
        /// 左下
        /// </summary>
        public JWPoint BottomLeft { get; set; }

        /// <summary>
        /// 右下
        /// </summary>
        public JWPoint BottomRight { get; set; }

        public bool HasValue { get; set; }=false;
    }
}
