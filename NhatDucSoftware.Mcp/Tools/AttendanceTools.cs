using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Mcp.Tools;

[McpServerToolType]
public sealed class AttendanceTools(
    MakeupEntryService entries,
    AttendanceService attendance,
    ClassService classes,
    TeacherService teachers,
    ClassScheduleService schedules)
{
    private const string DateHelp = "Ngày: yyyy-MM-dd, dd/MM/yyyy, 'hôm nay' hoặc 'hôm qua'. Bỏ trống = hôm nay (giờ Việt Nam). Không nhận ngày tương lai.";

    [McpServerTool(Name = "list_teachers", ReadOnly = true)]
    [Description("Danh sách giáo viên (Id, tên, trạng thái, dạy trung tâm / mầm non).")]
    public object ListTeachers() => Run(() => teachers.GetAll()
        .Select(t => new
        {
            t.Id,
            t.FullName,
            t.Status,
            Center = t.IsCenterTeacher,
            Preschool = t.IsPreschoolTeacher
        })
        .ToList());

    [McpServerTool(Name = "list_classes", ReadOnly = true)]
    [Description("Các lớp đang hoạt động trong ngày, kèm giáo viên phụ trách và các ca học theo lịch ngày đó.")]
    public object ListClasses([Description(DateHelp)] string? date = null) => Run(() =>
    {
        var day = entries.ParseDate(date);
        return new
        {
            Date = day.ToString("yyyy-MM-dd"),
            Classes = classes.GetClassesForDate(day)
                .Select(c => new
                {
                    c.Id,
                    c.ClassName,
                    c.TeacherId,
                    c.TeacherName,
                    Shifts = attendance.GetShiftsForClassOnDate(c.Id, day)
                })
                .Where(c => c.Shifts.Count > 0)
                .ToList()
        };
    });

    [McpServerTool(Name = "get_day_status", ReadOnly = true)]
    [Description("Tình trạng chấm công và điểm danh của một ngày: với mỗi giáo viên có lịch dạy, ca nào chưa chấm công, lớp nào chưa điểm danh đủ. Dùng trước khi bổ sung.")]
    public object GetDayStatus(
        [Description(DateHelp)] string? date = null,
        [Description("Chỉ xem một giáo viên (Id). Bỏ trống = tất cả.")] int? teacherId = null) => Run(() =>
    {
        var day = entries.ParseDate(date);
        var rows = schedules.GetAllTeachersScheduleForDate(day)
            .Where(r => r.ShiftClasses.Count > 0)
            .Where(r => teacherId is null || r.TeacherId == teacherId);

        var result = rows.Select(r =>
        {
            var detail = schedules.GetTeacherDailyScheduleDetail(r.TeacherId, r.TeacherName, day);
            return new
            {
                detail.TeacherId,
                detail.TeacherName,
                detail.AllTimesheetsComplete,
                detail.AllAttendanceComplete,
                Shifts = detail.Shifts.Select(s => new
                {
                    s.ShiftNumber,
                    Timesheet = s.TimesheetRecorded
                        ? (s.TimesheetPresent == true ? "Có mặt" : "Vắng")
                        : s.TimesheetWaivedForAllStudentsAbsent ? "Không yêu cầu (toàn HS vắng)" : "Chưa chấm",
                    Classes = s.Classes.Select(c => new
                    {
                        c.ClassId,
                        c.ClassName,
                        Attendance = c.AttendanceComplete ? "Đủ" : $"{c.RecordedStudents}/{c.TotalStudents}",
                        c.AllStudentsAbsent
                    })
                })
            };
        }).ToList();

        return new { Date = day.ToString("yyyy-MM-dd"), Teachers = result };
    });

    [McpServerTool(Name = "get_class_attendance", ReadOnly = true)]
    [Description("Danh sách học viên của lớp và trạng thái điểm danh hiện có (C = có mặt, V = vắng, trống = chưa điểm danh) theo từng ca trong ngày.")]
    public object GetClassAttendance(
        [Description("Id lớp (lấy từ list_classes).")] int classId,
        [Description(DateHelp)] string? date = null,
        [Description("Ca học (1–5). Bỏ trống = mọi ca có lịch trong ngày.")] int? shiftNumber = null) => Run(() =>
    {
        var day = entries.ParseDate(date);
        var shifts = attendance.GetShiftsForClassOnDate(classId, day);
        if (shiftNumber is int requested)
        {
            shifts = shifts.Where(s => s == requested).ToList();
        }

        return new
        {
            ClassId = classId,
            Date = day.ToString("yyyy-MM-dd"),
            Shifts = shifts.Select(s => new
            {
                ShiftNumber = s,
                Time = TeacherTimesheet.GetShiftDescription(s),
                Students = attendance.GetAttendanceRowsForClass(classId, day, s)
                    .Select(r => new { r.StudentId, r.StudentName, Status = r.Status })
            }).ToList()
        };
    });

    [McpServerTool(Name = "quick_attendance", Destructive = true, Idempotent = true)]
    [Description("Điểm danh nhanh một ca của lớp cho hôm nay hoặc ngày đã qua: tất cả học viên Có mặt, trừ những em được liệt kê vắng. "
        + "Mặc định cũng chấm công Có mặt cho giáo viên phụ trách nếu ca đó chưa chấm (bỏ qua khi toàn bộ học viên vắng). "
        + "Không ghi đè điểm danh đã có khác yêu cầu trừ khi overwrite=true. Nên gọi dryRun=true trước để xem trước.")]
    public object QuickAttendance(
        [Description("Id lớp (lấy từ list_classes).")] int classId,
        [Description("Ca học 1–5, phải có trong lịch lớp ngày đó.")] int shiftNumber,
        [Description(DateHelp)] string? date = null,
        [Description("Id các học viên vắng.")] int[]? absentStudentIds = null,
        [Description("Tên các học viên vắng (họ tên đầy đủ hoặc tên gọi; không phân biệt dấu). Trùng tên sẽ báo lỗi, khi đó dùng Id.")] string[]? absentStudentNames = null,
        [Description("Cho phép sửa điểm danh đã lưu trước đó.")] bool overwrite = false,
        [Description("Đồng thời chấm công Có mặt cho giáo viên phụ trách nếu chưa chấm.")] bool markTeacherTimesheet = true,
        [Description("true = chỉ xem trước, không lưu.")] bool dryRun = false) => Run(() =>
            entries.QuickAttendance(
                classId,
                entries.ParseDate(date),
                shiftNumber,
                absentStudentIds,
                absentStudentNames,
                overwrite,
                markTeacherTimesheet,
                dryRun));

    [McpServerTool(Name = "save_timesheet", Destructive = true, Idempotent = true)]
    [Description("Chấm công (bổ sung) cho giáo viên ở một hoặc nhiều ca trong hôm nay hoặc ngày đã qua. "
        + "Không ghi đè ca đã chấm khác trạng thái trừ khi overwrite=true. Nên gọi dryRun=true trước để xem trước.")]
    public object SaveTimesheet(
        [Description("Id giáo viên (lấy từ list_teachers).")] int teacherId,
        [Description("Các ca 1–5. Ca 1: 7:30–9:00, ca 2: 9:00–10:00, ca 3: 14:00–15:30, ca 4: 15:30–17:00, ca 5: 17:30–19:00.")] int[] shiftNumbers,
        [Description(DateHelp)] string? date = null,
        [Description("true = Có mặt, false = Vắng.")] bool isPresent = true,
        [Description("Ghi chú. Giáo viên mầm non: 'Tên lớp: số đi học, số vắng(tên HS vắng)'. Bỏ trống = giữ ghi chú cũ.")] string? note = null,
        [Description("Nơi làm việc: 'Trung tâm' hoặc 'Mầm non' (cho giáo viên dạy cả hai). Bỏ trống = giữ nguyên.")] string? workPlace = null,
        [Description("Cho phép sửa ca đã chấm khác trạng thái.")] bool overwrite = false,
        [Description("true = chỉ xem trước, không lưu.")] bool dryRun = false) => Run(() =>
            entries.SaveTimesheet(
                teacherId,
                entries.ParseDate(date),
                shiftNumbers,
                isPresent,
                note,
                workPlace,
                overwrite,
                dryRun));

    /// <summary>
    /// Lỗi nghiệp vụ (InvalidOperationException) được trả nguyên văn cho model qua McpException;
    /// lỗi khác để SDK xử lý như lỗi nội bộ.
    /// </summary>
    private static T Run<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (InvalidOperationException ex)
        {
            throw new McpException(ex.Message);
        }
    }
}
