using System.Globalization;
using System.Text;

namespace NhatDucSoftware.Core.Helpers;

/// <summary>
/// Điểm danh nhanh: mọi học viên trong lớp là Có mặt (C), trừ những em được chỉ định vắng (V).
/// Chỉ tính toán, không ghi database.
/// </summary>
public sealed class QuickAttendancePlan
{
    public Dictionary<int, string> Records { get; } = new();

    /// <summary>Học viên đã có điểm danh trước đó và sẽ bị đổi trạng thái.</summary>
    public List<QuickAttendanceChange> Changes { get; } = new();

    public List<string> Errors { get; } = new();

    public List<(int StudentId, string FullName)> AbsentStudents { get; } = new();

    public int PresentCount => Records.Values.Count(status => status == "C");

    public int AbsentCount => Records.Values.Count(status => status == "V");

    public bool AllAbsent => Records.Count > 0 && PresentCount == 0;

    public static QuickAttendancePlan Build(
        IReadOnlyList<(int StudentId, string FullName)> students,
        IReadOnlyDictionary<int, string> saved,
        IEnumerable<int>? absentStudentIds,
        IEnumerable<string>? absentStudentNames)
    {
        var plan = new QuickAttendancePlan();
        if (students.Count == 0)
        {
            plan.Errors.Add("Lớp không có học viên nào trong ngày này.");
            return plan;
        }

        var absent = new HashSet<int>();
        foreach (var id in absentStudentIds ?? Enumerable.Empty<int>())
        {
            if (students.Any(s => s.StudentId == id))
            {
                absent.Add(id);
            }
            else
            {
                plan.Errors.Add($"Học viên Id {id} không thuộc lớp trong ngày này.");
            }
        }

        foreach (var name in absentStudentNames ?? Enumerable.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var matches = MatchByName(students, name);
            if (matches.Count == 1)
            {
                absent.Add(matches[0].StudentId);
            }
            else if (matches.Count == 0)
            {
                plan.Errors.Add($"Không tìm thấy học viên '{name.Trim()}' trong lớp.");
            }
            else
            {
                var candidates = string.Join(", ", matches.Select(m => $"{m.FullName} (Id {m.StudentId})"));
                plan.Errors.Add($"Tên '{name.Trim()}' trùng nhiều học viên: {candidates}. Hãy dùng Id.");
            }
        }

        foreach (var student in students)
        {
            var status = absent.Contains(student.StudentId) ? "V" : "C";
            plan.Records[student.StudentId] = status;
            if (status == "V")
            {
                plan.AbsentStudents.Add(student);
            }

            if (saved.TryGetValue(student.StudentId, out var previous))
            {
                var normalized = (previous ?? "").Trim().ToUpperInvariant();
                if (normalized is "C" or "V" && normalized != status)
                {
                    plan.Changes.Add(new QuickAttendanceChange(student.StudentId, student.FullName, normalized, status));
                }
            }
        }

        return plan;
    }

    /// <summary>
    /// Khớp tên không phân biệt hoa thường/dấu. Ưu tiên trùng họ tên đầy đủ,
    /// sau đó tới trùng phần cuối tên (vd. "An" khớp "Nguyễn Văn An").
    /// </summary>
    public static List<(int StudentId, string FullName)> MatchByName(
        IReadOnlyList<(int StudentId, string FullName)> students,
        string name)
    {
        var key = NormalizeName(name);
        if (key.Length == 0)
        {
            return new();
        }

        var exact = students.Where(s => NormalizeName(s.FullName) == key).ToList();
        if (exact.Count > 0)
        {
            return exact;
        }

        return students
            .Where(s => NormalizeName(s.FullName).EndsWith(" " + key, StringComparison.Ordinal))
            .ToList();
    }

    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        var decomposed = value.Trim().ToLowerInvariant()
            .Replace('đ', 'd')
            .Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace)
                {
                    builder.Append(' ');
                }

                lastWasSpace = true;
                continue;
            }

            builder.Append(ch);
            lastWasSpace = false;
        }

        return builder.ToString().Trim();
    }
}

public sealed record QuickAttendanceChange(int StudentId, string FullName, string From, string To);
