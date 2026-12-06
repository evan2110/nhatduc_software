using System.Data.Common;
using System.Globalization;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

public class EvaluationService
{
    public void Save(int studentId, int classId, int teacherId, decimal? score, string? comment)
    {
        Save(studentId, classId, teacherId, score, comment, DateTime.UtcNow.Year, DateTime.UtcNow.Month);
    }

    public void Save(int studentId, int classId, int teacherId, decimal? score, string? comment, int year, int month)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();

        // Mỗi học viên / lớp / tháng chỉ giữ một đánh giá: xoá bản cũ (kể cả bản trùng từ trước) rồi ghi bản mới.
        using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = @"DELETE FROM StudentEvaluations
WHERE StudentId = @studentId AND ClassId = @classId AND LEFT(CreatedAt::text, 7) = @yearMonth;";
            clear.Parameters.AddWithValue("@studentId", studentId);
            clear.Parameters.AddWithValue("@classId", classId);
            clear.Parameters.AddWithValue("@yearMonth", $"{year}-{month:D2}");
            clear.ExecuteNonQuery();
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = @"INSERT INTO StudentEvaluations(StudentId, ClassId, TeacherId, Score, Comment, CreatedAt)
VALUES(@studentId, @classId, @teacherId, @score, @comment, @createdAt);";
        command.Parameters.AddWithValue("@studentId", studentId);
        command.Parameters.AddWithValue("@classId", classId);
        command.Parameters.AddWithValue("@teacherId", teacherId);
        command.Parameters.AddWithValue("@score", (object?)score ?? DBNull.Value);
        command.Parameters.AddWithValue("@comment", (object?)comment ?? DBNull.Value);

        var createdAt = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        command.Parameters.AddWithValue("@createdAt", createdAt.ToString("o"));
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public List<StudentEvaluationRow> GetByStudent(int studentId)
    {
        var results = new List<StudentEvaluationRow>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT COALESCE(c.ClassName, ''),
       COALESCE(t.FullName, ''),
       se.Score,
       se.Comment,
       se.CreatedAt
FROM StudentEvaluations se
LEFT JOIN Classes c ON c.Id = se.ClassId
LEFT JOIN Teachers t ON t.Id = se.TeacherId
WHERE se.StudentId = @studentId
ORDER BY se.CreatedAt DESC;";
        command.Parameters.AddWithValue("@studentId", studentId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(MapRow(reader));
        }

        return results;
    }

    public List<StudentEvaluationRow> GetByStudentInMonth(int studentId, int year, int month)
    {
        if (month is < 1 or > 12)
        {
            return new List<StudentEvaluationRow>();
        }

        var results = new List<StudentEvaluationRow>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT COALESCE(c.ClassName, ''),
       COALESCE(t.FullName, ''),
       se.Score,
       se.Comment,
       se.CreatedAt
FROM (
    SELECT DISTINCT ON (x.ClassId) x.*
    FROM StudentEvaluations x
    WHERE x.StudentId = @studentId
      AND LEFT(x.CreatedAt::text, 7) = @yearMonth
    ORDER BY x.ClassId, x.CreatedAt DESC, x.Id DESC
) se
LEFT JOIN Classes c ON c.Id = se.ClassId
LEFT JOIN Teachers t ON t.Id = se.TeacherId
ORDER BY c.ClassName ASC;";

        command.Parameters.AddWithValue("@studentId", studentId);
        command.Parameters.AddWithValue("@yearMonth", $"{year}-{month:D2}");

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(MapRow(reader));
        }

        return results;
    }

    public List<ClassStudentEvaluationRow> GetByClassInMonth(int classId, int year, int month)
    {
        if (classId <= 0 || month is < 1 or > 12)
        {
            return new List<ClassStudentEvaluationRow>();
        }

        var results = new List<ClassStudentEvaluationRow>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT s.Id,
       s.FullName,
       e.Score,
       e.Comment,
       COALESCE(t.FullName, ''),
       e.CreatedAt
FROM ClassStudents cs
INNER JOIN Students s ON s.Id = cs.StudentId
LEFT JOIN LATERAL (
    SELECT se.Score, se.Comment, se.TeacherId, se.CreatedAt
    FROM StudentEvaluations se
    WHERE se.StudentId = cs.StudentId
      AND se.ClassId = cs.ClassId
      AND LEFT(se.CreatedAt::text, 7) = @yearMonth
    ORDER BY se.CreatedAt DESC, se.Id DESC
    LIMIT 1
) e ON true
LEFT JOIN Teachers t ON t.Id = e.TeacherId
WHERE cs.ClassId = @classId
ORDER BY s.FullName ASC, s.Id ASC;";

        command.Parameters.AddWithValue("@classId", classId);
        command.Parameters.AddWithValue("@yearMonth", $"{year}-{month:D2}");

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new ClassStudentEvaluationRow
            {
                StudentId = Convert.ToInt32(reader.GetValue(0)),
                FullName = ReadString(reader, 1),
                Diem = ReadScore(reader, 2),
                NhanXet = ReadString(reader, 3),
                GiaoVien = ReadString(reader, 4),
                Ngay = reader.IsDBNull(5) ? "" : ReadDate(reader, 5)
            });
        }

        return results;
    }

    // Điểm từng bài tập (giao trong tháng) của một học viên, mọi lớp đang học; bài chưa nộp/chưa chấm có Score = null.
    public List<HomeworkMonthlyScore> GetHomeworkScoresByStudentInMonth(int studentId, int year, int month)
    {
        var results = new List<HomeworkMonthlyScore>();
        if (studentId <= 0 || month is < 1 or > 12)
        {
            return results;
        }

        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListMonthlyScoresForStudent;
        command.Parameters.AddWithValue("@studentId", studentId);
        command.Parameters.AddWithValue("@yearMonth", $"{year}-{month:D2}");

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var assignedOnText = ReadString(reader, 3);
            results.Add(new HomeworkMonthlyScore
            {
                StudentId = Convert.ToInt32(reader.GetValue(0)),
                AssignmentId = Convert.ToInt32(reader.GetValue(1)),
                Title = ReadString(reader, 2),
                AssignedOn = DateTime.TryParseExact(assignedOnText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : default,
                Score = reader.IsDBNull(4) ? null : Convert.ToDecimal(reader.GetValue(4), CultureInfo.InvariantCulture),
                ClassId = Convert.ToInt32(reader.GetValue(5)),
                ClassName = ReadString(reader, 6)
            });
        }

        return results;
    }

    private static StudentEvaluationRow MapRow(DbDataReader reader)
    {
        return new StudentEvaluationRow
        {
            Lop = ReadString(reader, 0),
            GiaoVien = ReadString(reader, 1),
            Diem = ReadScore(reader, 2),
            NhanXet = ReadString(reader, 3),
            Ngay = ReadDate(reader, 4)
        };
    }

    private static string ReadString(DbDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return "";
        }

        return Convert.ToString(reader.GetValue(ordinal)) ?? "";
    }

    private static string ReadScore(DbDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return "";
        }

        return reader.GetValue(ordinal) switch
        {
            decimal d => d.ToString("0.#"),
            double d => d.ToString("0.#"),
            float f => f.ToString("0.#"),
            int i => i.ToString(),
            long l => l.ToString(),
            _ => Convert.ToString(reader.GetValue(ordinal)) ?? ""
        };
    }

    private static string ReadDate(DbDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return "";
        }

        var value = reader.GetValue(ordinal);
        if (value is DateTime dt)
        {
            return dt.ToLocalTime().ToString("dd/MM/yyyy");
        }

        var text = Convert.ToString(value) ?? "";
        if (DateTime.TryParse(text, out var parsed))
        {
            return parsed.ToLocalTime().ToString("dd/MM/yyyy");
        }

        return text.Length > 10 ? text[..10] : text;
    }
}

public class StudentEvaluationRow
{
    public string Lop { get; set; } = "";
    public string GiaoVien { get; set; } = "";
    public string Diem { get; set; } = "";
    public string NhanXet { get; set; } = "";
    public string Ngay { get; set; } = "";
}

public class ClassStudentEvaluationRow
{
    public int StudentId { get; set; }
    public string FullName { get; set; } = "";
    public int ClassId { get; set; }
    public string ClassName { get; set; } = "";
    public string Diem { get; set; } = "";
    public string NhanXet { get; set; } = "";
    public string GiaoVien { get; set; } = "";
    public string Ngay { get; set; } = "";

    public bool HasComment => !string.IsNullOrWhiteSpace(NhanXet);
}
