using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

/// <summary>
/// Chấm công và điểm danh bổ sung cho hôm nay hoặc ngày đã qua, với cùng quy tắc như màn hình admin:
/// không nhận ngày tương lai, ca phải có trong lịch lớp, lớp chưa chốt số liệu tháng,
/// và không ghi đè dữ liệu đã có nếu không được yêu cầu rõ.
/// </summary>
public class MakeupEntryService
{
    private readonly AttendanceService _attendance;
    private readonly TeacherTimesheetService _timesheets;
    private readonly ClassService _classes;
    private readonly PaymentService _payments;
    private readonly TeacherService _teachers;
    private readonly Func<DateTime> _today;

    public MakeupEntryService()
        : this(new AttendanceService(), new TeacherTimesheetService(), new ClassService(), new PaymentService(), new TeacherService(), () => VietnamDate.Today)
    {
    }

    public MakeupEntryService(
        AttendanceService attendance,
        TeacherTimesheetService timesheets,
        ClassService classes,
        PaymentService payments,
        TeacherService teachers,
        Func<DateTime> today)
    {
        _attendance = attendance;
        _timesheets = timesheets;
        _classes = classes;
        _payments = payments;
        _teachers = teachers;
        _today = today;
    }

    public DateTime Today => _today().Date;

    public DateTime ParseDate(string? value) => EntryDate.Parse(value, Today);

    public QuickAttendanceResult QuickAttendance(
        int classId,
        DateTime date,
        int shiftNumber,
        IReadOnlyCollection<int>? absentStudentIds,
        IReadOnlyCollection<string>? absentStudentNames,
        bool overwrite,
        bool markTeacherTimesheet,
        bool dryRun)
    {
        date = date.Date;
        EntryDate.EnsureNotFuture(date, Today);

        var classInfo = _classes.GetAll().FirstOrDefault(c => c.Id == classId)
            ?? throw new InvalidOperationException($"Không tìm thấy lớp Id {classId}.");
        if (classInfo.TeacherId is not int teacherId)
        {
            throw new InvalidOperationException($"Lớp {classInfo.ClassName} chưa có giáo viên phụ trách, không thể lưu điểm danh.");
        }

        var shifts = _attendance.GetShiftsForClassOnDate(classId, date);
        if (!shifts.Contains(shiftNumber))
        {
            var available = shifts.Count == 0 ? "không có ca nào" : "chỉ có ca " + string.Join(", ", shifts);
            throw new InvalidOperationException(
                $"Lớp {classInfo.ClassName} không có ca {shiftNumber} ngày {date:dd/MM/yyyy} ({available}).");
        }

        if (_payments.IsFinalized(classId, date.Month, date.Year))
        {
            throw new InvalidOperationException(
                $"Lớp {classInfo.ClassName} đã được chốt số liệu tháng {date.Month:D2}/{date.Year}.");
        }

        var students = _attendance.GetStudentsByClass(classId, date);
        var saved = _attendance.GetAttendanceByClassDateAndShift(classId, date, shiftNumber);
        var plan = QuickAttendancePlan.Build(students, saved, absentStudentIds, absentStudentNames);
        if (plan.Errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", plan.Errors));
        }

        if (plan.Changes.Count > 0 && !overwrite)
        {
            var changes = string.Join(", ", plan.Changes.Select(c => $"{c.FullName}: {c.From}→{c.To}"));
            throw new InvalidOperationException(
                $"Ca này đã có điểm danh khác với yêu cầu ({changes}). Gọi lại với overwrite=true nếu muốn sửa.");
        }

        var result = new QuickAttendanceResult
        {
            ClassId = classId,
            ClassName = classInfo.ClassName,
            Date = date,
            ShiftNumber = shiftNumber,
            TotalStudents = students.Count,
            PresentCount = plan.PresentCount,
            AbsentCount = plan.AbsentCount,
            AbsentStudents = plan.AbsentStudents.Select(s => s.FullName).ToList(),
            ChangedStudents = plan.Changes.Select(c => $"{c.FullName}: {c.From}→{c.To}").ToList(),
            DryRun = dryRun
        };

        if (markTeacherTimesheet)
        {
            result.TeacherTimesheet = PlanTimesheetFromAttendance(teacherId, classInfo.TeacherName, date, shiftNumber, plan.AllAbsent);
        }

        if (dryRun)
        {
            return result;
        }

        _attendance.SaveAttendance(classId, teacherId, date, shiftNumber, plan.Records);
        result.Saved = true;

        if (result.TeacherTimesheet is { WillSave: true } timesheet)
        {
            _timesheets.SaveTimesheet(teacherId, date, shiftNumber, true, null, timesheet.WorkPlace);
            timesheet.Saved = true;
        }

        return result;
    }

    public TimesheetEntryResult SaveTimesheet(
        int teacherId,
        DateTime date,
        IReadOnlyCollection<int> shiftNumbers,
        bool isPresent,
        string? note,
        string? workPlace,
        bool overwrite,
        bool dryRun)
    {
        date = date.Date;
        EntryDate.EnsureNotFuture(date, Today);

        if (shiftNumbers.Count == 0)
        {
            throw new InvalidOperationException("Cần chọn ít nhất một ca (1–5).");
        }

        var invalidShifts = shiftNumbers.Where(s => !TeacherTimesheet.Shifts.ContainsKey(s)).ToList();
        if (invalidShifts.Count > 0)
        {
            throw new InvalidOperationException($"Ca {string.Join(", ", invalidShifts)} không hợp lệ. Chỉ có ca 1–5.");
        }

        var teacher = _teachers.GetAll().FirstOrDefault(t => t.Id == teacherId)
            ?? throw new InvalidOperationException($"Không tìm thấy giáo viên Id {teacherId}.");

        var place = NormalizeWorkPlace(workPlace);
        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var warnings = new List<string>();
        if (isPresent && teacher.IsPreschoolTeacher && !teacher.IsCenterTeacher
            && !PreschoolTimesheetNote.IsValid(trimmedNote, out var noteError))
        {
            warnings.Add($"Giáo viên mầm non: {noteError}");
        }

        var existing = _timesheets.GetTimesheetByMonth(teacherId, date.Year, date.Month)
            .Where(t => t.WorkDate.Date == date)
            .ToDictionary(t => t.ShiftNumber);

        var conflicts = shiftNumbers
            .Where(s => existing.TryGetValue(s, out var record) && record.IsPresent != isPresent)
            .OrderBy(s => s)
            .ToList();
        if (conflicts.Count > 0 && !overwrite)
        {
            var label = isPresent ? "Vắng" : "Có mặt";
            throw new InvalidOperationException(
                $"Ca {string.Join(", ", conflicts)} đã được chấm '{label}'. Gọi lại với overwrite=true nếu muốn sửa.");
        }

        var result = new TimesheetEntryResult
        {
            TeacherId = teacherId,
            TeacherName = teacher.FullName,
            Date = date,
            IsPresent = isPresent,
            Shifts = shiftNumbers.Distinct().OrderBy(s => s).ToList(),
            ChangedShifts = conflicts,
            Warnings = warnings,
            DryRun = dryRun
        };

        if (dryRun)
        {
            return result;
        }

        foreach (var shift in result.Shifts)
        {
            // SaveTimesheet ghi đè Note bằng giá trị truyền vào; giữ ghi chú cũ khi không nhập mới.
            var keptNote = trimmedNote ?? (existing.TryGetValue(shift, out var record) ? record.Note : null);
            _timesheets.SaveTimesheet(teacherId, date, shift, isPresent, keptNote, place);
        }

        result.Saved = true;
        return result;
    }

    private TeacherTimesheetPlan PlanTimesheetFromAttendance(int teacherId, string teacherName, DateTime date, int shiftNumber, bool allAbsent)
    {
        var plan = new TeacherTimesheetPlan { TeacherId = teacherId, TeacherName = teacherName };
        var existing = _timesheets.GetTimesheetStatusForShift(teacherId, date, shiftNumber);
        if (existing.HasValue)
        {
            plan.Reason = $"Đã chấm công trước đó ({(existing.Value ? "Có mặt" : "Vắng")}), giữ nguyên.";
            return plan;
        }

        if (allAbsent)
        {
            plan.Reason = "Toàn bộ học viên vắng nên không chấm công cho giáo viên.";
            return plan;
        }

        var teacher = _teachers.GetAll().FirstOrDefault(t => t.Id == teacherId);
        plan.WorkPlace = teacher is { IsCenterTeacher: true, IsPreschoolTeacher: true }
            ? TeacherTimesheet.WorkPlaceCenter
            : null;
        plan.WillSave = true;
        plan.Reason = "Chấm Có mặt theo điểm danh lớp.";
        return plan;
    }

    internal static string? NormalizeWorkPlace(string? workPlace)
    {
        var key = QuickAttendancePlan.NormalizeName(workPlace).Replace(" ", "");
        return key switch
        {
            "" => null,
            "center" or "trungtam" => TeacherTimesheet.WorkPlaceCenter,
            "preschool" or "mamnon" => TeacherTimesheet.WorkPlacePreschool,
            _ => throw new InvalidOperationException($"Nơi làm việc '{workPlace}' không hợp lệ. Dùng 'Trung tâm' hoặc 'Mầm non'.")
        };
    }
}

public sealed class QuickAttendanceResult
{
    public int ClassId { get; set; }
    public string ClassName { get; set; } = "";
    public DateTime Date { get; set; }
    public int ShiftNumber { get; set; }
    public int TotalStudents { get; set; }
    public int PresentCount { get; set; }
    public int AbsentCount { get; set; }
    public List<string> AbsentStudents { get; set; } = new();
    public List<string> ChangedStudents { get; set; } = new();
    public TeacherTimesheetPlan? TeacherTimesheet { get; set; }
    public bool DryRun { get; set; }
    public bool Saved { get; set; }
}

public sealed class TeacherTimesheetPlan
{
    public int TeacherId { get; set; }
    public string TeacherName { get; set; } = "";
    public bool WillSave { get; set; }
    public bool Saved { get; set; }
    public string? WorkPlace { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class TimesheetEntryResult
{
    public int TeacherId { get; set; }
    public string TeacherName { get; set; } = "";
    public DateTime Date { get; set; }
    public bool IsPresent { get; set; }
    public List<int> Shifts { get; set; } = new();
    public List<int> ChangedShifts { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public bool DryRun { get; set; }
    public bool Saved { get; set; }
}
