namespace JwCore
{
    /// <summary>
    /// 2026年12月21日 階ごとの梁全長（mm）。合計と、梁の幅ごとの内訳。
    /// W100＝200×100、W200＝200×200（JwBeamData.WidthType。CSV の鋼材名 H-200x100／H-200x200 と同じ判定）。
    /// </summary>
    public sealed class FloorBeamLength
    {
        public double W100 { get; set; }
        public double W200 { get; set; }
        public double Total => W100 + W200;

        public static FloorBeamLength Of(IEnumerable<JwBeamData> beams)
        {
            var r = new FloorBeamLength();
            foreach (var b in beams)
            {
                if (b.WidthType == BeamWidthType.W200) r.W200 += b.Length;
                else r.W100 += b.Length;
            }
            return r;
        }
    }
}
