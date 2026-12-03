namespace JwShapeCommon.ColorInference;

/// <summary>
/// 図面の「画法の指紋」：色ごとの図元の使い方と、色ごとの用途の根拠（JwwColorInference.Support）を並べたベクトル
/// （旧版 jwtest の StyleProfiles.cs の DrawingFingerprint を移植）。
/// 同じ設計事務所・同じ作図者の図面は色の使い分けがほぼ同じになるので、指紋のコサイン類似度で「同じ画法か」を判定する。
///   色 lc0～lc14 × [水平垂直線, 斜線, ソリッド, 文字, 梁, 柱, 切断, 下階柱, 連結の根拠] = 135 次元。値は log(1 + 件数)。
/// </summary>
public static class DrawingFingerprint
{
    static readonly string[] Roles = { ColorRoles.Beam, ColorRoles.Pillar, ColorRoles.Cutting, ColorRoles.DownPillar, ColorRoles.Lianjie };
    const int Kinds = 4;

    public static int Length => (JwwColorInference.MaxColor - JwwColorInference.MinColor + 1) * (Kinds + Roles.Length);

    public static double[] Of(JwwColorInference inference)
    {
        var d = inference.Drawing;
        int per = Kinds + Roles.Length;
        var v = new double[Length];
        int Index(int color, int k) => (color - JwwColorInference.MinColor) * per + k;
        bool InRange(int c) => c >= JwwColorInference.MinColor && c <= JwwColorInference.MaxColor;
        foreach (var s in d.Sens) if (InRange(s.Color)) v[Index(s.Color, s.IsH || s.IsV ? 0 : 1)]++;
        foreach (var s in d.Solids) if (InRange(s.Color)) v[Index(s.Color, 2)]++;
        foreach (var m in d.Mojis) if (InRange(m.Color)) v[Index(m.Color, 3)]++;
        for (int c = JwwColorInference.MinColor; c <= JwwColorInference.MaxColor; c++)
            for (int r = 0; r < Roles.Length; r++)
                v[Index(c, Kinds + r)] = inference.SupportOf(Roles[r], c);
        for (int i = 0; i < v.Length; i++) v[i] = Math.Log(1 + v[i]);
        return v;
    }

    /// <summary>コサイン類似度（0～1。長さが違う・空なら 0）。</summary>
    public static double Similarity(double[] a, double[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        double dot = 0, na = 0, nb = 0;
        for (int i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        return na <= 0 || nb <= 0 ? 0 : dot / Math.Sqrt(na * nb);
    }
}
