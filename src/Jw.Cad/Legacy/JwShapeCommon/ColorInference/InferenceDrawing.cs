using JwwHelper;

namespace JwShapeCommon.ColorInference;

public readonly record struct CPoint(double X, double Y)
{
    public static CPoint operator -(CPoint a, CPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static CPoint operator +(CPoint a, CPoint b) => new(a.X + b.X, a.Y + b.Y);
    public double Len => Math.Sqrt(X * X + Y * Y);
}

public sealed record CSegment(CPoint A, CPoint B, int Color, bool InBlock)
{
    public double Len => (B - A).Len;
    public bool IsH => Math.Abs(A.Y - B.Y) < 1e-6 * Math.Max(1, Len) + 1e-6;
    public bool IsV => Math.Abs(A.X - B.X) < 1e-6 * Math.Max(1, Len) + 1e-6;
    public CPoint Mid => new((A.X + B.X) / 2, (A.Y + B.Y) / 2);
}

public sealed record CSolid(CPoint[] Pts, int Color, bool InBlock)
{
    /// <summary>jww の solid は 4 点。2 点が重なっていれば三角形。</summary>
    public bool IsTriangle => Distinct().Length == 3;
    public CPoint[] Distinct()
    {
        var r = new List<CPoint>();
        foreach (var p in Pts) if (!r.Any(q => (q - p).Len < 1e-6)) r.Add(p);
        return r.ToArray();
    }
    public double MinX => Pts.Min(p => p.X); public double MaxX => Pts.Max(p => p.X);
    public double MinY => Pts.Min(p => p.Y); public double MaxY => Pts.Max(p => p.Y);
    public double Size => Math.Max(MaxX - MinX, MaxY - MinY);
    public CPoint Center => new((MinX + MaxX) / 2, (MinY + MaxY) / 2);
}

public sealed record CText(CPoint At, string Text, int Color);

/// <summary>
/// 色の推定用に jww を読み、ブロック参照も配置位置に展開した図元一覧（読み取りのみ。色設定・解析処理には依存しない）。
/// ブロックは解析と同じ式（回転 → 倍率 → 基準点へ平行移動）で展開する。
/// </summary>
public sealed class InferenceDrawing
{
    public string Path = "";
    public double Scale;
    public List<CSegment> Sens = new();
    public List<CSolid> Solids = new();
    public List<CText> Mojis = new();
    public int BlockRefs;

    public static InferenceDrawing Read(string path)
    {
        var d = new InferenceDrawing { Path = path };
        using var reader = new JwwReader();
        reader.Read(path, r =>
        {
            d.Scale = r.Header.m_adScale[0];
            // ネイティブのメモリはコールバックの間だけ有効なので、ここで全部コピーする
            var defs = new Dictionary<int, List<JwwData>>();
            foreach (var def in r.DataListList)
            {
                var list = new List<JwwData>();
                def.EnumerateDataList(x => { list.Add(x); return true; });
                defs[def.m_nNumber] = list;
            }
            foreach (var x in r.DataList) d.Add(x, defs, p => p, false, 0);
        });
        return d;
    }

    private void Add(JwwData x, Dictionary<int, List<JwwData>> defs, Func<CPoint, CPoint> tf, bool inBlock, int depth)
    {
        switch (x)
        {
            case JwwSen s:
                Sens.Add(new CSegment(tf(new CPoint(s.m_start_x, s.m_start_y)), tf(new CPoint(s.m_end_x, s.m_end_y)), s.m_nPenColor, inBlock));
                break;
            case JwwSolid s:
                Solids.Add(new CSolid(new[]
                {
                    new CPoint(s.m_start_x, s.m_start_y), new CPoint(s.m_end_x, s.m_end_y),
                    new CPoint(s.m_DPoint2_x, s.m_DPoint2_y), new CPoint(s.m_DPoint3_x, s.m_DPoint3_y),
                }.Select(tf).ToArray(), s.m_nPenColor, inBlock));
                break;
            case JwwMoji m:
                Mojis.Add(new CText(tf(new CPoint(m.m_start_x, m.m_start_y)), m.m_string ?? "", m.m_nPenColor));
                break;
            case JwwBlock b:
                if (!inBlock) BlockRefs++;
                if (depth > 8 || !defs.TryGetValue(b.m_nNumber, out var items)) break; // 循環参照の保険
                double cos = Math.Cos(b.m_radKaitenKaku), sin = Math.Sin(b.m_radKaitenKaku);
                double sx = b.m_dBairitsuX, sy = b.m_dBairitsuY, ox = b.m_DPKijunTen_x, oy = b.m_DPKijunTen_y;
                Func<CPoint, CPoint> local = p => tf(new CPoint((p.X * cos - p.Y * sin) * sx + ox, (p.X * sin + p.Y * cos) * sy + oy));
                foreach (var it in items) Add(it, defs, local, true, depth + 1);
                break;
        }
    }
}
