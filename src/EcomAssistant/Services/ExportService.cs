using EcomAssistant.Data.Models;
using OfficeOpenXml;
using System.IO;

namespace EcomAssistant.Services;

public class ExportService
{
    public string ExportLinks(List<ProductLink> links, string exportDir)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        var fileName = $"选品导出_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
        var filePath = Path.Combine(exportDir, fileName);

        using var package = new ExcelPackage();
        var ws = package.Workbook.Worksheets.Add("选品链接");

        var headers = new[] { "序号", "原始链接", "平台", "商品ID", "类目", "上架状态", "录入人", "录入日期", "上架日期" };
        for (int i = 0; i < headers.Length; i++)
            ws.Cells[1, i + 1].Value = headers[i];

        using var headerRange = ws.Cells[1, 1, 1, headers.Length];
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
        headerRange.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);

        for (int row = 0; row < links.Count; row++)
        {
            var link = links[row];
            ws.Cells[row + 2, 1].Value = row + 1;
            ws.Cells[row + 2, 2].Value = link.UrlRaw;
            ws.Cells[row + 2, 3].Value = link.Platform;
            ws.Cells[row + 2, 4].Value = link.ProductId;
            ws.Cells[row + 2, 5].Value = link.CategoryName;
            ws.Cells[row + 2, 6].Value = link.StatusDisplay;
            ws.Cells[row + 2, 7].Value = link.Operator;
            ws.Cells[row + 2, 8].Value = link.CreatedAt;
            ws.Cells[row + 2, 9].Value = link.ListedAt;
        }

        ws.Cells.AutoFitColumns();
        package.SaveAs(new FileInfo(filePath));
        return filePath;
    }
}
