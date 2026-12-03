using JwwHelper;

namespace Jw.Cad.Parsing;

/// <summary>
/// 瑙ｆ瀽鍓嶃伄銆岃壊鍒嗗竷銇⒑瑾嶃€嶇敤锛堟棫鐗?RGBControls/Classes/JwwColorStats锛夈€?/// jww 銈掕銇裤€佺窔銉汇偨銉儍銉夈兓鏂囧瓧銈掔窔鑹层仈銇ㄣ伀闆嗚▓銇欍倠锛堣銇垮彇銈娿伄銇裤€傝В鏋愬嚘鐞嗐兓瑷畾銇伅闁笌銇椼仾銇勶級銆?/// 銉栥儹銉冦偗銇В鏋愩仺鍚屻仒寮忥紙鍥炶虎 鈫?鍊嶇巼 鈫?鍩烘簴鐐广伕骞宠绉诲嫊锛夈仹閰嶇疆浣嶇疆銇睍闁嬨仚銈嬨€?/// 鍥冲舰銇窔鑹层仈銇ㄣ伀銇俱仺銈併€併儢銉┿偊銈躲伄 canvas 銇с仢銇伨銇炬弿銇戙倠銈堛亞搴ф銈掑钩鍧︺仾閰嶅垪銇ф寔銇ゃ€?/// </summary>
public sealed class JwwColorStats
{
    public sealed record ColorRow(int Color, int Lines, int Solids, int Texts, int BlockItems)
    {
        public int Total => Lines + Solids + Texts;
    }

    /// <summary>1 銇ゃ伄绶氳壊銇洺褰€侺锛氱窔锛坸1,y1,x2,y2 銇拱銈婅繑銇楋級銆丼锛氥偨銉儍銉夛紙澶氳褰仈銇ㄣ伄 x,y 鍒楋級銆乀锛氭枃瀛椼伄浣嶇疆锛坸,y 銇拱銈婅繑銇楋級銆?/summary>
    public sealed class ColorGeometry
    {
        public List<float> L { get; } = new();
        public List<float[]> S { get; } = new();
        public List<float> T { get; } = new();
    }

    public double Scale { get; private set; }
    public int BlockCount { get; private set; }
    public int LineCount { get; private set; }
    public int SolidCount { get; private set; }
    public int TextCount { get; private set; }
    public double MinX { get; private set; } = double.MaxValue;
    public double MinY { get; private set; } = double.MaxValue;
    public double MaxX { get; private set; } = double.MinValue;
    public double MaxY { get; private set; } = double.MinValue;
    public bool IsEmpty => MinX > MaxX;

    /// <summary>绶氳壊 鈫?鍥冲舰銆?/summary>
    public Dictionary<int, ColorGeometry> Geometry { get; } = new();

    private readonly Dictionary<int, (int Lines, int Solids, int Texts, int Block)> _counts = new();

    /// <summary>绶氳壊銇斻仺銇泦瑷堬紙浠舵暟銇銇勯爢锛夈€?/summary>
    public List<ColorRow> ByColor() =>
        _counts.Select(kv => new ColorRow(kv.Key, kv.Value.Lines, kv.Value.Solids, kv.Value.Texts, kv.Value.Block))
            .OrderByDescending(r => r.Total).ThenBy(r => r.Color).ToList();

    public static JwwColorStats Read(string path)
    {
        var stats = new JwwColorStats();
        // 鍘熺敓 JwwHelper 銇潪銈广儸銉冦儔銈汇兗銉曪紙JwwNative 鍙傜収锛?        lock (JwShapeCommon.JwwNative.Sync)
        {
            using var reader = new JwwReader();
            reader.Read(path, r => stats.Collect(r));
        }
        return stats;
    }

    // 鈹€鈹€ 瑾伩杈笺伩 鈹€鈹€

    private readonly record struct P(double X, double Y);
    private sealed record DefLine(int Color, P A, P B);
    private sealed record DefSolid(int Color, P[] Points);

    private sealed class Def
    {
        public readonly List<DefLine> Lines = new();
        public readonly List<DefSolid> Solids = new();
        public readonly List<(int Number, Func<P, P> Tf)> Refs = new();
    }

    private static Func<P, P> Transform(JwwBlock b)
    {
        double a = b.m_radKaitenKaku, sx = b.m_dBairitsuX, sy = b.m_dBairitsuY, ox = b.m_DPKijunTen_x, oy = b.m_DPKijunTen_y;
        double cos = Math.Cos(a), sin = Math.Sin(a);
        return p => new P((p.X * cos - p.Y * sin) * sx + ox, (p.X * sin + p.Y * cos) * sy + oy);
    }

    private static P[] SolidPoints(JwwSolid s)
    {
        var pts = new List<P> { new(s.m_start_x, s.m_start_y), new(s.m_end_x, s.m_end_y), new(s.m_DPoint2_x, s.m_DPoint2_y) };
        if (s.m_DPoint2_x != s.m_DPoint3_x || s.m_DPoint2_y != s.m_DPoint3_y) pts.Add(new(s.m_DPoint3_x, s.m_DPoint3_y));
        return pts.ToArray();
    }

    private void Collect(JwwReader r)
    {
        Scale = r.Header.m_adScale[0];

        // 銉栥儹銉冦偗瀹氱京锛堛儘銈ゃ儐銈ｃ儢銇儭銉儶銇偝銉笺儷銉愩儍銈伄闁撱仩銇戞湁鍔广仾銇仹銆併亾銇撱仹鍊ゃ倰銈炽償銉笺仚銈嬶級
        var defs = new Dictionary<int, Def>();
        foreach (var dl in r.DataListList)
        {
            var def = new Def();
            defs[dl.m_nNumber] = def;
            dl.EnumerateDataList(d =>
            {
                switch (d)
                {
                    case JwwSen s:
                        def.Lines.Add(new DefLine(s.m_nPenColor, new(s.m_start_x, s.m_start_y), new(s.m_end_x, s.m_end_y)));
                        break;
                    case JwwSolid so:
                        def.Solids.Add(new DefSolid(so.m_nPenColor, SolidPoints(so)));
                        break;
                    case JwwBlock b:
                        def.Refs.Add((b.m_nNumber, Transform(b)));
                        break;
                }
                return true;
            });
        }

        foreach (var d in r.DataList)
        {
            switch (d)
            {
                case JwwSen s:
                    AddLine(s.m_nPenColor, new(s.m_start_x, s.m_start_y), new(s.m_end_x, s.m_end_y), false);
                    break;
                case JwwSolid so:
                    AddSolid(so.m_nPenColor, SolidPoints(so), false);
                    break;
                case JwwMoji m:
                    AddText(m.m_nPenColor, new(m.m_start_x, m.m_start_y));
                    break;
                case JwwBlock b:
                    BlockCount++;
                    Expand(defs, b.m_nNumber, Transform(b), 0);
                    break;
            }
        }
    }

    private void Expand(Dictionary<int, Def> defs, int number, Func<P, P> tf, int depth)
    {
        if (depth > 8 || !defs.TryGetValue(number, out var def)) return; // 寰挵鍙傜収銇繚闄?        foreach (var l in def.Lines) AddLine(l.Color, tf(l.A), tf(l.B), true);
        foreach (var s in def.Solids) AddSolid(s.Color, s.Points.Select(tf).ToArray(), true);
        foreach (var (n, inner) in def.Refs) Expand(defs, n, p => tf(inner(p)), depth + 1);
    }

    private ColorGeometry Geo(int color) => Geometry.TryGetValue(color, out var g) ? g : (Geometry[color] = new ColorGeometry());

    private void Count(int color, int lines, int solids, int texts, bool inBlock)
    {
        var c = _counts.GetValueOrDefault(color);
        _counts[color] = (c.Lines + lines, c.Solids + solids, c.Texts + texts, c.Block + (inBlock ? 1 : 0));
    }

    private bool Bound(P p)
    {
        if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) return false;
        if (p.X < MinX) MinX = p.X;
        if (p.Y < MinY) MinY = p.Y;
        if (p.X > MaxX) MaxX = p.X;
        if (p.Y > MaxY) MaxY = p.Y;
        return true;
    }

    private void AddLine(int color, P a, P b, bool inBlock)
    {
        LineCount++;
        Count(color, 1, 0, 0, inBlock);
        if (Bound(a) & Bound(b)) Geo(color).L.AddRange([(float)a.X, (float)a.Y, (float)b.X, (float)b.Y]);
    }

    private void AddSolid(int color, P[] pts, bool inBlock)
    {
        SolidCount++;
        Count(color, 0, 1, 0, inBlock);
        if (pts.Length < 3 || !pts.All(Bound)) return;
        Geo(color).S.Add(pts.SelectMany(p => new[] { (float)p.X, (float)p.Y }).ToArray());
    }

    private void AddText(int color, P at)
    {
        TextCount++;
        Count(color, 0, 0, 1, false);
        if (Bound(at)) Geo(color).T.AddRange([(float)at.X, (float)at.Y]);
    }
}
