using System.ComponentModel;
using ModelContextProtocol.Server;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Mcp.Tools;

[McpServerToolType]
public sealed class ReportTools(ReportService reports, PaymentService payments)
{
    [McpServerTool(Name = "get_report", ReadOnly = true)]
    [Description("Báo cáo tài chính & hoạt động (như trang Báo cáo). "
        + "Không có month: tổng năm và bảng theo từng tháng (học phí theo điểm danh sau giảm, tiền đã thu, chi lương, chi khác, chênh lệch). "
        + "Có month: số liệu tháng đó, kèm chi lương từng giáo viên, học phí từng lớp, tình hình thu/nợ và học viên tiêu biểu.")]
    public object GetReport(
        [Description("Năm. Bỏ trống = năm hiện tại.")] int? year = null,
        [Description("Tháng 1–12. Bỏ trống = cả năm.")] int? month = null) => ToolRunner.Run<object>(() =>
    {
        var y = year ?? VietnamDate.Today.Year;
        ToolRunner.ResolveMonth(y, month ?? 1); // chỉ để kiểm tra năm/tháng hợp lệ

        var overall = reports.GetSummary();
        var tuition = reports.GetTuitionEarnedByMonth(y);
        var collected = reports.GetRevenueByMonth(y);
        var salary = reports.GetExpenseByMonth(y);
        var manual = reports.GetManualExpenseByMonth(y);

        object MonthRow(int m)
        {
            var earned = tuition.First(x => x.Month == m).Amount;
            var cash = collected.First(x => x.Month == m).TotalRevenue;
            var pay = salary.First(x => x.Month == m).Amount;
            var other = manual.First(x => x.Month == m).Amount;
            return new
            {
                Month = m,
                TuitionEarned = earned,
                Collected = cash,
                SalaryExpense = pay,
                OtherExpense = other,
                TotalExpense = pay + other,
                Net = earned - pay - other
            };
        }

        var currentTotals = new
        {
            overall.TotalStudents,
            overall.ActiveClasses,
            AllTimeCollected = overall.TotalRevenue
        };

        if (month is not int mm)
        {
            var earned = tuition.Sum(x => x.Amount);
            var pay = salary.Sum(x => x.Amount);
            var other = manual.Sum(x => x.Amount);
            return new
            {
                Year = y,
                Overall = currentTotals,
                YearTotals = new
                {
                    TuitionEarned = earned,
                    Collected = collected.Sum(x => x.TotalRevenue),
                    SalaryExpense = pay,
                    OtherExpense = other,
                    TotalExpense = pay + other,
                    Net = earned - pay - other
                },
                Months = Enumerable.Range(1, 12).Select(MonthRow).ToList(),
                Glossary = Glossary
            };
        }

        var paymentSummary = payments.LoadMonthBatch(0, mm, y).Summary;
        var diligent = reports.GetMostDiligentStudent(y, mm);
        var top = reports.GetTopAchievementStudent(y, mm);
        return new
        {
            Year = y,
            Month = mm,
            Overall = currentTotals,
            MonthTotals = MonthRow(mm),
            TuitionCollection = new
            {
                paymentSummary.TotalDue,
                paymentSummary.TotalPaid,
                paymentSummary.TotalRemaining,
                paymentSummary.TotalCarryOver
            },
            SalaryByTeacher = reports.GetTeacherExpenseDetail(y, mm)
                .Select(t => new { t.TeacherId, t.TeacherName, Amount = t.TotalAmount }),
            TuitionByClass = reports.GetClassTuitionDetail(y, mm)
                .OrderByDescending(c => c.TotalAmount)
                .Select(c => new { c.ClassId, c.ClassName, Amount = c.TotalAmount }),
            MostDiligentStudent = diligent is null ? null : new { diligent.StudentId, diligent.StudentName, diligent.ValueLabel },
            TopAchievementStudent = top is null ? null : new { top.StudentId, top.StudentName, top.ValueLabel },
            Glossary = Glossary
        };
    });

    private static readonly object Glossary = new
    {
        TuitionEarned = "Học phí phát sinh theo điểm danh (sau giảm học phí)",
        Collected = "Tiền đã thu trong kỳ (học phí đã thu + khoản thu thủ công)",
        SalaryExpense = "Lương giáo viên sau điều chỉnh",
        OtherExpense = "Chi tiêu thủ công (sổ Chi tiêu)",
        Net = "Học phí phát sinh − tổng chi"
    };
}
