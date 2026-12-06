using System.Data.Common;
using System.Globalization;
using Npgsql;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

public class HomeworkService
{
    private readonly ClassService _classes;
    private readonly GoogleDriveService _drive;
    private readonly TeacherProfileService _teachers;

    public HomeworkService(
        ClassService classes,
        GoogleDriveService drive,
        TeacherProfileService teachers)
    {
        _classes = classes;
        _drive = drive;
        _teachers = teachers;
    }

    public int CreateAssignment(int teacherId, int classId, string title, DateTime assignedOn, string kind, string prompt, string? answerKeyText)
    {
        prompt = HomeworkPromptHtml.Sanitize(prompt);
        if (!HomeworkGradingRules.TryValidateCreate(title, prompt, kind, out var error))
        {
            throw new InvalidOperationException(error);
        }

        if (prompt.Length > HomeworkPromptHtml.MaxLength)
        {
            throw new InvalidOperationException("Đề bài quá dài.");
        }

        EnsureTeaches(teacherId, classId);

        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.InsertAssignment;
        command.Parameters.AddWithValue("@classId", classId);
        command.Parameters.AddWithValue("@teacherId", teacherId);
        command.Parameters.AddWithValue("@title", title.Trim());
        command.Parameters.AddWithValue("@assignedOn", assignedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@kind", kind);
        command.Parameters.AddWithValue("@prompt", prompt.Trim());
        command.Parameters.AddWithValue("@answerKeyText", string.IsNullOrWhiteSpace(answerKeyText) ? DBNull.Value : answerKeyText.Trim());
        command.Parameters.AddWithValue("@answerKeyFileName", DBNull.Value);
        command.Parameters.AddWithValue("@answerKeyDriveFileId", DBNull.Value);
        command.Parameters.AddWithValue("@answerKeyDriveWebViewLink", DBNull.Value);
        command.Parameters.AddWithValue("@driveFolderId", DBNull.Value);
        command.Parameters.AddWithValue("@publicToken", HomeworkPublicToken.Create());
        command.Parameters.AddWithValue("@createdAt", DateTime.UtcNow.ToString("o"));
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public List<HomeworkAssignment> ListForTeacher(int teacherId, int classId)
    {
        var result = new List<HomeworkAssignment>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListForTeacher;
        command.Parameters.AddWithValue("@teacherId", teacherId);
        command.Parameters.AddWithValue("@classId", classId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(MapAssignment(reader));
        }

        return result;
    }

    public async Task DeleteAssignment(int teacherId, int assignmentId)
    {
        var assignment = RequireAssignment(teacherId, assignmentId);
        EnsureTeaches(teacherId, assignment.ClassId);
        var fileIds = ListDriveFileIds(teacherId, assignmentId);

        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();

        using (var deleteSubs = connection.CreateCommand())
        {
            deleteSubs.Transaction = transaction;
            deleteSubs.CommandText = HomeworkSql.DeleteSubmissions;
            deleteSubs.Parameters.AddWithValue("@id", assignmentId);
            deleteSubs.Parameters.AddWithValue("@teacherId", teacherId);
            deleteSubs.ExecuteNonQuery();
        }

        using var deleteAssignment = connection.CreateCommand();
        deleteAssignment.Transaction = transaction;
        deleteAssignment.CommandText = HomeworkSql.DeleteAssignment;
        deleteAssignment.Parameters.AddWithValue("@id", assignmentId);
        deleteAssignment.Parameters.AddWithValue("@teacherId", teacherId);
        if (deleteAssignment.ExecuteNonQuery() == 0)
        {
            transaction.Rollback();
            throw new InvalidOperationException("Không tìm thấy bài tập.");
        }

        transaction.Commit();

        try
        {
            HomeworkMediaService.DeleteForPrompt(teacherId, assignment.Prompt);
        }
        catch (Exception)
        {
            // The assignment row is already gone. Leftover prompt images only take space.
        }

        foreach (var fileId in fileIds.Distinct(StringComparer.Ordinal))
        {
            try
            {
                await _drive.DeleteFileAsync(fileId);
            }
            catch (Exception)
            {
                // The assignment row is already gone. A leftover Drive file can be removed later.
            }
        }
    }

    public HomeworkAssignment? GetAssignment(int teacherId, int assignmentId)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.GetAssignment;
        command.Parameters.AddWithValue("@id", assignmentId);
        command.Parameters.AddWithValue("@teacherId", teacherId);

        using var reader = command.ExecuteReader();
        return reader.Read() ? MapAssignment(reader) : null;
    }

    public HomeworkAssignment? GetByPublicToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.GetByPublicToken;
        command.Parameters.AddWithValue("@token", token.Trim());
        using var reader = command.ExecuteReader();
        return reader.Read() ? MapAssignment(reader) : null;
    }

    public HomeworkPublicView? GetPublicView(string? token)
    {
        var assignment = GetByPublicToken(token);
        return assignment is null
            ? null
            : new HomeworkPublicView(assignment.ClassName, assignment.Title, assignment.AssignedOn, assignment.Kind, assignment.Prompt);
    }

    public List<ZaloHomeworkStudent> ListClassStudents(int classId)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListClassStudents;
        command.Parameters.AddWithValue("@classId", classId);
        var result = new List<ZaloHomeworkStudent>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new ZaloHomeworkStudent(
                Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
                ReadString(reader, 1) ?? ""));
        }

        return result;
    }

    public List<ZaloHomeworkAssignmentRef> ListClassAssignments(int classId)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListClassAssignments;
        command.Parameters.AddWithValue("@classId", classId);
        var result = new List<ZaloHomeworkAssignmentRef>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var assignedOnText = ReadString(reader, 3) ?? "";
            var assignedOn = DateTime.TryParseExact(assignedOnText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? parsed
                : DateTime.TryParse(assignedOnText, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed) ? parsed : default;
            result.Add(new ZaloHomeworkAssignmentRef(
                Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
                Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
                ReadString(reader, 2) ?? "",
                assignedOn,
                ReadString(reader, 4) ?? HomeworkKind.Written));
        }

        return result;
    }

    public List<HomeworkSubmissionRow> ListRows(int teacherId, int assignmentId)
    {
        var assignment = RequireAssignment(teacherId, assignmentId);

        var result = new List<HomeworkSubmissionRow>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListRows;
        command.Parameters.AddWithValue("@assignmentId", assignmentId);
        command.Parameters.AddWithValue("@classId", assignment.ClassId);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new HomeworkSubmissionRow
            {
                StudentId = Convert.ToInt32(reader.GetValue(0)),
                StudentName = ReadString(reader, 1) ?? "",
                Score = reader.IsDBNull(2) ? null : Convert.ToDecimal(reader.GetValue(2), CultureInfo.InvariantCulture),
                ShortComment = ReadString(reader, 3),
                ReportText = ReadString(reader, 4),
                FileName = ReadString(reader, 5),
                DriveWebViewLink = ReadString(reader, 6),
                PendingFileName = ReadString(reader, 7),
                SavedDriveFileId = ReadString(reader, 8),
                PendingDriveFileId = ReadString(reader, 9),
                WorkText = ReadString(reader, 10)
            });
        }

        return result;
    }

    public void SaveWorkText(int teacherId, int assignmentId, int studentId, string? workText)
    {
        var assignment = RequireAssignment(teacherId, assignmentId);
        EnsureStudentAccess(teacherId, assignment, studentId);

        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.UpsertWorkText;
        command.Parameters.AddWithValue("@assignmentId", assignmentId);
        command.Parameters.AddWithValue("@studentId", studentId);
        command.Parameters.AddWithValue("@workText", string.IsNullOrWhiteSpace(workText) ? DBNull.Value : workText.Trim());
        command.Parameters.AddWithValue("@savedAt", DateTime.UtcNow.ToString("o"));
        command.ExecuteNonQuery();
    }

    // Text work that still needs a Gemini grade. cutoffUtc leaves recent saves alone so a teacher or a running submit can grade them first.
    public List<HomeworkAutoGradeCandidate> ListAutoGradeCandidates(DateTime cutoffUtc, DateTime legacySince, int limit)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListAutoGradeCandidates;
        command.Parameters.AddWithValue("@cutoff", cutoffUtc.ToUniversalTime().ToString("o"));
        command.Parameters.AddWithValue("@legacySince", legacySince.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@limit", limit);

        var result = new List<HomeworkAutoGradeCandidate>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new HomeworkAutoGradeCandidate(
                Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
                Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
                Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
                Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture),
                ReadString(reader, 4) ?? "",
                ReadString(reader, 5) ?? "",
                ReadString(reader, 6) ?? ""));
        }

        return result;
    }

    public void UpdateAnswerKeyText(int teacherId, int assignmentId, string? answerKeyText)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.UpdateAnswerKeyText;
        command.Parameters.AddWithValue("@answerKeyText", string.IsNullOrWhiteSpace(answerKeyText) ? DBNull.Value : answerKeyText.Trim());
        command.Parameters.AddWithValue("@id", assignmentId);
        command.Parameters.AddWithValue("@teacherId", teacherId);
        if (command.ExecuteNonQuery() == 0)
        {
            throw new InvalidOperationException("Không tìm thấy bài tập.");
        }
    }

    public async Task ReplaceAnswerKeyFile(int teacherId, int assignmentId, Stream stream, string fileName, string contentType)
    {
        var assignment = RequireAssignment(teacherId, assignmentId);
        EnsureTeaches(teacherId, assignment.ClassId);

        var upload = await UploadAsync(teacherId, assignment, stream, fileName, contentType);
        SetDriveFolder(assignmentId, upload.AssignmentFolderId);

        using (var connection = DbContext.CreateConnection())
        {
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = HomeworkSql.ReplaceAnswerKeyFile;
            command.Parameters.AddWithValue("@fileName", fileName);
            command.Parameters.AddWithValue("@driveFileId", upload.FileId);
            command.Parameters.AddWithValue("@webViewLink", (object?)upload.WebViewLink ?? DBNull.Value);
            command.Parameters.AddWithValue("@id", assignmentId);
            command.Parameters.AddWithValue("@teacherId", teacherId);
            command.ExecuteNonQuery();
        }

        if (!string.Equals(assignment.AnswerKeyDriveFileId, upload.FileId, StringComparison.Ordinal))
        {
            await _drive.DeleteFileAsync(assignment.AnswerKeyDriveFileId);
        }
    }

    public async Task StoreWrittenFile(int teacherId, int assignmentId, int studentId, Stream stream, string fileName, string contentType)
    {
        var assignment = RequireAssignment(teacherId, assignmentId);
        if (assignment.Kind != HomeworkKind.Written)
        {
            throw new InvalidOperationException("Chỉ bài viết mới tải file bài làm.");
        }

        var size = stream.CanSeek ? stream.Length : 0L;
        if (!HomeworkFileRules.IsAccepted(assignment.Kind, fileName, size, out var fileError))
        {
            throw new InvalidOperationException(fileError);
        }

        EnsureStudentAccess(teacherId, assignment, studentId);

        var existing = ListRows(teacherId, assignmentId).FirstOrDefault(r => r.StudentId == studentId);
        var oldPendingId = existing?.PendingDriveFileId;

        var upload = await UploadAsync(teacherId, assignment, stream, fileName, contentType);
        SetDriveFolder(assignmentId, upload.AssignmentFolderId);

        using (var connection = DbContext.CreateConnection())
        {
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = HomeworkSql.UpsertPendingFile;
            command.Parameters.AddWithValue("@assignmentId", assignmentId);
            command.Parameters.AddWithValue("@studentId", studentId);
            command.Parameters.AddWithValue("@pendingFileName", fileName);
            command.Parameters.AddWithValue("@pendingDriveFileId", upload.FileId);
            command.Parameters.AddWithValue("@pendingDriveWebViewLink", (object?)upload.WebViewLink ?? DBNull.Value);
            command.ExecuteNonQuery();
        }

        if (!string.IsNullOrWhiteSpace(oldPendingId)
            && !string.Equals(oldPendingId, upload.FileId, StringComparison.Ordinal))
        {
            await _drive.DeleteFileAsync(oldPendingId);
        }
    }

    public async Task SaveGrade(int teacherId, int assignmentId, int studentId, decimal? score, string? shortComment, string reportText, bool promotePendingFile = false)
    {
        var assignment = RequireAssignment(teacherId, assignmentId);
        EnsureStudentAccess(teacherId, assignment, studentId);

        if (!HomeworkGradingRules.CanGrade(assignment.Kind, assignment.AnswerKeyText, assignment.AnswerKeyDriveFileId, out var gradeError))
        {
            throw new InvalidOperationException(gradeError);
        }

        if (!HomeworkGradingRules.CanSaveGrade(score, shortComment, reportText, out var saveError))
        {
            throw new InvalidOperationException(saveError);
        }

        var gradedAt = DateTime.UtcNow.ToString("o");

        if (assignment.Kind == HomeworkKind.Speaking)
        {
            using var speakingConnection = DbContext.CreateConnection();
            speakingConnection.Open();

            using var speakingCommand = speakingConnection.CreateCommand();
            speakingCommand.CommandText = HomeworkSql.SaveSpeakingGrade;
            AddGradeParameters(speakingCommand, assignmentId, studentId, score, shortComment, reportText, gradedAt);
            speakingCommand.ExecuteNonQuery();
            return;
        }

        var commit = new HomeworkFileCommit(null, null, null, null);
        if (promotePendingFile)
        {
            var existing = ListRows(teacherId, assignmentId).FirstOrDefault(r => r.StudentId == studentId);
            commit = HomeworkSubmissionState.Commit(
                existing?.SavedDriveFileId,
                existing?.PendingDriveFileId,
                null,
                null,
                null,
                null);
        }

        using (var connection = DbContext.CreateConnection())
        {
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = promotePendingFile ? HomeworkSql.SaveWrittenGrade : HomeworkSql.SaveWrittenGradeTextOnly;
            AddGradeParameters(command, assignmentId, studentId, score, shortComment, reportText, gradedAt);
            if (command.ExecuteNonQuery() == 0)
            {
                throw new InvalidOperationException("Hãy tải bài làm trước khi lưu.");
            }
        }

        await _drive.DeleteFileAsync(commit.DriveFileIdToDelete);
    }

    public string EnsureSlipToken(int teacherId, int assignmentId, int studentId)
    {
        var assignment = RequireAssignment(teacherId, assignmentId);
        EnsureStudentAccess(teacherId, assignment, studentId);

        using var connection = DbContext.CreateConnection();
        connection.Open();
        var existing = ReadSlipToken(connection, assignmentId, studentId);
        if (!string.IsNullOrWhiteSpace(existing))
        {
            return existing;
        }

        var token = HomeworkSlipToken.Create();
        using var update = connection.CreateCommand();
        update.CommandText = HomeworkSql.SetSlipToken;
        update.Parameters.AddWithValue("@token", token);
        update.Parameters.AddWithValue("@assignmentId", assignmentId);
        update.Parameters.AddWithValue("@studentId", studentId);
        if (update.ExecuteNonQuery() == 0)
        {
            existing = ReadSlipToken(connection, assignmentId, studentId);
            if (string.IsNullOrWhiteSpace(existing))
            {
                throw new InvalidOperationException("Hãy lưu phiếu trước khi gửi link.");
            }

            return existing;
        }

        return token;
    }

    public HomeworkSlipPreview? FindSlip(string? token)
    {
        var row = ReadSlip(token);
        if (row is null)
        {
            return null;
        }

        return new HomeworkSlipPreview
        {
            StudentName = row.StudentName,
            ClassName = row.ClassName,
            Title = row.Title,
            HasPassword = !string.IsNullOrWhiteSpace(row.Password)
        };
    }

    public HomeworkSlipOpenResult OpenSlip(string? token, string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return new HomeworkSlipOpenResult { Error = StudentSlipPassword.EnterMessage };
        }

        var row = ReadSlip(token);
        if (row is null)
        {
            return new HomeworkSlipOpenResult { Error = StudentSlipPassword.NotFoundMessage };
        }

        if (string.IsNullOrWhiteSpace(row.Password))
        {
            return new HomeworkSlipOpenResult { Error = StudentSlipPassword.MissingMessage };
        }

        if (!StudentSlipPassword.Matches(row.Password, password))
        {
            return new HomeworkSlipOpenResult { Error = StudentSlipPassword.WrongMessage };
        }

        return new HomeworkSlipOpenResult
        {
            Detail = new HomeworkSlipDetail
            {
                StudentName = row.StudentName,
                ClassName = row.ClassName,
                Title = row.Title,
                Score = row.Score,
                AnswerKeyText = row.AnswerKey,
                ShortComment = row.ShortComment,
                ReportText = row.Report
            }
        };
    }

    public List<HomeworkMonthlyScore> ListMonthlyScores(int classId, int year, int month)
    {
        if (classId <= 0 || month is < 1 or > 12)
        {
            return new List<HomeworkMonthlyScore>();
        }

        var results = new List<HomeworkMonthlyScore>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListMonthlyScores;
        command.Parameters.AddWithValue("@classId", classId);
        command.Parameters.AddWithValue("@yearMonth", $"{year}-{month:D2}");

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var assignedOnText = ReadString(reader, 3) ?? "";
            results.Add(new HomeworkMonthlyScore
            {
                StudentId = Convert.ToInt32(reader.GetValue(0)),
                AssignmentId = Convert.ToInt32(reader.GetValue(1)),
                Title = ReadString(reader, 2) ?? "",
                AssignedOn = DateTime.TryParseExact(assignedOnText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : default,
                Score = reader.IsDBNull(4) ? null : Convert.ToDecimal(reader.GetValue(4), CultureInfo.InvariantCulture)
            });
        }

        return results;
    }

    private void EnsureTeaches(int teacherId, int classId)
    {
        var teaches = _classes.GetClassesByTeacher(teacherId).Any(c => c.Id == classId);
        if (!HomeworkGradingRules.CanAccess(teaches, true, out var error))
        {
            throw new InvalidOperationException(error);
        }
    }

    private void EnsureStudentAccess(int teacherId, HomeworkAssignment assignment, int studentId)
    {
        var teaches = _classes.GetClassesByTeacher(teacherId).Any(c => c.Id == assignment.ClassId);
        var inClass = IsStudentInClass(assignment.ClassId, studentId);
        if (!HomeworkGradingRules.CanAccess(teaches, inClass, out var error))
        {
            throw new InvalidOperationException(error);
        }
    }

    private static string ReadSlipToken(NpgsqlConnection connection, int assignmentId, int studentId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.GetSlipToken;
        command.Parameters.AddWithValue("@assignmentId", assignmentId);
        command.Parameters.AddWithValue("@studentId", studentId);
        return Convert.ToString(command.ExecuteScalar()) ?? "";
    }

    private static SlipRecord? ReadSlip(string? token)
    {
        var wanted = (token ?? "").Trim();
        if (wanted.Length == 0)
        {
            return null;
        }

        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.GetSlipByToken;
        command.Parameters.AddWithValue("@token", wanted);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        decimal? score = reader.IsDBNull(5) ? null : Convert.ToDecimal(reader.GetValue(5));
        return new SlipRecord(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            score,
            reader.GetString(6),
            reader.GetString(7));
    }

    private sealed record SlipRecord(
        string StudentName,
        string ClassName,
        string Title,
        string Password,
        string AnswerKey,
        decimal? Score,
        string ShortComment,
        string Report);

    private HomeworkAssignment RequireAssignment(int teacherId, int assignmentId)
    {
        return GetAssignment(teacherId, assignmentId)
            ?? throw new InvalidOperationException("Không tìm thấy bài tập.");
    }

    private static List<string> ListDriveFileIds(int teacherId, int assignmentId)
    {
        var result = new List<string>();
        using var connection = DbContext.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.ListDriveFileIds;
        command.Parameters.AddWithValue("@id", assignmentId);
        command.Parameters.AddWithValue("@teacherId", teacherId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (!reader.IsDBNull(0))
            {
                var fileId = Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(fileId))
                {
                    result.Add(fileId);
                }
            }
        }

        return result;
    }

    private static bool IsStudentInClass(int classId, int studentId)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.StudentInClass;
        command.Parameters.AddWithValue("@classId", classId);
        command.Parameters.AddWithValue("@studentId", studentId);
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    private async Task<GoogleDriveHomeworkUpload> UploadAsync(int teacherId, HomeworkAssignment assignment, Stream stream, string fileName, string contentType)
    {
        var teacher = _teachers.GetProfile(teacherId)
            ?? throw new InvalidOperationException("Không tìm thấy giáo viên.");

        return await _drive.UploadHomeworkFileAsync(
            assignment.DriveFolderId,
            teacher.FullName,
            HomeworkDrivePath.SubjectFolder(assignment.CourseName, assignment.CourseCode, assignment.ClassName),
            HomeworkDrivePath.AssignmentFolder(assignment.ClassName, assignment.Title),
            stream,
            fileName,
            contentType);
    }

    private static void SetDriveFolder(int assignmentId, string driveFolderId)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = HomeworkSql.SetDriveFolder;
        command.Parameters.AddWithValue("@driveFolderId", driveFolderId);
        command.Parameters.AddWithValue("@id", assignmentId);
        command.ExecuteNonQuery();
    }

    private static void AddGradeParameters(NpgsqlCommand command, int assignmentId, int studentId, decimal? score, string? shortComment, string reportText, string gradedAt)
    {
        var parameters = command.Parameters;
        parameters.AddWithValue("@score", (object?)score ?? DBNull.Value);
        parameters.AddWithValue("@shortComment", (object?)shortComment ?? DBNull.Value);
        parameters.AddWithValue("@reportText", reportText);
        parameters.AddWithValue("@gradedAt", gradedAt);
        parameters.AddWithValue("@assignmentId", assignmentId);
        parameters.AddWithValue("@studentId", studentId);
    }

    private static HomeworkAssignment MapAssignment(DbDataReader reader)
    {
        var assignedOnText = ReadString(reader, 7) ?? "";
        var assignedOn = DateTime.TryParseExact(assignedOnText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : DateTime.TryParse(assignedOnText, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed) ? parsed : default;

        return new HomeworkAssignment
        {
            Id = Convert.ToInt32(reader.GetValue(0)),
            ClassId = Convert.ToInt32(reader.GetValue(1)),
            ClassName = ReadString(reader, 2) ?? "",
            CourseName = ReadString(reader, 3) ?? "",
            CourseCode = ReadString(reader, 4) ?? "",
            TeacherId = Convert.ToInt32(reader.GetValue(5)),
            Title = ReadString(reader, 6) ?? "",
            AssignedOn = assignedOn,
            Kind = ReadString(reader, 8) ?? HomeworkKind.Written,
            Prompt = ReadString(reader, 9) ?? "",
            AnswerKeyText = ReadString(reader, 10),
            AnswerKeyFileName = ReadString(reader, 11),
            AnswerKeyDriveFileId = ReadString(reader, 12),
            AnswerKeyDriveWebViewLink = ReadString(reader, 13),
            DriveFolderId = ReadString(reader, 14),
            PublicToken = ReadString(reader, 15) ?? ""
        };
    }

    private static string? ReadString(DbDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }
}
