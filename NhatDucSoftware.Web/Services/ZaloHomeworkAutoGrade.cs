using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Web.Services;

public static class ZaloHomeworkAutoGrade
{
    public const string EmptyAnswer = "Hãy gửi đáp án ở dòng bên dưới tên học viên và tên bài.";
    public const string SpeakingNeedsTeacher = "Bài nói nộp video trên link bài tập.";
    public const string Failed = "Chưa chấm được bài. Hãy thử lại.";
    public const string GradeLater = "Đã lưu bài làm. Hệ thống đang chấm lại và sẽ gửi phiếu vào nhóm.";

    public static async Task<string?> TryReplyAsync(
        string? messageText,
        string chatId,
        ZaloChatService chats,
        HomeworkService homework,
        GeminiHomeworkClient gemini,
        GoogleDriveService drive,
        ILogger logger,
        string? siteOrigin)
    {
        var reply = ZaloHomeworkReplyParser.Parse(messageText);
        if (reply is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(reply.Answer))
        {
            return EmptyAnswer;
        }

        try
        {
            var classes = chats.ListLinkedClasses(chatId)
                .Select(item => new ZaloHomeworkClass(
                    item.Id,
                    item.Name,
                    homework.ListClassStudents(item.Id),
                    homework.ListClassAssignments(item.Id)))
                .ToList();
            var (target, failure) = ZaloHomeworkMatch.Find(classes, reply.StudentName, reply.AssignmentTitle);
            if (target is null)
            {
                return failure;
            }

            if (target.Kind == HomeworkKind.Speaking)
            {
                return SpeakingNeedsTeacher;
            }

            var assignment = homework.GetAssignment(target.TeacherId, target.AssignmentId)
                ?? throw new InvalidOperationException("Không tìm thấy bài tập.");
            if (!HomeworkGradingRules.CanGrade(assignment.Kind, assignment.AnswerKeyText, assignment.AnswerKeyDriveFileId, out var gradeError))
            {
                return gradeError;
            }

            try
            {
                return await GradeWrittenAsync(target, reply.Answer, homework, gemini, drive, siteOrigin, logger);
            }
            catch (Exception ex) when (ex is not InvalidOperationException || HomeworkAutoRetry.IsTransientGrade(ex))
            {
                // The answer is saved by now; HomeworkAutoGradeWorker grades it again and sends the slip.
                logger.LogWarning(ex, "Chưa chấm được bài Zalo trong nhóm {ChatId}. Bài sẽ được tự chấm lại.", chatId);
                return GradeLater;
            }
        }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning(ex, "Không chấm được bài Zalo trong nhóm {ChatId}.", chatId);
            return ex.Message;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không chấm được bài Zalo trong nhóm {ChatId}.", chatId);
            return Failed;
        }
    }

    public static async Task<string> GradeWrittenAsync(
        ZaloHomeworkTarget target,
        string answer,
        HomeworkService homework,
        GeminiHomeworkClient gemini,
        GoogleDriveService drive,
        string? siteOrigin,
        ILogger? logger = null)
    {
        var assignment = homework.GetAssignment(target.TeacherId, target.AssignmentId)
            ?? throw new InvalidOperationException("Không tìm thấy bài tập.");
        if (!HomeworkGradingRules.CanGrade(assignment.Kind, assignment.AnswerKeyText, assignment.AnswerKeyDriveFileId, out var gradeError))
        {
            throw new InvalidOperationException(gradeError);
        }

        homework.SaveWorkText(target.TeacherId, target.AssignmentId, target.StudentId, answer);

        byte[]? answerKeyBytes = null;
        string? answerKeyMime = null;
        if (!string.IsNullOrWhiteSpace(assignment.AnswerKeyDriveFileId))
        {
            answerKeyBytes = await drive.DownloadFileAsync(assignment.AnswerKeyDriveFileId);
            answerKeyMime = MimeFromFileName(assignment.AnswerKeyFileName);
        }

        var draft = await GradeUntilCompleteAsync(
            () => gemini.GradeAsync(
                assignment.Kind,
                assignment.ClassName,
                assignment.Title,
                target.StudentName,
                assignment.Prompt,
                assignment.AnswerKeyText,
                answerKeyBytes,
                answerKeyMime,
                Array.Empty<byte>(),
                "text/plain",
                answer),
            logger);
        var scoreText = draft.Score?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "";
        var report = GeminiGradeParser.NormalizeReport(draft.ReportText, scoreText);
        await homework.SaveGrade(target.TeacherId, target.AssignmentId, target.StudentId, draft.Score, draft.ShortComment, report);
        return SlipNotice(homework, target, assignment, siteOrigin);
    }

    public static async Task<string> GradeSpeakingAsync(
        ZaloHomeworkTarget target,
        byte[] media,
        string mime,
        HomeworkService homework,
        GeminiHomeworkClient gemini,
        string? siteOrigin,
        ILogger? logger = null)
    {
        var assignment = homework.GetAssignment(target.TeacherId, target.AssignmentId)
            ?? throw new InvalidOperationException("Không tìm thấy bài tập.");
        if (!HomeworkGradingRules.CanGrade(assignment.Kind, assignment.AnswerKeyText, assignment.AnswerKeyDriveFileId, out var gradeError))
        {
            throw new InvalidOperationException(gradeError);
        }

        var draft = await GradeUntilCompleteAsync(
            () => gemini.GradeAsync(
                assignment.Kind,
                assignment.ClassName,
                assignment.Title,
                target.StudentName,
                assignment.Prompt,
                null,
                null,
                null,
                media,
                mime),
            logger);
        var scoreText = draft.Score?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "";
        var report = GeminiGradeParser.NormalizeReport(draft.ReportText, scoreText);
        await homework.SaveGrade(target.TeacherId, target.AssignmentId, target.StudentId, draft.Score, draft.ShortComment, report);
        return SlipNotice(homework, target, assignment, siteOrigin);
    }

    private static Task<GeminiGradeDraft> GradeUntilCompleteAsync(Func<Task<GeminiGradeDraft>> grade, ILogger? logger)
    {
        return HomeworkAutoRetry.UntilAsync(
            grade,
            HomeworkAutoRetry.IsComplete,
            HomeworkAutoRetry.IsTransientGrade,
            onRetry: (exception, attempt) => logger?.LogWarning(exception, "Chấm bài lần {Attempt} chưa được.", attempt));
    }

    private static string SlipNotice(HomeworkService homework, ZaloHomeworkTarget target, HomeworkAssignment assignment, string? siteOrigin)
    {
        var token = homework.EnsureSlipToken(target.TeacherId, target.AssignmentId, target.StudentId);
        return HomeworkResultMessage.BuildLink(
            assignment.ClassName,
            assignment.Title,
            target.StudentName,
            HomeworkSlipLink.For(siteOrigin, token));
    }

    private static string MimeFromFileName(string? fileName)
    {
        var ext = Path.GetExtension(fileName ?? "").TrimStart('.').ToLowerInvariant();
        return ext switch
        {
            "jpg" or "jpeg" => "image/jpeg",
            "png" => "image/png",
            "webp" => "image/webp",
            "pdf" => "application/pdf",
            "txt" => "text/plain",
            _ => "application/octet-stream"
        };
    }
}
