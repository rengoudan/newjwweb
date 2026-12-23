using JwCore;

namespace JwShapeCommon
{
    /// <summary>
    /// B/BG 统计与最终修正。
    ///
    /// 业务规则（梁符号）：
    ///   · 端部记号：B 端（含 Center）= "B"、G 端 = "G"、J 端 = "J"；两端组合规范化为 B 在前、G 在 J 前
    ///     （BB→B、GG→G、JJ 保持 JJ、GB→BG、JB→BJ、JG→GJ）。
    ///   · 芯々长 XXLength = (终点中心 − 起点中心) × 比例；以 K 柱宽度的一半为模数：
    ///     整除 → "{记号}{倍数}A"，有余数 → "{记号}{倍数}+{余数}"。
    ///   · 2026年4月18日：同一初始符号的梁按形状签名再分组；只有一种形状时去掉末尾 A，
    ///     多种形状时按组依次加后缀（含 "+" 的用 GetSuffixK，否则用 GetSuffix）。
    ///   · 2026年12月10日：初始符号算出后先与本工事的土台梁符号比对（按基准），重叠则顺延为「基准 + 土台最大尾字母的下一个」，
    ///     并以顺延后的符号为初始符号继续上面的处理（顺延的不去末尾 A，多种形状时从顺延后的字母依次往后）。详见 BeamCodeRules。
    /// </summary>
    public partial class JwFileHandle
    {
        public List<JwLinkPart> AllLinkPart = new List<JwLinkPart>();

        /// <summary>部材总数</summary>
        public int GouJianZongshu { get; set; }

        public int BBCount { get; set; }

        public int BGCount { get; set; }

        private void CountLinkParts()
        {
            GouJianZongshu = AllLinkPart.Count;
            BBCount = AllLinkPart.Count(t => t.GouJianType == GouJianType.B);
            BGCount = AllLinkPart.Count(t => t.GouJianType == GouJianType.BG);
            Log.Debug("B/BG 集計 all={All} B={B} BG={BG}", GouJianZongshu, BBCount, BGCount);
        }

        /// <summary>
        /// 修正梁的绝对位置、长度并生成梁符号。
        /// 2026年4月20日 只有是 G 或者 J 才进行修正，其他的按照实际测量值进行计算（待修改）
        /// </summary>
        private void Revision()
        {
            int module = (int)Drawing.Settings.Ktype / 2;
            var reserved = BeamCodeRules.BuildReserved(ProjectPathModel?.DodaiBeamCodes);
            foreach (var beam in Beams)
            {
                if (beam.DirectionType == BeamDirectionType.Horizontal)
                {
                    beam.AbsolutePD = Math.Round(beam.TopLeft.X, 6);
                    double span = beam.TopRight.X - beam.TopLeft.X;
                    beam.WidthScale = Math.Round(span * Drawing.Scale, 0);
                    beam.Width = Math.Round(span, 2);
                }
                else if (beam.DirectionType == BeamDirectionType.Vertical)
                {
                    beam.AbsolutePD = Math.Round(beam.BottomLeft.Y, 6);
                    double span = beam.TopLeft.Y - beam.BottomLeft.Y;
                    beam.HeightScale = Math.Round(span * Drawing.Scale, 0);
                    beam.Height = Math.Round(span, 2);
                }

                double centerToCenter = beam.EndCenter - beam.StartCenter;
                beam.XXLength = Math.Round(Math.Round(centerToCenter, 2) * Drawing.Scale, 0);
                beam.Length = Math.Max(beam.HeightScale, beam.WidthScale);
                beam.RawInitialBeamCode = InitialBeamCode(beam, module);
                beam.InitialBeamCode = BeamCodeRules.Shift(beam.RawInitialBeamCode, reserved, out var shifted);
                beam.IsDodaiShifted = shifted;
            }
            AssignBeamCodes(Beams);
        }

        private string InitialBeamCode(JwBeam beam, int module)
        {
            string prefix = NormalizePrefix(EndMark(beam.StartTelosType), EndMark(beam.EndTelosType));
            // 2026年12月10日 败方的 G 端接在 200 胜方上时，梁符号用的芯长扣减：
            // 一端是减 OneEnd（默认 50mm），两端都是减 BothEnds（默认 100mm）。两个值在「連結の設定」（BR8）里各自设置。
            // 只影响梁符号，beam.XXLength 本身不变（描画・CSV・长度不受影响）。
            int ends200 = (beam.StartTelosType == KongzuType.G && beam.StartWinnerIs200 ? 1 : 0)
                        + (beam.EndTelosType == KongzuType.G && beam.EndWinnerIs200 ? 1 : 0);
            double deduction = ends200 switch
            {
                1 => Drawing.Settings.Rules.Winner200CodeDeductionOneEnd,
                2 => Drawing.Settings.Rules.Winner200CodeDeductionBothEnds,
                _ => 0,
            };
            double codeLength = beam.XXLength - deduction;
            double rest = codeLength % module;
            int units = (int)codeLength / module;
            return rest == 0
                ? string.Format("{0}{1}A", prefix, units)
                : string.Format("{0}{1}+{2}", prefix, units, Math.Round(rest, 0));
        }

        private static string EndMark(KongzuType type) => type == KongzuType.Center ? "B" : type.ToString();

        private static string NormalizePrefix(string start, string end)
        {
            if (start == end)
            {
                return start == "J" ? "JJ" : start;
            }
            var pair = start + end;
            return pair switch
            {
                "GB" => "BG",
                "JB" => "BJ",
                "JG" => "GJ",
                _ => pair
            };
        }

        private static void AssignBeamCodes(List<JwBeam> beams) =>
            BeamCodeRules.Assign(beams, b => b.InitialBeamCode, b => b.IsDodaiShifted, b => b.GetBeamSignature(), (b, code) => b.BeamCode = code);
    }
}
