using Jw.Application.Abstractions;
using Jw.Application.Common;
using Jw.Application.Files;
using Jw.Cad.Parsing;
using Jw.Domain.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Jw.Application.Customers;

/// <summary>色分布画面で照合する解析設定の項目（表示名と線色）。</summary>
public sealed record ColorAssignment(string Setting, int Color);

/// <summary>色分布の集計結果。<see cref="Drawing"/> はブラウザの canvas 描画にそのまま渡す。</summary>
public sealed record ColorPreviewData(
    string FileName, double Scale, int LineCount, int SolidCount, int TextCount, int BlockCount,
    IReadOnlyList<JwwColorStats.ColorRow> Rows, ColorPreviewDrawing Drawing);

/// <summary>図面の範囲と、線色（文字列キー）ごとの図形（l：線、s：ソリッド、t：文字位置）。</summary>
public sealed record ColorPreviewDrawing(double MinX, double MinY, double MaxX, double MaxY, bool Empty,
    Dictionary<string, ColorPreviewGeometry> Colors);

public sealed record ColorPreviewGeometry(List<float> L, List<float[]> S, List<float> T);

/// <summary>
/// 解析前の「色分布の確認」（旧版 ColorPreviewForm）。図面を読んで線色ごとに集計するだけで、保存も解析もしない。
/// </summary>
public sealed class ColorPreviewService(IAppDbContextFactory dbFactory, ICurrentUser currentUser, IFileStore files)
{
    public const long MaxFileSize = 50L * 1024 * 1024;

    /// <summary>解析設定画面から：選んだ図面を一時ファイルに書いて集計する（ファイルは残さない）。</summary>
    public async Task<ColorPreviewData> AnalyzeUploadAsync(Stream content, string fileName, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Customers.View);
        if (!string.Equals(Path.GetExtension(fileName), ".jww", StringComparison.OrdinalIgnoreCase))
            throw new AppException("JW_CAD の図面ファイル（.jww）を選択してください。");

        var temp = Path.Combine(Path.GetTempPath(), $"jw-color-{Guid.NewGuid():N}.jww");
        try
        {
            await using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                await content.CopyToAsync(fs, ct);
            if (new FileInfo(temp).Length == 0) throw new AppException("ファイルが空です。");
            return await ReadAsync(temp, Path.GetFileName(fileName));
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { }
        }
    }

    /// <summary>取り込み画面から：アップロード済みの図面を集計する。</summary>
    public async Task<ColorPreviewData> AnalyzeStoredAsync(Guid fileId, CancellationToken ct = default)
    {
        currentUser.Require(Permissions.Projects.Import);
        await using var db = await dbFactory.CreateAsync(ct);
        var file = await db.StoredFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fileId, ct) ?? throw new NotFoundException("ファイル");
        return await ReadAsync(files.GetFullPath(file.StorageKey), file.FileName);
    }

    private static async Task<ColorPreviewData> ReadAsync(string path, string fileName)
    {
        JwwColorStats stats;
        try
        {
            stats = await Task.Run(() => JwwColorStats.Read(path));
        }
        catch (Exception ex) when (ex is not AppException)
        {
            throw new AppException("図面を読み込めませんでした。JW_CAD の図面ファイルか確認してください。");
        }
        return new ColorPreviewData(fileName, stats.Scale, stats.LineCount, stats.SolidCount, stats.TextCount, stats.BlockCount,
            stats.ByColor(), BuildDrawing(stats));
    }

    /// <summary>図面の線色ごとの図形を、canvas 描画用の形にする（色分布の確認・自動解析の過程の表示で共通）。</summary>
    public static ColorPreviewDrawing BuildDrawing(JwwColorStats stats)
    {
        var colors = stats.Geometry.ToDictionary(kv => kv.Key.ToString(), kv => new ColorPreviewGeometry(kv.Value.L, kv.Value.S, kv.Value.T));
        return stats.IsEmpty
            ? new ColorPreviewDrawing(0, 0, 0, 0, true, colors)
            : new ColorPreviewDrawing(stats.MinX, stats.MinY, stats.MaxX, stats.MaxY, false, colors);
    }
}
