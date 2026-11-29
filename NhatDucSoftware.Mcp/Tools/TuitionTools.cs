using System.ComponentModel;
using ModelContextProtocol.Server;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Mcp.Tools;

[McpServerToolType]
public sealed class TuitionTools(PaymentService payments, StudentService students)
{
    [McpServerTool(Name = "list_unpaid_tuition", ReadOnly = true)]
    [Description("Danh sách học viên còn nợ học phí của một tháng (cùng cách tính với trang Thu học phí: học phí theo điểm danh sau giảm, "
        + "cộng nợ chuyển từ tháng trước, trừ số đã thu trong tháng). Kèm chi tiết từng lớp, số dư tài khoản và lớp đã chốt số liệu hay chưa.")]
    public object ListUnpaidTuition(
        [Description("Năm. Bỏ trống = năm hiện tại.")] int? year = null,
        [Description("Tháng 1–12. Bỏ trống = tháng hiện tại (giờ Việt Nam).")] int? month = null,
        [Description("Chỉ xem một lớp (Id). Bỏ trống = mọi lớp.")] int? classId = null,
        [Description("Chỉ liệt kê học viên còn nợ từ số tiền này trở lên (VNĐ). Mặc định 1.")] decimal minRemaining = 1) => ToolRunner.Run<object>(() =>
    {
        var (y, m) = ToolRunner.ResolveMonth(year, month);
        var batch = payments.LoadMonthBatch(classId ?? 0, m, y);

        var rows = students.GetAll()
            .Select(s =>
            {
                var breakdown = batch.GetStudentBreakdown(s.Id);
                var finalized = batch.GetClassCollectibleRows(s.Id)
                    .Where(r => r.IsFinalized)
                    .Select(r => r.ClassId)
                    .ToHashSet();
                return new
                {
                    s.Id,
                    s.FullName,
                    s.Phone,
                    s.Status,
                    s.Balance,
                    TotalDue = breakdown.Sum(r => r.TotalDue),
                    Paid = breakdown.Sum(r => r.Paid),
                    Remaining = breakdown.Sum(r => r.Remaining),
                    Classes = breakdown
                        .Where(r => r.Remaining > 0)
                        .Select(r => new
                        {
                            r.ClassId,
                            r.ClassName,
                            r.TotalDue,
                            r.CarryOver,
                            r.Paid,
                            r.Remaining,
                            Finalized = finalized.Contains(r.ClassId)
                        })
                        .ToList()
                };
            })
            .Where(r => r.Remaining >= minRemaining)
            .OrderByDescending(r => r.Remaining)
            .ThenBy(r => r.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var summary = batch.Summary;
        return new
        {
            Year = y,
            Month = m,
            ClassId = classId,
            UnpaidStudents = rows.Count,
            TotalRemaining = rows.Sum(r => r.Remaining),
            MonthTotals = new { summary.TotalDue, summary.TotalPaid, summary.TotalRemaining, summary.TotalCarryOver },
            Note = "Lớp Finalized=true: tháng đã chốt, số còn nợ đã chuyển sang tháng sau (CarryOver của tháng sau) — "
                + "không cộng dồn hai tháng; nợ hiện tại xem ở tháng mới nhất. "
                + "Balance > 0: học viên có tiền gửi trước, có thể trừ vào học phí ở trang Thu học phí.",
            Students = rows
        };
    });
}
