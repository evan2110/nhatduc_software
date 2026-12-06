using System.Data.Common;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

/// <summary>
/// Tổng hợp thông báo trang chủ bằng batch query theo tháng (tránh N+1 từng ngày/GV).
/// </summary>
public class TeacherHomeAlertService
{
    public TeacherHomeAlertBundle GetAlertsForTeacher(int teacherId, string teacherName, DateTime? asOf = null) =>
        BuildAlerts(asOf, teacherId, teacherName);

    public TeacherHomeAlertBundle GetAlertsForAllTeachers(DateTime? asOf = null) =>
        BuildAlerts(asOf, teacherId: null, teacherName: null);

    private TeacherHomeAlertBundle BuildAlerts(DateTime? asOf, int? teacherId, string? teacherName)
    {
        var today = (asOf ?? VietnamDate.Now).Date;
        var from = new DateTime(today.Year, today.Month, 1);
        var bundle = CreateEmptyBundle(from, today);

        using var connection = DbContext.CreateConnection();
        connection.Open();

        var teachers = LoadTeachers(connection, teacherId);
        if (teachers.Count == 0)
        {
            return bundle;
        }

        // Single-teacher override display name if provided.
        if (teacherId is int tid && !string.IsNullOrWhiteSpace(teacherName) && teachers.ContainsKey(tid))
        {
            teachers[tid] = teacherName.Trim();
        }

        var classes = LoadActiveClasses(connection, teacherId);
        if (classes.Count == 0)
        {
            CollectEvaluationsBatch(bundle, connection, teachers, classes, today.Year, today.Month);
            SortAlerts(bundle);
            return bundle;
        }

        var classIds = classes.Keys.ToList();
        var teacherIds = teachers.Keys.ToList();
        var scheduledSlots = ExpandScheduledSlots(connection, classes, from, today);
        var timesheets = LoadTimesheets(connection, teacherIds, from, today);
        var studentJoins = LoadStudentJoins(connection, classIds);
        var attendanceStats = LoadAttendanceStats(connection, classIds, from, today);

        BuildScheduleAlerts(bundle, teachers, classes, scheduledSlots, timesheets, studentJoins, attendanceStats);
        CollectEvaluationsBatch(bundle, connection, teachers, classes, today.Year, today.Month);
        SortAlerts(bundle);
        return bundle;
    }

    private static Dictionary<int, string> LoadTeachers(DbConnection connection, int? teacherId)
    {
        using var command = connection.CreateCommand();
        if (teacherId is int tid)
        {
            command.CommandText = @"
SELECT Id, FullName
FROM Teachers
WHERE Id = @id AND LOWER(Status) = 'active';";
            AddParam(command, "@id", tid);
        }
        else
        {
            command.CommandText = @"
SELECT Id, FullName
FROM Teachers
WHERE LOWER(Status) = 'active'
ORDER BY FullName;";
        }

        var result = new Dictionary<int, string>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result[Convert.ToInt32(reader.GetValue(0))] = reader.GetString(1);
        }

        return result;
    }

    private static Dictionary<int, ActiveClassRow> LoadActiveClasses(DbConnection connection, int? teacherId)
    {
        using var command = connection.CreateCommand();
        if (teacherId is int tid)
        {
            command.CommandText = @"
SELECT Id, ClassName, TeacherId
FROM Classes
WHERE LOWER(Status) = 'active'
  AND TeacherId = @teacherId;";
            AddParam(command, "@teacherId", tid);
        }
        else
        {
            command.CommandText = @"
SELECT Id, ClassName, TeacherId
FROM Classes
WHERE LOWER(Status) = 'active'
  AND TeacherId IS NOT NULL;";
        }

        var result = new Dictionary<int, ActiveClassRow>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var classId = Convert.ToInt32(reader.GetValue(0));
            result[classId] = new ActiveClassRow
            {
                ClassId = classId,
                ClassName = reader.GetString(1),
                TeacherId = Convert.ToInt32(reader.GetValue(2))
            };
        }

        return result;
    }

    private static List<ScheduledSlot> ExpandScheduledSlots(
        DbConnection connection,
        Dictionary<int, ActiveClassRow> classes,
        DateTime from,
        DateTime to)
    {
        var classIds = classes.Keys.ToList();
        var schedulesByClass = LoadAllSchedules(connection, classIds);
        var slots = new List<ScheduledSlot>();

        var mondays = new List<DateTime>();
        for (var monday = ClassWeeklySchedule.GetMondayOfWeek(from);
             monday <= ClassWeeklySchedule.GetMondayOfWeek(to);
             monday = monday.AddDays(7))
        {
            mondays.Add(monday);
        }

        var resolvedByClassWeek = new Dictionary<(int ClassId, DateTime Monday), List<(int DayOfWeek, int ShiftNumber)>>();
        foreach (var classId in classIds)
        {
            schedulesByClass.TryGetValue(classId, out var classSchedules);
            classSchedules ??= new List<ScheduleRow>();

            foreach (var monday in mondays)
            {
                var weekStr = monday.ToString("yyyy-MM-dd");
                var exact = classSchedules.Where(s => s.WeekStartDate == weekStr).ToList();
                List<(int DayOfWeek, int ShiftNumber)> entries;
                if (exact.Count > 0)
                {
                    entries = exact.Select(s => (s.DayOfWeek, s.ShiftNumber)).ToList();
                }
                else
                {
                    var prev = classSchedules
                        .Where(s => string.CompareOrdinal(s.WeekStartDate, weekStr) < 0)
                        .GroupBy(s => s.WeekStartDate)
                        .OrderByDescending(g => g.Key)
                        .FirstOrDefault();
                    entries = prev?.Select(s => (s.DayOfWeek, s.ShiftNumber)).ToList()
                              ?? new List<(int, int)>();
                }

                resolvedByClassWeek[(classId, monday)] = entries;
            }
        }

        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var monday = ClassWeeklySchedule.GetMondayOfWeek(date);
            var dayOfWeek = ToScheduleDayOfWeek(date);
            foreach (var classId in classIds)
            {
                if (!resolvedByClassWeek.TryGetValue((classId, monday), out var entries))
                {
                    continue;
                }

                var cls = classes[classId];
                foreach (var (dow, shift) in entries.Where(e => e.DayOfWeek == dayOfWeek))
                {
                    slots.Add(new ScheduledSlot
                    {
                        TeacherId = cls.TeacherId,
                        ClassId = classId,
                        ClassName = cls.ClassName,
                        WorkDate = date,
                        ShiftNumber = shift
                    });
                }
            }
        }

        return slots;
    }

    private static Dictionary<int, List<ScheduleRow>> LoadAllSchedules(DbConnection connection, List<int> classIds)
    {
        var result = new Dictionary<int, List<ScheduleRow>>();
        if (classIds.Count == 0)
        {
            return result;
        }

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT ClassId, WeekStartDate, DayOfWeek, ShiftNumber
FROM ClassWeeklySchedules
WHERE ClassId = ANY(@classIds)
ORDER BY ClassId, WeekStartDate, DayOfWeek, ShiftNumber;";
        AddParam(command, "@classIds", classIds.ToArray());

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var classId = Convert.ToInt32(reader.GetValue(0));
            if (!result.TryGetValue(classId, out var list))
            {
                list = new List<ScheduleRow>();
                result[classId] = list;
            }

            list.Add(new ScheduleRow
            {
                WeekStartDate = reader.GetValue(1)?.ToString() ?? "",
                DayOfWeek = Convert.ToInt32(reader.GetValue(2)),
                ShiftNumber = Convert.ToInt32(reader.GetValue(3))
            });
        }

        return result;
    }

    private static Dictionary<(int TeacherId, string WorkDate, int Shift), bool> LoadTimesheets(
        DbConnection connection,
        List<int> teacherIds,
        DateTime from,
        DateTime to)
    {
        var result = new Dictionary<(int, string, int), bool>();
        if (teacherIds.Count == 0)
        {
            return result;
        }

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT TeacherId, WorkDate, ShiftNumber, IsPresent
FROM TeacherTimesheets
WHERE TeacherId = ANY(@teacherIds)
  AND WorkDate >= @fromDate
  AND WorkDate <= @toDate;";
        AddParam(command, "@teacherIds", teacherIds.ToArray());
        AddParam(command, "@fromDate", from.ToString("yyyy-MM-dd"));
        AddParam(command, "@toDate", to.ToString("yyyy-MM-dd"));

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var teacherId = Convert.ToInt32(reader.GetValue(0));
            var workDate = NormalizeDateKey(reader.GetValue(1));
            var shift = Convert.ToInt32(reader.GetValue(2));
            var present = Convert.ToInt32(reader.GetValue(3)) == 1;
            result[(teacherId, workDate, shift)] = present;
        }

        return result;
    }

    private static Dictionary<int, List<(int StudentId, DateTime JoinedDate)>> LoadStudentJoins(
        DbConnection connection,
        List<int> classIds)
    {
        var result = new Dictionary<int, List<(int, DateTime)>>();
        if (classIds.Count == 0)
        {
            return result;
        }

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT ClassId, StudentId, JoinedDate
FROM ClassStudents
WHERE ClassId = ANY(@classIds);";
        AddParam(command, "@classIds", classIds.ToArray());

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var classId = Convert.ToInt32(reader.GetValue(0));
            var studentId = Convert.ToInt32(reader.GetValue(1));
            var joined = ParseDate(reader.GetValue(2)) ?? DateTime.MinValue;
            if (!result.TryGetValue(classId, out var list))
            {
                list = new List<(int, DateTime)>();
                result[classId] = list;
            }

            list.Add((studentId, joined.Date));
        }

        return result;
    }

    private static Dictionary<(int ClassId, string SessionDate, int Shift), AttendanceSlotStats> LoadAttendanceStats(
        DbConnection connection,
        List<int> classIds,
        DateTime from,
        DateTime to)
    {
        var result = new Dictionary<(int, string, int), AttendanceSlotStats>();
        if (classIds.Count == 0)
        {
            return result;
        }

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT ats.ClassId, ats.SessionDate, ats.ShiftNumber, ar.StudentId, ar.Status
FROM AttendanceSessions ats
LEFT JOIN AttendanceRecords ar ON ar.SessionId = ats.Id
WHERE ats.ClassId = ANY(@classIds)
  AND ats.SessionDate >= @fromDate
  AND ats.SessionDate <= @toDate;";
        AddParam(command, "@classIds", classIds.ToArray());
        AddParam(command, "@fromDate", from.ToString("yyyy-MM-dd"));
        AddParam(command, "@toDate", to.ToString("yyyy-MM-dd"));

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var classId = Convert.ToInt32(reader.GetValue(0));
            var sessionDate = NormalizeDateKey(reader.GetValue(1));
            var shift = Convert.ToInt32(reader.GetValue(2));
            var key = (classId, sessionDate, shift);
            if (!result.TryGetValue(key, out var stats))
            {
                stats = new AttendanceSlotStats();
                result[key] = stats;
            }

            if (reader.IsDBNull(3))
            {
                continue;
            }

            var studentId = Convert.ToInt32(reader.GetValue(3));
            var status = reader.IsDBNull(4) ? "" : reader.GetString(4).Trim().ToUpperInvariant();
            if (status is "C" or "V")
            {
                stats.RecordedStudentIds.Add(studentId);
                if (status == "C")
                {
                    stats.PresentStudentIds.Add(studentId);
                }
            }
        }

        return result;
    }

    private sealed class AttendanceSlotStats
    {
        public HashSet<int> RecordedStudentIds { get; } = new();
        public HashSet<int> PresentStudentIds { get; } = new();
        public int Recorded => RecordedStudentIds.Count;
    }

    private static void BuildScheduleAlerts(
        TeacherHomeAlertBundle bundle,
        Dictionary<int, string> teachers,
        Dictionary<int, ActiveClassRow> classes,
        List<ScheduledSlot> slots,
        Dictionary<(int TeacherId, string WorkDate, int Shift), bool> timesheets,
        Dictionary<int, List<(int StudentId, DateTime JoinedDate)>> studentJoins,
        Dictionary<(int ClassId, string SessionDate, int Shift), AttendanceSlotStats> attendanceStats)
    {
        // Thống kê điểm danh của 1 lớp trong 1 ca (chỉ tính HV đã vào lớp tới ngày đó).
        (int Total, int Recorded, int Present) GetClassAttendance(int classId, DateTime date, int shift)
        {
            HashSet<int>? eligible = null;
            if (studentJoins.TryGetValue(classId, out var joins))
            {
                eligible = joins.Where(j => j.JoinedDate <= date).Select(j => j.StudentId).ToHashSet();
            }

            var total = eligible?.Count ?? 0;
            if (!attendanceStats.TryGetValue((classId, date.ToString("yyyy-MM-dd"), shift), out var stats))
            {
                return (total, 0, 0);
            }

            if (eligible is null)
            {
                return (total, stats.Recorded, stats.PresentStudentIds.Count);
            }

            return (total,
                stats.RecordedStudentIds.Count(eligible.Contains),
                stats.PresentStudentIds.Count(eligible.Contains));
        }

        // 1) Thiếu chấm công: ca có điểm danh học viên nhưng GV chưa chấm công.
        var attendedGroups = attendanceStats
            .Where(kv => classes.ContainsKey(kv.Key.ClassId))
            .Select(kv =>
            {
                var cls = classes[kv.Key.ClassId];
                var date = DateTime.ParseExact(kv.Key.SessionDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                var (_, recorded, present) = GetClassAttendance(cls.ClassId, date, kv.Key.Shift);
                return (cls.TeacherId, cls.ClassId, cls.ClassName, Date: date, kv.Key.Shift, Recorded: recorded, Present: present);
            })
            .Where(x => x.Recorded > 0)
            .GroupBy(x => (x.TeacherId, x.Date, x.Shift));

        foreach (var group in attendedGroups)
        {
            var (teacherId, workDate, shiftNumber) = group.Key;
            if (!teachers.TryGetValue(teacherId, out var teacherName))
            {
                continue;
            }

            if (timesheets.ContainsKey((teacherId, workDate.ToString("yyyy-MM-dd"), shiftNumber)))
            {
                continue;
            }

            // Toàn bộ học viên trong ca đều vắng: không yêu cầu chấm công.
            if (group.All(x => x.Present == 0))
            {
                continue;
            }

            var ordered = group.OrderBy(x => x.ClassName).ToList();
            var classNames = string.Join(", ", ordered.Select(x => x.ClassName));
            bundle.MissingTimesheets.Add(new TeacherScheduleGapAlert
            {
                TeacherId = teacherId,
                TeacherName = teacherName,
                WorkDate = workDate,
                ShiftNumber = shiftNumber,
                ClassId = ordered[0].ClassId,
                ClassName = classNames,
                Detail = "Đã điểm danh học viên nhưng chưa chấm công"
            });
        }

        // 2) Thiếu điểm danh: GV đã chấm công (có mặt) nhưng các lớp của ca đó chưa điểm danh đủ.
        // Lớp của ca = lớp theo thời khóa biểu ∪ lớp đã có buổi điểm danh ca đó.
        var classesByTeacherSlot = new Dictionary<(int TeacherId, string Date, int Shift), HashSet<int>>();
        void AddClass(int teacherId, string date, int shift, int classId)
        {
            if (!classesByTeacherSlot.TryGetValue((teacherId, date, shift), out var set))
            {
                set = new HashSet<int>();
                classesByTeacherSlot[(teacherId, date, shift)] = set;
            }

            set.Add(classId);
        }

        foreach (var slot in slots)
        {
            AddClass(slot.TeacherId, slot.WorkDate.ToString("yyyy-MM-dd"), slot.ShiftNumber, slot.ClassId);
        }

        foreach (var key in attendanceStats.Keys)
        {
            if (classes.TryGetValue(key.ClassId, out var cls))
            {
                AddClass(cls.TeacherId, key.SessionDate, key.Shift, key.ClassId);
            }
        }

        foreach (var ((teacherId, dateKey, shiftNumber), isPresent) in timesheets)
        {
            if (!isPresent || !teachers.TryGetValue(teacherId, out var teacherName))
            {
                continue;
            }

            if (!classesByTeacherSlot.TryGetValue((teacherId, dateKey, shiftNumber), out var classIds))
            {
                continue;
            }

            var workDate = DateTime.ParseExact(dateKey, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var classId in classIds)
            {
                var (total, recorded, _) = GetClassAttendance(classId, workDate, shiftNumber);
                if (total == 0 || recorded >= total)
                {
                    continue;
                }

                bundle.MissingAttendances.Add(new TeacherScheduleGapAlert
                {
                    TeacherId = teacherId,
                    TeacherName = teacherName,
                    WorkDate = workDate,
                    ShiftNumber = shiftNumber,
                    ClassId = classId,
                    ClassName = classes[classId].ClassName,
                    Detail = recorded == 0
                        ? $"Đã chấm công nhưng chưa điểm danh (0/{total})"
                        : $"Đã chấm công nhưng chưa điểm danh đủ ({recorded}/{total})"
                });
            }
        }
    }

    private static void CollectEvaluationsBatch(
        TeacherHomeAlertBundle bundle,
        DbConnection connection,
        Dictionary<int, string> teachers,
        Dictionary<int, ActiveClassRow> classes,
        int year,
        int month)
    {
        if (classes.Count == 0)
        {
            return;
        }

        var classIds = classes.Keys.ToList();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT cs.ClassId,
       s.Id,
       s.FullName,
       e.Comment
FROM ClassStudents cs
INNER JOIN Students s ON s.Id = cs.StudentId
LEFT JOIN LATERAL (
    SELECT se.Comment
    FROM StudentEvaluations se
    WHERE se.StudentId = cs.StudentId
      AND se.ClassId = cs.ClassId
      AND LEFT(se.CreatedAt::text, 7) = @yearMonth
    ORDER BY se.CreatedAt DESC, se.Id DESC
    LIMIT 1
) e ON true
WHERE cs.ClassId = ANY(@classIds)
ORDER BY cs.ClassId, s.FullName;";
        AddParam(command, "@classIds", classIds.ToArray());
        AddParam(command, "@yearMonth", $"{year}-{month:D2}");

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var classId = Convert.ToInt32(reader.GetValue(0));
            if (!classes.TryGetValue(classId, out var cls))
            {
                continue;
            }

            if (!teachers.TryGetValue(cls.TeacherId, out var teacherName))
            {
                continue;
            }

            var comment = reader.IsDBNull(3) ? "" : reader.GetString(3);

            bundle.Evaluations.Add(new TeacherMissingEvaluationAlert
            {
                TeacherId = cls.TeacherId,
                TeacherName = teacherName,
                ClassId = classId,
                ClassName = cls.ClassName,
                StudentId = Convert.ToInt32(reader.GetValue(1)),
                StudentName = reader.GetString(2),
                Comment = comment.Trim()
            });
        }
    }

    private static TeacherHomeAlertBundle CreateEmptyBundle(DateTime from, DateTime to) => new()
    {
        FromDate = from,
        ToDate = to,
        Year = to.Year,
        Month = to.Month
    };

    private static void SortAlerts(TeacherHomeAlertBundle bundle)
    {
        bundle.MissingTimesheets = bundle.MissingTimesheets
            .OrderBy(x => x.WorkDate)
            .ThenBy(x => x.TeacherName)
            .ThenBy(x => x.ShiftNumber)
            .ThenBy(x => x.ClassName)
            .ToList();

        bundle.MissingAttendances = bundle.MissingAttendances
            .OrderBy(x => x.WorkDate)
            .ThenBy(x => x.TeacherName)
            .ThenBy(x => x.ShiftNumber)
            .ThenBy(x => x.ClassName)
            .ToList();

        bundle.Evaluations = bundle.Evaluations
            .OrderBy(x => x.TeacherName)
            .ThenBy(x => x.ClassName)
            .ThenBy(x => x.StudentName)
            .ToList();
    }

    private static int ToScheduleDayOfWeek(DateTime date) => date.DayOfWeek switch
    {
        DayOfWeek.Monday => 0,
        DayOfWeek.Tuesday => 1,
        DayOfWeek.Wednesday => 2,
        DayOfWeek.Thursday => 3,
        DayOfWeek.Friday => 4,
        DayOfWeek.Saturday => 5,
        DayOfWeek.Sunday => 6,
        _ => 0
    };

    private static string NormalizeDateKey(object? value)
    {
        if (value is DateTime dt)
        {
            return dt.ToString("yyyy-MM-dd");
        }

        var text = Convert.ToString(value) ?? "";
        return DateTime.TryParse(text, out var parsed)
            ? parsed.ToString("yyyy-MM-dd")
            : text.Length >= 10 ? text[..10] : text;
    }

    private static DateTime? ParseDate(object? value)
    {
        if (value is DateTime dt)
        {
            return dt.Date;
        }

        var text = Convert.ToString(value);
        return DateTime.TryParse(text, out var parsed) ? parsed.Date : null;
    }

    private static void AddParam(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed class ActiveClassRow
    {
        public int ClassId { get; set; }
        public string ClassName { get; set; } = "";
        public int TeacherId { get; set; }
    }

    private sealed class ScheduleRow
    {
        public string WeekStartDate { get; set; } = "";
        public int DayOfWeek { get; set; }
        public int ShiftNumber { get; set; }
    }

    private sealed class ScheduledSlot
    {
        public int TeacherId { get; set; }
        public int ClassId { get; set; }
        public string ClassName { get; set; } = "";
        public DateTime WorkDate { get; set; }
        public int ShiftNumber { get; set; }
    }
}
