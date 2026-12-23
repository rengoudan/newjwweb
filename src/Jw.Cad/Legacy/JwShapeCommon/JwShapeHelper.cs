using JwCore;
using JwShapeCommon.Model;
using System.Drawing;

namespace JwShapeCommon
{
    public class JwShapeHelper
    {
        public static JwBeam VerticalToHorizontal(JwBeam beam)
        {
            if(beam?.DirectionType== BeamDirectionType.Vertical)
            {
                List<JWPoint> _points = new List<JWPoint>
                {
                    new JWPoint(beam.TopLeft.Y, beam.TopLeft.X),
                new JWPoint(beam.TopRight.Y, beam.TopRight.X),
                new JWPoint(beam.BottomLeft.Y, beam.BottomLeft.X),
                new JWPoint(beam.BottomRight.Y, beam.BottomRight.X),
                };
                JwBeam jwBeam = new JwBeam(beam.Drawing);
                jwBeam.TopLeft = _points.OrderBy(t => t.X).ThenByDescending(t => t.Y).ToList().First();
                jwBeam.TopRight = _points.OrderByDescending(t => t.X).ThenByDescending(t => t.Y).ToList().First();
                jwBeam.BottomLeft = _points.OrderBy(t => t.X).ThenBy(t => t.Y).ToList().First();
                jwBeam.BottomRight = _points.OrderByDescending(t => t.X).ThenBy(t => t.Y).First();
                jwBeam.JisuanWidthHeight();
                jwBeam.HasEndSide = beam.HasEndSide;
                jwBeam.HasStartSide = beam.HasStartSide;
                jwBeam.StartTelosType= beam.StartTelosType;
                jwBeam.EndTelosType= beam.EndTelosType;
                jwBeam.StartCenter = beam.StartCenter;
                jwBeam.EndCenter = beam.EndCenter;
                // 2026年12月1日 加工点位（holeorder）需要的项目：原来未复制，垂直梁的梁図JW 中间孔全部丢失、G 端偏移不对
                jwBeam.BaiFangGTBDistance = beam.BaiFangGTBDistance;
                jwBeam.CopyWidthFrom(beam);
                jwBeam.BeamCode = beam.BeamCode;
                jwBeam.Length = beam.Length;

                foreach(var p in beam.ZhuBlocks)
                {
                    JwBlock jb = new JwBlock(beam.Drawing);
                    var ps = new List<JWPoint>()
                    {
                        new JWPoint(p.TopLeft.Y, p.TopLeft.X),
                new JWPoint(p.TopRight.Y, p.TopRight.X),
                new JWPoint(p.BottomLeft.Y, p.BottomLeft.X),
                new JWPoint(p.BottomRight.Y, p.BottomRight.X),
                    };
                    jb.TopLeft = ps.OrderBy(t => t.X).ThenByDescending(t => t.Y).ToList().First();
                    jb.TopRight = ps.OrderByDescending(t => t.X).ThenByDescending(t => t.Y).ToList().First();
                    jb.BottomLeft = ps.OrderBy(t => t.X).ThenBy(t => t.Y).ToList().First();
                    jb.BottomRight = ps.OrderByDescending(t => t.X).ThenBy(t => t.Y).First();
                    jb.JisuanWidthHeight();
                    jwBeam.ZhuBlocks.Add(jb);
                }
                var plinks = beam.LinkParts.Where(t => t.BujianName == "BG").ToList();
                if(plinks?.Count > 0)
                {
                    foreach(var link in plinks) 
                    { 
                        JwLinkPart jlnk=new JwLinkPart();
                        jlnk.BjCenterPoint=new JWPoint(link.BjCenterPoint.Y, link.BjCenterPoint.X);
                        jwBeam.LinkParts.Add(jlnk);
                    }
                }

                if(beam.Holes?.Count > 0)
                {
                    foreach(var hole in beam.Holes)
                    {
                        JwHole jh = new JwHole(beam.Drawing)
                        {
                            Location = new JWPoint(hole.Location.Y,hole.Location.X),
                            FirstCreateFrom = hole.FirstCreateFrom,
                            ChangeFrom = hole.ChangeFrom,
                            HasBottom = hole.HasBottom,
                            HasCenter = hole.HasCenter,
                            HasTop = hole.HasTop,
                            IsEnd = hole.IsEnd,
                            IsStart = hole.IsStart,
                            KongNum = hole.KongNum,
                            HasLocationCenter = hole.HasLocationCenter,
                            Id = hole.Id,
                            HoleType = hole.HoleType,
                            HasBhLinkHole=hole.HasBhLinkHole,
                            HasPreLinkHole=hole.HasPreLinkHole,
                            IsMachining=hole.IsMachining,
                            IsBias=hole.IsBias,
                            HoleCenter=hole.HoleCenter,
                            PairPitch=hole.PairPitch, // 2026年12月10日
                        };
                        if(jh.HasLocationCenter)
                        {
                            jh.LocationCenter=new JWPoint(hole.LocationCenter.Y,hole.LocationCenter.X);
                        }
                        jwBeam.Holes.Add(jh);
                        //JwKongZu newkz = new JwKongZu
                        //{
                        //    KongNum=hole
                        //};
                        //if (!hole.HasLocationCenter)
                        //{
                        //    JwHole jhh = new JwHole(new JWPoint(hole.Location.Y, hole.Location.X), hole.FirstCreateFrom, null, hole.IsStart, hole.IsEnd);

                        //    jwBeam.Holes.Add(jhh);
                        //}
                        //else
                        //{
                        //    JwHole jhh = new JwHole(new JWPoint(hole.Location.Y, hole.Location.X), hole.FirstCreateFrom, new JWPoint(hole.LocationCenter.Y, hole.LocationCenter.X), hole.IsStart, hole.IsEnd);

                        //    jwBeam.Holes.Add(jhh);
                        //}
                        
                    }
                }
                return jwBeam;
            }
            // 移植：旧版此处为 AutoMapper 的 Map<JwBeam>(beam)。没有映射配置时，AutoMapper 内置的 AssignableMapper
            // 对“源类型可赋值给目标类型”的情况直接返回源对象本身（不复制）。斜梁走这里，与旧版一致地返回原对象。
            return beam;

            
        }

        public static JwBeam QingxieToHorizontal(JwBeam beam)
        {
            JwBeam jwBeam = new JwBeam(beam.Drawing);
            jwBeam.Width = beam.Length;
            jwBeam.Height = beam.Height;

            double w2 = beam.Length / 2d;
            double h2 = beam.Height / 2d;

            double cx = beam.CenterPoint.X;
            double cy = beam.CenterPoint.Y;


            jwBeam.TopLeft = new JWPoint(cx - w2, cy - h2); // 左上
            jwBeam.TopRight = new JWPoint(cx + w2, cy - h2); // 右上
            jwBeam.BottomRight = new JWPoint(cx + w2, cy + h2); // 右下
            jwBeam.BottomLeft = new JWPoint(cx - w2, cy + h2);  // 左下

            jwBeam.CenterPoint = beam.CenterPoint;

            return jwBeam;
        }

        public static JwBlock CreateNewBlock(JwBlock block)
        {
            JwBlock jwBlock = new JwBlock(block.Drawing);
            jwBlock.TopLeft = new JWPoint(block.TopLeft.X,block.TopLeft.Y);
            jwBlock.TopRight = new JWPoint(block.TopRight.X, block.TopRight.Y);
            jwBlock.BottomLeft = new JWPoint(block.BottomLeft.X, block.BottomLeft.Y);
            jwBlock.BottomRight = new JWPoint(block.BottomRight.X, block.BottomRight.Y);
            jwBlock.JisuanWidthHeight();
            return jwBlock;
        }

        public static Color GetColor(string letter)
        {
            if (string.IsNullOrEmpty(letter))
                return Color.Black;
            char firstLetter = letter[0];
            //return GetHighContrastColor(firstLetter);
            return GetLetterColor(firstLetter);
        }

        private const double GoldenAngle = 137.508; // 黄金角度

        /// <summary>
        /// 2026年12月2日 工区の色。原来按 13 等分色相生成，A（0°赤）と B（27.7°橙赤）など隣の工区が見分けにくかった。
        /// 固定の配色表にし、隣り合う文字は色相が大きく離れるように並べる（黒背景で見える明るさ。白・灰は「未設定」「CSV 対象外」用に使わない）。
        /// </summary>
        private static readonly Color[] GongquPalette =
        {
            Color.FromArgb(230,  25,  75), // A 赤
            Color.FromArgb(  0, 130, 255), // B 青
            Color.FromArgb(255, 225,  25), // C 黄
            Color.FromArgb( 60, 180,  75), // D 緑
            Color.FromArgb(245, 130,  48), // E 橙
            Color.FromArgb(170,  90, 255), // F 紫
            Color.FromArgb( 70, 240, 240), // G シアン
            Color.FromArgb(240,  50, 230), // H マゼンタ
            Color.FromArgb(190, 240,  60), // I ライム
            Color.FromArgb(250, 160, 190), // J ピンク
            Color.FromArgb(  0, 160, 140), // K ティール
            Color.FromArgb(200, 170, 255), // L ラベンダー
            Color.FromArgb(170, 110,  40), // M 茶
            Color.FromArgb(255, 235, 160), // N ベージュ
            Color.FromArgb(170,  30,  60), // O えんじ
            Color.FromArgb(130, 255, 190), // P ミント
            Color.FromArgb(150, 150,   0), // Q オリーブ
            Color.FromArgb(255, 200, 150), // R アプリコット
            Color.FromArgb( 90, 120, 255), // S 藤青
            Color.FromArgb(255, 110,   0), // T 濃い橙
            Color.FromArgb(  0, 255, 120), // U 若緑
            Color.FromArgb(200,   0, 120), // V ラズベリー
            Color.FromArgb(140, 200, 255), // W 水色
            Color.FromArgb(210, 180,  60), // X 金
            Color.FromArgb(255, 140, 220), // Y 薄いマゼンタ
            Color.FromArgb(100, 200, 100), // Z 苔緑
        };

        public static Color GetLetterColor(char letter)
        {
            int index = char.ToUpper(letter) - 'A'; // 0..25
            if (index >= 0 && index < GongquPalette.Length) return GongquPalette[index];
            return GetHighContrastColor(letter); // A～Z 以外（念のため）
        }

        public static Color GetHighContrastColor(char letter)
        {
            int index = char.ToUpper(letter) - 'A'; // A=0, B=1...

            // 使用黄金角度生成高对比色
            double hue = (index * GoldenAngle) % 360.0;

            double saturation = 0.85; // 高饱和度
            double lightness = 0.55;  // 中亮度，杜绝黑色

            return FromHsl(hue, saturation, lightness);
        }

        public static Color FromHsl(double h, double s, double l)
        {
            double c = (1 - Math.Abs(2 * l - 1)) * s;
            double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
            double m = l - c / 2;

            double r = 0, g = 0, b = 0;

            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }

            return Color.FromArgb(
                (int)((r + m) * 255),
                (int)((g + m) * 255),
                (int)((b + m) * 255)
            );
        }

        /// <summary>
        /// 计算五角星的 10 个顶点（外点 + 内点）
        /// </summary>
        /// <param name="center">中心点</param>
        /// <param name="outerRadius">外半径（尖端到中心）</param>
        /// <returns>10 个顶点（顺序可直接用于 DrawPolygon）</returns>
        public static PointF[] GetStarPoints(PointF center, float outerRadius)
        {
            // 内半径比例：sin(18°) / sin(54°)
            double innerRatio = Math.Sin(Deg2Rad(18)) / Math.Sin(Deg2Rad(54));
            float innerRadius = (float)(outerRadius * innerRatio);

            PointF[] pts = new PointF[10];

            // 起始角度：-90°（让一个尖端朝上）
            double angleOuter = Deg2Rad(-90);
            double step = Deg2Rad(72);   // 360 / 5

            for (int i = 0; i < 5; i++)
            {
                // 外点
                pts[2 * i] = new PointF(
                    center.X + (float)(outerRadius * Math.Cos(angleOuter)),
                    center.Y + (float)(outerRadius * Math.Sin(angleOuter))
                );

                // 内点：外点角度 + 36°
                double angleInner = angleOuter + Deg2Rad(36);
                pts[2 * i + 1] = new PointF(
                    center.X + (float)(innerRadius * Math.Cos(angleInner)),
                    center.Y + (float)(innerRadius * Math.Sin(angleInner))
                );

                angleOuter += step;
            }

            return pts;
        }

        private static double Deg2Rad(double deg)
        {
            return deg * Math.PI / 180.0;
        }

    }


}
