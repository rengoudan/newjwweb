using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>
/// 回归用例（tools/Regression/cases.json 的一项）。新旧两端共用。
/// Settings 为 null 表示自动解析（与旧版“打开图纸就解析”、顧客没有保存解析設定时相同）。
/// </summary>
public sealed class RegressionCase
{
    public string Name { get; set; } = "";
    /// <summary>drawings 目录下的文件名。</summary>
    public string Drawing { get; set; } = "";
    /// <summary>图纸的 SHA-256。图纸不进仓库，用它确认拿到的是同一份文件。</summary>
    public string Sha256 { get; set; } = "";
    public string Note { get; set; } = "";
    public RegressionSettings Settings { get; set; }
    public RegressionOptions Options { get; set; } = new();

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, // 拼错的项目名不能悄悄忽略
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static List<RegressionCase> Load(string path) =>
        JsonSerializer.Deserialize<List<RegressionCase>>(File.ReadAllText(path), Json);

    public string FindDrawing(string dir)
    {
        var path = Path.Combine(dir, Drawing);
        if (!File.Exists(path)) throw new FileNotFoundException($"図面がありません：{path}");
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
        if (!hash.Equals(Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"図面の内容が cases.json と違います：{path}（{hash}）");
        return path;
    }
}

/// <summary>解析设定。线色、线种为 JW_CAD 番号（-1＝未设定），枚举用旧版的数值。</summary>
public sealed class RegressionSettings
{
    public int Beam { get; set; } = -1;
    public int BeamText { get; set; } = -1;
    public int Pillar { get; set; } = -1;
    public int PillarPenStyle { get; set; } = -1;
    public int PillarMethod { get; set; }
    public int Split { get; set; } = -1;
    public int SplitPenStyle { get; set; } = -1;
    public int SplitMethod { get; set; }
    public double Near { get; set; } = 5;
    public int DownPillar { get; set; } = -1;
    public int Brace { get; set; } = -1;
    public int BraceMethod { get; set; }
    public int BraceComponent { get; set; }
    public int AddedHole { get; set; } = -1;
    public int KType { get; set; } = 900;
}

/// <summary>解析、输出的其他选项。默认值＝旧版的默认值（孔径用旧版安装环境实际配置的 17.5）。</summary>
public sealed class RegressionOptions
{
    public bool MinimalStrategy { get; set; }
    public bool ExcludeDegenerateRectangles { get; set; }
    public double HoleDiameter { get; set; } = 17.5;
    public double CsvYAdjust { get; set; }
    public bool CsvAllowDecimal { get; set; } = true;
    /// <summary>土台梁符号（解析时顺延用）。</summary>
    public List<string> DodaiBeamCodes { get; set; } = [];
}

/// <summary>旧版一次解析的条件与实际采用的设定（基准目录的 case.json）。</summary>
public sealed class BaselineInfo
{
    public RegressionCase Case { get; set; }
    public bool Auto { get; set; }
    /// <summary>实际采用的设定（自动解析时为试行后采用的值，KType 为判定结果）。</summary>
    public RegressionSettings Used { get; set; }
    public string Error { get; set; }
}
