using System.ComponentModel;
using ModelContextProtocol.Server;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Mcp.Tools;

/// <summary>Lương tháng và điều chỉnh lương, giống trang Ngày công giáo viên.</summary>
[McpServerToolType]
public sealed class PayrollTools(
    TeacherTimesheetService timesheets,
    TeacherService teachers,
    McpActor actor)
{
    private const string YearHelp = "Năm. Bỏ trống = năm hiện tại.";
    private const string MonthHelp = "Tháng 1–12. Bỏ trống = tháng hiện tại (giờ Việt Nam).";

    [McpServerTool(Name = "get_teacher_pay", ReadOnly = true)]
    [Description("Lương giáo viên trong tháng (trang Ngày công). Không có teacherId: bảng tổng số ca có mặt và lương của mọi giáo viên. "
        + "Có teacherId: chi tiết lương/ca mặc định, các lần điều chỉnh (Id, số ca, lương/ca, ghi chú) và số ca còn điều chỉnh được.")]
    public object GetTeacherPay(
        [Description("Id giáo viên (lấy từ list_teachers). Bỏ trống = tất cả.")] int? teacherId = null,
        [Description(YearHelp)] int? year = null,
        [Description(MonthHelp)] int? month = null) => ToolRunner.Run<object>(() =>
    {
        var (y, m) = ToolRunner.ResolveMonth(year, month);
        if (teacherId is int id)
        {
            return BuildDetail(FindTeacher(id), y, m);
        }

        var all = teachers.GetAll();
        var ids = all.Select(t => t.Id).ToList();
        var shifts = timesheets.GetTotalShiftsInMonthForTeachers(y, m, ids);
        var pay = timesheets.CalculateMonthlyPayForTeachers(y, m, ids);
        var rows = all
            .Where(t => shifts.GetValueOrDefault(t.Id) > 0)
            .Select(t => new
            {
                TeacherId = t.Id,
                t.FullName,
                PresentShifts = shifts.GetValueOrDefault(t.Id),
                Pay = pay.GetValueOrDefault(t.Id)
            })
            .OrderBy(r => r.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new { Year = y, Month = m, TotalPay = rows.Sum(r => r.Pay), Teachers = rows };
    });

    [McpServerTool(Name = "adjust_teacher_pay", Destructive = true, Idempotent = false)]
    [Description("Điều chỉnh lương tháng cho giáo viên (nút Điều chỉnh lương ở trang Ngày công): áp mức lương/ca riêng cho một số ca có mặt trong tháng; "
        + "các ca còn lại tính theo lương/ca mặc định. Truyền adjustmentId để sửa một lần điều chỉnh đã có. "
        + "Cần biến môi trường NHATDUC_MCP_ADMIN. Nên gọi dryRun=true trước để xem lương ước tính.")]
    public object AdjustTeacherPay(
        [Description("Id giáo viên (lấy từ list_teachers).")] int teacherId,
        [Description("Số ca áp mức lương này (không vượt quá số ca có mặt còn chưa điều chỉnh).")] int shiftCount,
        [Description("Lương mỗi ca (VNĐ), ví dụ 120000.")] decimal payPerShift,
        [Description(YearHelp)] int? year = null,
        [Description(MonthHelp)] int? month = null,
        [Description("Ghi chú lý do điều chỉnh.")] string? note = null,
        [Description("Id lần điều chỉnh cần sửa (lấy từ get_teacher_pay). Bỏ trống = thêm mới.")] long? adjustmentId = null,
        [Description("true = chỉ xem trước, không lưu.")] bool dryRun = false) => ToolRunner.Run<object>(() =>
    {
        var user = RequireAdjustPermission();
        var (y, m) = ToolRunner.ResolveMonth(year, month);
        var teacher = FindTeacher(teacherId);

        if (payPerShift <= 0)
        {
            throw new InvalidOperationException("Lương mỗi ca phải lớn hơn 0.");
        }

        var totalShifts = timesheets.GetTotalShiftsInMonth(teacherId, y, m);
        if (totalShifts == 0)
        {
            throw new InvalidOperationException($"{teacher.FullName} chưa có ca có mặt trong tháng {m:D2}/{y}.");
        }

        var remaining = timesheets.GetRemainingAdjustableShifts(teacherId, y, m);
        TeacherPayAdjustment? existing = null;
        if (adjustmentId is long editId)
        {
            existing = timesheets.GetPayAdjustmentHistory(teacherId, y, m).FirstOrDefault(a => a.Id == editId)
                ?? throw new InvalidOperationException($"Không tìm thấy lần điều chỉnh Id {editId} của {teacher.FullName} tháng {m:D2}/{y}.");
            remaining += existing.ShiftCount;
        }

        if (remaining == 0)
        {
            throw new InvalidOperationException("Đã điều chỉnh hết số ca có mặt trong tháng này.");
        }

        if (shiftCount <= 0 || shiftCount > remaining)
        {
            throw new InvalidOperationException($"Số ca điều chỉnh phải từ 1 đến {remaining}.");
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var payBefore = timesheets.CalculateMonthlyPay(teacherId, y, m);
        var estimated = timesheets.CalculateEstimatedMonthlyPay(teacherId, y, m, shiftCount, payPerShift, existing?.Id);

        if (dryRun)
        {
            return new
            {
                DryRun = true,
                TeacherId = teacherId,
                teacher.FullName,
                Year = y,
                Month = m,
                Action = existing is null ? "Thêm điều chỉnh" : $"Sửa điều chỉnh Id {existing.Id}",
                ShiftCount = shiftCount,
                PayPerShift = payPerShift,
                Note = trimmedNote,
                PresentShifts = totalShifts,
                PayBefore = payBefore,
                EstimatedPayAfter = estimated
            };
        }

        if (existing is null)
        {
            timesheets.SavePayAdjustment(teacherId, y, m, shiftCount, payPerShift, trimmedNote, user.Id, user.Username, user);
        }
        else
        {
            timesheets.UpdatePayAdjustment(existing.Id, teacherId, y, m, shiftCount, payPerShift, trimmedNote, user);
        }

        return new
        {
            Saved = true,
            By = user.Username,
            PayBefore = payBefore,
            Detail = BuildDetail(teacher, y, m)
        };
    });

    [McpServerTool(Name = "delete_pay_adjustment", Destructive = true, Idempotent = true)]
    [Description("Xóa một lần điều chỉnh lương tháng của giáo viên (các ca đó quay về lương/ca mặc định). Cần biến môi trường NHATDUC_MCP_ADMIN.")]
    public object DeletePayAdjustment(
        [Description("Id giáo viên.")] int teacherId,
        [Description("Id lần điều chỉnh (lấy từ get_teacher_pay).")] long adjustmentId,
        [Description(YearHelp)] int? year = null,
        [Description(MonthHelp)] int? month = null,
        [Description("true = chỉ xem trước, không xóa.")] bool dryRun = false) => ToolRunner.Run<object>(() =>
    {
        var user = RequireAdjustPermission();
        var (y, m) = ToolRunner.ResolveMonth(year, month);
        var teacher = FindTeacher(teacherId);
        var existing = timesheets.GetPayAdjustmentHistory(teacherId, y, m).FirstOrDefault(a => a.Id == adjustmentId)
            ?? throw new InvalidOperationException($"Không tìm thấy lần điều chỉnh Id {adjustmentId} của {teacher.FullName} tháng {m:D2}/{y}.");

        var payBefore = timesheets.CalculateMonthlyPay(teacherId, y, m);
        if (dryRun)
        {
            return new
            {
                DryRun = true,
                teacher.FullName,
                Adjustment = new { existing.Id, existing.ShiftCount, existing.PayPerShift, existing.Note },
                PayBefore = payBefore
            };
        }

        timesheets.DeletePayAdjustment(adjustmentId, teacherId, y, m, user);
        return new { Deleted = true, By = user.Username, PayBefore = payBefore, Detail = BuildDetail(teacher, y, m) };
    });

    private AuthenticatedUser RequireAdjustPermission()
    {
        var user = actor.Require();
        PermissionGuard.Ensure(user, AdminPermissions.CanAdjustMonthlyPay,
            $"Tài khoản {user.Username} không có quyền điều chỉnh lương.");
        return user;
    }

    private Teacher FindTeacher(int teacherId) =>
        teachers.GetAll().FirstOrDefault(t => t.Id == teacherId)
            ?? throw new InvalidOperationException($"Không tìm thấy giáo viên Id {teacherId}.");

    private object BuildDetail(Teacher teacher, int year, int month)
    {
        var totalShifts = timesheets.GetTotalShiftsInMonth(teacher.Id, year, month);
        var adjustments = timesheets.GetPayAdjustmentsOrdered(teacher.Id, year, month);
        return new
        {
            TeacherId = teacher.Id,
            teacher.FullName,
            Year = year,
            Month = month,
            PresentShifts = totalShifts,
            DefaultPayPerShift = timesheets.GetTeacherPayPerShift(teacher.Id),
            AdjustedShifts = adjustments.Sum(a => a.ShiftCount),
            RemainingAdjustableShifts = Math.Max(0, totalShifts - adjustments.Sum(a => a.ShiftCount)),
            Pay = timesheets.CalculateMonthlyPay(teacher.Id, year, month),
            Adjustments = adjustments.Select(a => new
            {
                a.Id,
                a.ShiftCount,
                a.PayPerShift,
                a.Note,
                a.CreatedByUsername,
                CreatedAt = VietnamDate.FromUtc(a.CreatedAt.ToUniversalTime()).ToString("dd/MM/yyyy HH:mm")
            })
        };
    }
}
