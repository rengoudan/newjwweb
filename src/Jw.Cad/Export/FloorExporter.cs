using System.Text;
using JwCore;
using JwShapeCommon;

namespace Jw.Cad.Export;

/// <summary>出力ファイル（ファイル名と内容）。</summary>
public sealed record ExportFile(string FileName, byte[] Content);

/// <summary>梁 1 本の出力の種類（旧版 NewJwBeamForm の JW 図・CSV）。</summary>
public enum BeamExportKind
{
    Jw,
    Csv,
}

public enum FloorExportKind
{
    /// <summary>梁 JW 図（梁番号ごとに 1 ファイル）。</summary>
    BeamJw,
    /// <summary>番付図（上）：上F孔伏図。</summary>
    TopPlan,
    /// <summary>番付図（下）：下F孔伏図。</summary>
    BottomPlan,
    /// <summary>ブレース施工図。</summary>
    BracePlan,
    /// <summary>梁製造 CSV。</summary>
    BeamCsv,
    /// <summary>金物伏図（梁の伏図に B・BG 金物を赤で重ねた図）。</summary>
    KanamonoPlan,
}

/// <summary>
/// 階データから各種ファイルを作る（旧版 NewProjectMainPage の SaveSubBeamsTo / SaveSubTopCanvasTo / SaveSubBottomCanvasTo /
/// SaveSubCanvasLinesTo / ExportCsv と同じ処理）。フォルダ選択や書き込み先の決定は呼び出し側（Web）が行う。
/// </summary>
public static class FloorExporter
{
    private static readonly string TemplateDir = Path.Combine(AppContext.BaseDirectory, "Templates");

    /// <summary>CSV は旧版と同じく Shift-JIS で書き出す（加工機側の読み込み形式）。</summary>
    private static readonly Encoding ShiftJis = CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    /// <param name="parseSettings">该层导入时的解析设定（旧版用的是“最后一次解析”留在静态变量里的设定）。</param>
    public static IReadOnlyList<ExportFile> Export(JwProjectSubData floor, FloorExportKind kind, ExportSettings settings, ParseSettings? parseSettings = null)
    {
        return ExportCore(floor, kind, settings, parseSettings);
    }

    /// <summary>
    /// 梁 1 本分の加工 CSV（旧版の梁画面の CSV 欄と同じ <c>JwBeam.ToProcessCsv()</c>）。3D 表示はこの CSV から描く。
    /// 梁がない、または CSV 対象外の梁なら null。
    /// </summary>
    public static string? BeamProcessCsv(JwProjectSubData floor, string beamId, ExportSettings settings, ParseSettings? parseSettings = null)
    {
        var beam = floor.DataToCanvas(settings, parseSettings).Beams.FirstOrDefault(b => b.Id == beamId);
        return beam is { HasCsv: true } ? beam.ToProcessCsv() : null;
    }

    /// <summary>梁 1 本の出力（旧版 NewJwBeamForm の「JW 図」「CSV」ボタン）。梁が無ければ null。</summary>
    public static ExportFile? ExportBeam(JwProjectSubData floor, string beamId, BeamExportKind kind, ExportSettings settings, ParseSettings? parseSettings = null)
    {
        var beam = floor.DataToCanvas(settings, parseSettings).Beams.FirstOrDefault(b => b.Id == beamId);
        if (beam is null) return null;
        switch (kind)
        {
            case BeamExportKind.Jw:
            {
                // 旧版：梁の単体図（DrawToJwwwSingle）を、階と同じ縮尺のテンプレートで書き出す
                var datas = beam.DrawToJwwwSingle();
                if (datas.Count == 0) throw new InvalidOperationException("梁の図がありません。");
                return WriteJww(floor, $"{beam.BeamCode}.jww", datas);
            }
            case BeamExportKind.Csv:
            {
                // 旧版 ExportCsv：加工機用の CSV（Shift-JIS）。階名・連番 1 は梁画面と同じ
                if (!beam.HasCsv) throw new InvalidOperationException("CSV に出力しない梁です（CSV 出力を有効にしてください）。");
                var csv = beam.ToProcessCsv(floor.FloorName ?? "", "", 1);
                if (string.IsNullOrEmpty(csv)) throw new InvalidOperationException("CSV に出力する内容がありません。");
                return new ExportFile($"{beam.BeamCode}-3015-2.csv", ShiftJis.GetBytes(csv));
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private static IReadOnlyList<ExportFile> ExportCore(JwProjectSubData floor, FloorExportKind kind, ExportSettings settings, ParseSettings? parseSettings)
    {
        var canvas = floor.DataToCanvas(settings, parseSettings);
        return kind switch
        {
            FloorExportKind.BeamJw => BeamJw(floor, canvas),
            FloorExportKind.TopPlan => [WriteJww(floor, $"{floor.FloorName} 上F孔伏図.jww", Bind(canvas).DrawShigong(true))],
            FloorExportKind.BottomPlan => [WriteJww(floor, $"{floor.FloorName} 下F孔伏図.jww", Bind(canvas).DrawShigong(false))],
            FloorExportKind.BracePlan => floor.JwLianjieDatas.Count == 0
                ? throw new InvalidOperationException("この階にはブレースデータがありません。")
                : [WriteJww(floor, $"{floor.FloorName}_ブレース施工図.jww", Bind(canvas).DrawLinesToJww())],
            FloorExportKind.BeamCsv => [BeamCsv(floor, canvas)],
            // 旧版と同じく、孔伏図用の BindDrawOtherEvent は呼ばない
            FloorExportKind.KanamonoPlan => canvas.Beams.Count == 0
                ? throw new InvalidOperationException("この階には梁がありません。")
                : [WriteJww(floor, $"{floor.FloorName}_金物伏図.jww", canvas.DrawKanamonoToJww())],
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    /// <summary>
    /// 複数階の CSV 用：連番を start から付けて梁のブロックを作る（withHeader = false ならファイル頭を付けない）。
    /// next は次の番号。1 本も出力しなければ next == start。
    /// </summary>
    public static string BeamCsvText(JwProjectSubData floor, ExportSettings settings, ParseSettings? parseSettings, int start, bool withHeader, out int next)
    {
        next = start;
        if (floor.JwBeamDatas.Count == 0) return "";
        var canvas = floor.DataToCanvas(settings, parseSettings);
        return canvas.Beams.Count == 0 ? "" : canvas.ToProcessCsv(start, withHeader, out next);
    }

    /// <summary>CSV の文字列をファイルの内容にする（Shift-JIS）。</summary>
    public static byte[] CsvBytes(string csv) => ShiftJis.GetBytes(csv);

    /// <summary>
    /// 出力に失敗した理由。梁の中心点・連結の元の端点を保存していなかった頃に解析した階は図に戻せない（NullReferenceException）ので、対処がわかる文にする。
    /// </summary>
    public static string ErrorText(JwProjectSubData floor, Exception ex) =>
        ex is NullReferenceException
        && (floor.JwBeamDatas.Any(b => b.CenterPoint == null) || floor.JwLianjieDatas.Any(l => l.StartOriginal == null || l.EndOriginal == null))
            ? "古いバージョンで解析したデータのため表示・出力できません（図面を取り込み直してください）"
            : ex.Message;

    private static JwCanvas Bind(JwCanvas canvas)
    {
        canvas.BindDrawOtherEvent();
        return canvas;
    }

    private static List<ExportFile> BeamJw(JwProjectSubData floor, JwCanvas canvas)
    {
        var files = new List<ExportFile>();
        foreach (var g in canvas.Beams.GroupBy(t => t.BeamCode))
        {
            var count = g.Count();
            var name = $"{g.Key}{(count > 1 ? $"({count})" : "")}.jww";
            var draw = new NewJwBeamJwDraw(g.First());
            draw.CreateBeam();
            if (draw.Sens.Count > 0) files.Add(WriteJww(floor, name, draw.Datas));
        }
        return files;
    }

    private static ExportFile BeamCsv(JwProjectSubData floor, JwCanvas canvas)
    {
        if (canvas.Beams.Count == 0) throw new InvalidOperationException("この階には梁がありません。");
        var csv = canvas.ToProcessCsv();
        if (string.IsNullOrEmpty(csv)) throw new InvalidOperationException("CSV に出力する梁がありません。");
        return new ExportFile($"{floor.FloorName}-3015-2.csv", ShiftJis.GetBytes(csv));
    }

    /// <summary>テンプレート（縮尺ごと）のヘッダーを使って JW 図面を書き出し、内容を返す。</summary>
    private static ExportFile WriteJww(JwProjectSubData floor, string fileName, IEnumerable<JwwHelper.JwwData> datas)
    {
        var template = Path.Combine(TemplateDir, $"template{floor.Biaochi}.jww");
        if (!File.Exists(template))
            throw new InvalidOperationException($"縮尺 1/{floor.Biaochi} の図面テンプレートがありません（対応：1/100・1/150・1/200）。");

        var temp = Path.Combine(Path.GetTempPath(), $"jw-export-{Guid.NewGuid():N}.jww");
        try
        {
            using var writer = new JwwHelper.JwwWriter();
            writer.InitHeader(template);
            foreach (var d in datas) writer.AddData(d);
            writer.Write(temp);
            return new ExportFile(SafeName(fileName), File.ReadAllBytes(temp));
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { }
        }
    }

    private static string SafeName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}
