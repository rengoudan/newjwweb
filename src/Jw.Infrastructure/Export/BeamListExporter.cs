using Jw.Application.Floors;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;

namespace Jw.Infrastructure.Export;

/// <summary>梁リストの Excel。シートの構成・列・書式は旧版 ShowAllBeams.WriteBeamListExcel と同じ（「梁リスト」と「階別合計」）。</summary>
internal sealed class BeamListExporter : IBeamListExporter
{
    public byte[] Export(BeamStats stats, DateTime date)
    {
        using var wb = new XSSFWorkbook();
        var bold = wb.CreateFont();
        bold.IsBold = true;
        ICellStyle Style(string? format = null, bool isBold = false)
        {
            var s = wb.CreateCellStyle();
            s.BorderBottom = s.BorderTop = s.BorderLeft = s.BorderRight = BorderStyle.Thin;
            if (format is not null) s.DataFormat = wb.CreateDataFormat().GetFormat(format);
            if (isBold) s.SetFont(bold);
            return s;
        }
        var head = Style(isBold: true);
        head.FillForegroundColor = IndexedColors.PaleBlue.Index;
        head.FillPattern = FillPattern.SolidForeground;
        ICellStyle cell = Style(), num1 = Style("0.#"), num2 = Style("0.00"), total = Style(isBold: true), total2 = Style("0.00", true);
        var titleFont = wb.CreateFont();
        titleFont.IsBold = true;
        titleFont.FontHeightInPoints = 14;
        var title = wb.CreateCellStyle();
        title.SetFont(titleFont);

        var sheet = wb.CreateSheet("梁リスト");
        var t = sheet.CreateRow(0).CreateCell(0);
        t.SetCellValue($"梁リスト　{stats.ProjectName}");
        t.CellStyle = title;
        sheet.CreateRow(1).CreateCell(0).SetCellValue(
            $"出力日 {date:yyyy/MM/dd}　梁種類 {stats.Rows.Count}・総本数 {stats.BeamCount} 本・総長 {stats.TotalMeters:0.00} m");

        string[] headers = ["梁番号", "初期梁番号", "本数", .. stats.Floors.Select(f => f.Name), "長さ(mm)", "芯長(mm)", "総長(m)", "端部", "穴数", "状態"];
        Header(sheet.CreateRow(3), headers, head);
        var index = 4;
        foreach (var r in stats.Rows)
        {
            var w = new RowWriter(sheet.CreateRow(index++));
            w.Text(r.BeamCode, cell).Text(r.InitialBeamCode, cell).Number(r.BeamCount, cell);
            foreach (var n in r.FloorCounts)
            {
                if (n > 0) w.Number(n, cell);
                else w.Text("", cell);
            }
            w.Number(r.Length, num1).Number(r.XXLength, num1).Number(Math.Round(r.TotalMeters, 3), num2)
                .Text(r.Ends, cell).Text(r.Holes, cell).Text(r.Status, cell);
        }
        var sum = new RowWriter(sheet.CreateRow(index)).Text("合計", total).Text("", total).Number(stats.BeamCount, total);
        foreach (var f in stats.Floors) sum.Number(f.BeamCount, total);
        sum.Text("", total).Text("", total).Number(Math.Round(stats.TotalMeters, 3), total2).Text("", total).Text("", total).Text("", total);

        for (var c = 0; c < headers.Length; c++) sheet.SetColumnWidth(c, (c < 2 ? 14 : headers[c].Length > 4 ? 11 : 8) * 256);
        sheet.SetColumnWidth(headers.Length - 1, 24 * 256);
        sheet.CreateFreezePane(1, 4);

        // 階別合計（本数・梁全長）
        var byFloor = wb.CreateSheet("階別合計");
        t = byFloor.CreateRow(0).CreateCell(0);
        t.SetCellValue($"階別合計　{stats.ProjectName}");
        t.CellStyle = title;
        Header(byFloor.CreateRow(2), ["階", "本数", "梁全長(m)", "200×100(m)", "200×200(m)"], head);
        static double M(double mm) => Math.Round(mm / 1000, 3);
        index = 3;
        foreach (var f in stats.Floors)
            new RowWriter(byFloor.CreateRow(index++)).Text(f.Name, cell).Number(f.BeamCount, cell)
                .Number(M(f.Length.Total), num2).Number(M(f.Length.W100), num2).Number(M(f.Length.W200), num2);
        new RowWriter(byFloor.CreateRow(index)).Text("合計", total).Number(stats.BeamCount, total)
            .Number(M(stats.Floors.Sum(f => f.Length.Total)), total2)
            .Number(M(stats.Floors.Sum(f => f.Length.W100)), total2)
            .Number(M(stats.Floors.Sum(f => f.Length.W200)), total2);
        byFloor.SetColumnWidth(0, 16 * 256);
        byFloor.SetColumnWidth(1, 10 * 256);
        for (var c = 2; c <= 4; c++) byFloor.SetColumnWidth(c, 14 * 256);

        using var ms = new MemoryStream();
        wb.Write(ms, leaveOpen: true);
        return ms.ToArray();
    }

    private static void Header(IRow row, string[] headers, ICellStyle style)
    {
        var w = new RowWriter(row);
        foreach (var h in headers) w.Text(h, style);
    }

    private sealed class RowWriter(IRow row)
    {
        private int _column;

        public RowWriter Text(string value, ICellStyle style)
        {
            var c = row.CreateCell(_column++);
            if (value != "") c.SetCellValue(value);
            c.CellStyle = style;
            return this;
        }

        public RowWriter Number(double value, ICellStyle style)
        {
            var c = row.CreateCell(_column++);
            c.SetCellValue(value);
            c.CellStyle = style;
            return this;
        }
    }
}
