using Npgsql;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

public class ClassService
{
    public List<ClassInfo> GetAll()
    {
        var result = new List<ClassInfo>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT c.Id,
       c.ClassName,
       c.CourseId,
       co.Name,
       c.TeacherId,
       COALESCE(t.FullName, ''),
       (SELECT COUNT(1) FROM ClassStudents cs WHERE cs.ClassId = c.Id) AS CurrentSize,
       c.Status,
       c.InactiveFromWeekStart
FROM Classes c
INNER JOIN Courses co ON co.Id = c.CourseId
LEFT JOIN Teachers t ON t.Id = c.TeacherId
ORDER BY c.Id ASC;";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new ClassInfo
            {
                Id = reader.GetInt32(0),
                ClassName = reader.GetString(1),
                CourseId = reader.GetInt32(2),
                CourseCode = reader.GetString(3),
                TeacherId = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                TeacherName = reader.GetString(5),
                CurrentSize = reader.GetInt32(6),
                Status = reader.GetString(7),
                InactiveFromWeekStart = reader.IsDBNull(8) ? null : reader.GetString(8)
            });
        }

        return result;
    }

    public List<ClassInfo> GetClassesForDate(DateTime date) =>
        GetAll().Where(c => ClassVisibility.IsVisibleForDate(c, date)).ToList();

    public List<ClassInfo> GetClassesByTeacher(int teacherId, DateTime? forDate = null)
    {
        var classes = GetClassesByTeacherInternal(teacherId);
        if (forDate is null)
        {
            return classes;
        }

        return classes
            .Where(c => ClassVisibility.IsVisibleForDate(c, forDate.Value))
            .ToList();
    }

    public List<ClassInfo> GetClassesByTeacherForMonth(int teacherId, int year, int month)
    {
        var classes = GetClassesByTeacherInternal(teacherId);
        var fromDate = new DateTime(year, month, 1);
        var toDate = new DateTime(year, month, DateTime.DaysInMonth(year, month));

        return classes
            .Where(c =>
            {
                for (var date = fromDate; date <= toDate; date = date.AddDays(1))
                {
                    if (ClassVisibility.IsVisibleForDate(c, date))
                    {
                        return true;
                    }
                }

                return false;
            })
            .OrderBy(c => c.ClassName)
            .ToList();
    }

    private List<ClassInfo> GetClassesByTeacherInternal(int teacherId)
    {
        var result = new List<ClassInfo>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT c.Id, c.ClassName, c.CourseId, co.Name, c.TeacherId, COALESCE(t.FullName, ''),
       (SELECT COUNT(1) FROM ClassStudents cs WHERE cs.ClassId = c.Id),
       c.Status,
       c.InactiveFromWeekStart
FROM Classes c
INNER JOIN Courses co ON co.Id = c.CourseId
LEFT JOIN Teachers t ON t.Id = c.TeacherId
WHERE c.TeacherId = @teacherId
ORDER BY c.Id ASC;";
        command.Parameters.AddWithValue("@teacherId", teacherId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new ClassInfo
            {
                Id = reader.GetInt32(0),
                ClassName = reader.GetString(1),
                CourseId = reader.GetInt32(2),
                CourseCode = reader.GetString(3),
                TeacherId = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                TeacherName = reader.GetString(5),
                CurrentSize = reader.GetInt32(6),
                Status = reader.GetString(7),
                InactiveFromWeekStart = reader.IsDBNull(8) ? null : reader.GetString(8)
            });
        }

        return result;
    }

    private static int GetNextAvailableId(NpgsqlConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            WITH RECURSIVE seq(n) AS (
                SELECT 1
                UNION ALL
                SELECT n + 1 FROM seq WHERE n < (SELECT COALESCE(MAX(Id), 0) + 1 FROM Classes)
            )
            SELECT MIN(n) FROM seq WHERE n NOT IN (SELECT Id FROM Classes);";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void AddClass(string className, int courseId, int? teacherId, string status)
    {
        ValidateClassName(className);

        using var connection = DbContext.CreateConnection();
        connection.Open();

        if (ClassNameExists(connection, className))
        {
            throw new InvalidOperationException(
                $"Lớp với tên '{className.Trim()}' đã tồn tại. Không thể thêm trùng tên.");
        }

        var nextId = GetNextAvailableId(connection);

        using var command = connection.CreateCommand();
        command.CommandText = @"INSERT INTO Classes(Id, ClassName, CourseId, TeacherId, MaxSize, Status)
VALUES(@id, @name, @courseId, @teacherId, 999, @status);";
        command.Parameters.AddWithValue("@id", nextId);
        command.Parameters.AddWithValue("@name", className);
        command.Parameters.AddWithValue("@courseId", courseId);
        command.Parameters.AddWithValue("@teacherId", (object?)teacherId ?? DBNull.Value);
        command.Parameters.AddWithValue("@status", status);
        command.ExecuteNonQuery();
    }

    public void UpdateClass(int classId, string className, int courseId, int? teacherId, string status, DateTime? inactiveFromWeekStart = null)
    {
        ValidateClassName(className);

        if (string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase) && inactiveFromWeekStart is null)
        {
            throw new InvalidOperationException("Vui lòng chọn tuần bắt đầu ngừng hoạt động.");
        }

        string? inactiveWeek = null;
        if (string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase))
        {
            inactiveWeek = ClassWeeklySchedule.GetMondayOfWeek(inactiveFromWeekStart!.Value).ToString("yyyy-MM-dd");
        }

        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"UPDATE Classes
SET ClassName = @name, CourseId = @courseId, TeacherId = @teacherId, Status = @status, InactiveFromWeekStart = @inactiveFromWeek
WHERE Id = @id;";
        command.Parameters.AddWithValue("@id", classId);
        command.Parameters.AddWithValue("@name", className);
        command.Parameters.AddWithValue("@courseId", courseId);
        command.Parameters.AddWithValue("@teacherId", (object?)teacherId ?? DBNull.Value);
        command.Parameters.AddWithValue("@status", status);
        command.Parameters.AddWithValue("@inactiveFromWeek", (object?)inactiveWeek ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public void UpdateClass(int classId, string className, int courseId, int? teacherId)
    {
        ValidateClassName(className);

        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"UPDATE Classes SET ClassName = @name, CourseId = @courseId, TeacherId = @teacherId WHERE Id = @id;";
        command.Parameters.AddWithValue("@id", classId);
        command.Parameters.AddWithValue("@name", className);
        command.Parameters.AddWithValue("@courseId", courseId);
        command.Parameters.AddWithValue("@teacherId", (object?)teacherId ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public void DeleteClass(int classId, AuthenticatedUser actor)
    {
        PermissionGuard.Ensure(actor, AdminPermissions.CanDeleteClass, "Bạn không có quyền xóa lớp.");

        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();

        using (var clearAttendanceRecords = connection.CreateCommand())
        {
            clearAttendanceRecords.Transaction = transaction;
            clearAttendanceRecords.CommandText = @"
DELETE FROM AttendanceRecords
WHERE SessionId IN (SELECT Id FROM AttendanceSessions WHERE ClassId = @id);";
            clearAttendanceRecords.Parameters.AddWithValue("@id", classId);
            clearAttendanceRecords.ExecuteNonQuery();
        }

        using (var clearAttendanceSessions = connection.CreateCommand())
        {
            clearAttendanceSessions.Transaction = transaction;
            clearAttendanceSessions.CommandText = "DELETE FROM AttendanceSessions WHERE ClassId = @id;";
            clearAttendanceSessions.Parameters.AddWithValue("@id", classId);
            clearAttendanceSessions.ExecuteNonQuery();
        }

        using (var clearEvaluations = connection.CreateCommand())
        {
            clearEvaluations.Transaction = transaction;
            clearEvaluations.CommandText = "DELETE FROM StudentEvaluations WHERE ClassId = @id;";
            clearEvaluations.Parameters.AddWithValue("@id", classId);
            clearEvaluations.ExecuteNonQuery();
        }

        using (var clearStudents = connection.CreateCommand())
        {
            clearStudents.Transaction = transaction;
            clearStudents.CommandText = "DELETE FROM ClassStudents WHERE ClassId = @id;";
            clearStudents.Parameters.AddWithValue("@id", classId);
            clearStudents.ExecuteNonQuery();
        }

        using (var clearSchedules = connection.CreateCommand())
        {
            clearSchedules.Transaction = transaction;
            clearSchedules.CommandText = "DELETE FROM ClassSchedules WHERE ClassId = @id;";
            clearSchedules.Parameters.AddWithValue("@id", classId);
            clearSchedules.ExecuteNonQuery();
        }

        using (var clearWeeklySchedules = connection.CreateCommand())
        {
            clearWeeklySchedules.Transaction = transaction;
            clearWeeklySchedules.CommandText = "DELETE FROM ClassWeeklySchedules WHERE ClassId = @id;";
            clearWeeklySchedules.Parameters.AddWithValue("@id", classId);
            clearWeeklySchedules.ExecuteNonQuery();
        }

        using (var detachPayments = connection.CreateCommand())
        {
            detachPayments.Transaction = transaction;
            detachPayments.CommandText = "UPDATE Payments SET ClassId = NULL WHERE ClassId = @id;";
            detachPayments.Parameters.AddWithValue("@id", classId);
            detachPayments.ExecuteNonQuery();
        }

        using (var clearFinalizations = connection.CreateCommand())
        {
            clearFinalizations.Transaction = transaction;
            clearFinalizations.CommandText = "DELETE FROM PaymentFinalizations WHERE ClassId = @id;";
            clearFinalizations.Parameters.AddWithValue("@id", classId);
            clearFinalizations.ExecuteNonQuery();
        }

        using (var clearCarryOvers = connection.CreateCommand())
        {
            clearCarryOvers.Transaction = transaction;
            clearCarryOvers.CommandText = "DELETE FROM PaymentCarryOvers WHERE ClassId = @id;";
            clearCarryOvers.Parameters.AddWithValue("@id", classId);
            clearCarryOvers.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM Classes WHERE Id = @id;";
            command.Parameters.AddWithValue("@id", classId);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<Teacher> GetTeachers()
    {
        var result = new List<Teacher>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, FullName FROM Teachers WHERE Status = 'Active' ORDER BY FullName;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Teacher
            {
                Id = reader.GetInt32(0),
                FullName = reader.GetString(1)
            });
        }

        return result;
    }

    public void AddStudentToClass(int classId, int studentId, DateTime joinedDate)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"INSERT INTO ClassStudents(ClassId, StudentId, JoinedDate)
VALUES(@classId, @studentId, @joinedDate);";
        command.Parameters.AddWithValue("@classId", classId);
        command.Parameters.AddWithValue("@studentId", studentId);
        command.Parameters.AddWithValue("@joinedDate", joinedDate.Date.ToString("yyyy-MM-dd"));
        command.ExecuteNonQuery();
    }

    public void RemoveStudentFromClass(int classId, int studentId, AuthenticatedUser actor)
    {
        PermissionGuard.Ensure(actor, AdminPermissions.CanRemoveStudentFromClass, "Bạn không có quyền xóa học viên khỏi lớp.");

        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM ClassStudents WHERE ClassId = @classId AND StudentId = @studentId;";
        command.Parameters.AddWithValue("@classId", classId);
        command.Parameters.AddWithValue("@studentId", studentId);
        command.ExecuteNonQuery();
    }

    public void TransferStudentToClass(int fromClassId, int toClassId, int studentId, AuthenticatedUser actor, DateTime? joinedDate = null)
    {
        PermissionGuard.Ensure(actor, AdminPermissions.CanTransferClass, "Bạn không có quyền chuyển lớp.");

        if (fromClassId == toClassId)
        {
            throw new InvalidOperationException("Lớp đích phải khác lớp hiện tại.");
        }

        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();

        using (var checkSource = connection.CreateCommand())
        {
            checkSource.Transaction = transaction;
            checkSource.CommandText = @"
SELECT COUNT(1) FROM ClassStudents
WHERE ClassId = @classId AND StudentId = @studentId;";
            checkSource.Parameters.AddWithValue("@classId", fromClassId);
            checkSource.Parameters.AddWithValue("@studentId", studentId);
            if (Convert.ToInt32(checkSource.ExecuteScalar()) == 0)
            {
                throw new InvalidOperationException("Học viên không thuộc lớp nguồn.");
            }
        }

        using (var checkTarget = connection.CreateCommand())
        {
            checkTarget.Transaction = transaction;
            checkTarget.CommandText = @"
SELECT COUNT(1) FROM ClassStudents
WHERE ClassId = @classId AND StudentId = @studentId;";
            checkTarget.Parameters.AddWithValue("@classId", toClassId);
            checkTarget.Parameters.AddWithValue("@studentId", studentId);
            if (Convert.ToInt32(checkTarget.ExecuteScalar()) > 0)
            {
                throw new InvalidOperationException("Học viên đã có trong lớp đích.");
            }
        }

        using (var remove = connection.CreateCommand())
        {
            remove.Transaction = transaction;
            remove.CommandText = "DELETE FROM ClassStudents WHERE ClassId = @classId AND StudentId = @studentId;";
            remove.Parameters.AddWithValue("@classId", fromClassId);
            remove.Parameters.AddWithValue("@studentId", studentId);
            remove.ExecuteNonQuery();
        }

        using (var add = connection.CreateCommand())
        {
            add.Transaction = transaction;
            add.CommandText = @"INSERT INTO ClassStudents(ClassId, StudentId, JoinedDate)
VALUES(@classId, @studentId, @joinedDate);";
            add.Parameters.AddWithValue("@classId", toClassId);
            add.Parameters.AddWithValue("@studentId", studentId);
            add.Parameters.AddWithValue("@joinedDate", (joinedDate ?? VietnamDate.Today).Date.ToString("yyyy-MM-dd"));
            add.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<(int StudentId, string FullName, DateTime JoinedDate)> GetStudentsInClass(int classId)
    {
        var result = new List<(int, string, DateTime)>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT s.Id, s.FullName, cs.JoinedDate
FROM ClassStudents cs
INNER JOIN Students s ON s.Id = cs.StudentId
WHERE cs.ClassId = @classId
ORDER BY s.Id ASC;";
        command.Parameters.AddWithValue("@classId", classId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add((reader.GetInt32(0), reader.GetString(1), ParseJoinedDate(reader.GetString(2))));
        }

        return result;
    }

    internal static DateTime ParseJoinedDate(string value) =>
        DateTime.TryParse(value, out var parsed) ? parsed.Date : VietnamDate.Today;

    public int? GetTeacherIdByClass(int classId)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT TeacherId FROM Classes WHERE Id = @classId LIMIT 1;";
        command.Parameters.AddWithValue("@classId", classId);

        var value = command.ExecuteScalar();
        if (value is null || value == DBNull.Value)
        {
            return null;
        }

        return Convert.ToInt32(value);
    }

    private static void ValidateClassName(string className)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            throw new InvalidOperationException("Tên lớp không được để trống.");
        }
    }

    private static bool ClassNameExists(System.Data.Common.DbConnection connection, string className)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT COUNT(1)
FROM Classes
WHERE LOWER(TRIM(ClassName)) = LOWER(TRIM(@name));";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@name";
        parameter.Value = className.Trim();
        command.Parameters.Add(parameter);
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }
}
