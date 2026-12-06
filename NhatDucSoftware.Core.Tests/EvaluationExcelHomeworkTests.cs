using ClosedXML.Excel;
using NhatDucSoftware.Core.Models;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Core.Tests;

public class EvaluationExcelHomeworkTests
{
    [Fact]
    public void Export_AddsHomeworkDetailWithClassAverage()
    {
        var path = Path.Combine(Path.GetTempPath(), $"eval_test_{Guid.NewGuid():N}.xlsx");
        var homework = new List<HomeworkMonthlyScore>
        {
            new() { ClassId = 1, ClassName = "TA5", Title = "Unit 4", AssignedOn = new DateTime(2026, 12, 1), Score = 8m },
            new() { ClassId = 1, ClassName = "TA5", Title = "Unit 5", AssignedOn = new DateTime(2026, 12, 8), Score = null },
            new() { ClassId = 1, ClassName = "TA5", Title = "Speaking", AssignedOn = new DateTime(2026, 12, 15), Score = 9m }
        };

        try
        {
            new ExcelExportService().ExportStudentEvaluationsByMonthToExcel(
                "Học viên A", 2026, 12,
                new List<StudentEvaluationRow> { new() { Lop = "TA5", Diem = "8.5", NhanXet = "Tốt" } },
                path, homework);

            using var workbook = new XLWorkbook(path);
            var sheet = workbook.Worksheet(1);
            var cells = sheet.CellsUsed().Select(c => c.GetFormattedString()).ToList();

            Assert.Contains("Chi tiết điểm bài tập trong tháng", cells);
            Assert.Contains("Chưa nộp", cells);
            Assert.Contains("2/3 bài đã chấm", cells);

            var avgRow = sheet.RowsUsed().First(r => r.Cell(2).GetString() == "Điểm TB");
            Assert.Equal(8.5m, avgRow.Cell(3).GetValue<decimal>());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
