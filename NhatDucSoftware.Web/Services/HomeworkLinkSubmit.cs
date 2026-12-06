using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Web.Services;

public sealed class HomeworkLinkSubmit
{
    private readonly HomeworkService _homework;
    private readonly GeminiHomeworkClient _gemini;
    private readonly GoogleDriveService _drive;
    private readonly ZaloBotDirectory _bots;
    private readonly ZaloChatService _chats;
    private readonly ILogger<HomeworkLinkSubmit> _logger;
    private readonly HomeworkAutoGradeWorker _worker;

    public HomeworkLinkSubmit(
        HomeworkService homework,
        GeminiHomeworkClient gemini,
        GoogleDriveService drive,
        ZaloBotDirectory bots,
        ZaloChatService chats,
        ILogger<HomeworkLinkSubmit> logger,
        HomeworkAutoGradeWorker worker)
    {
        _worker = worker;
        _homework = homework;
        _gemini = gemini;
        _drive = drive;
        _bots = bots;
        _chats = chats;
        _logger = logger;
    }

    public async Task<string> Submit(string? token, string? studentName, string? answer)
    {
        if (string.IsNullOrWhiteSpace(studentName))
        {
            return "Hãy nhập họ và tên học viên.";
        }

        if (string.IsNullOrWhiteSpace(answer))
        {
            return "Hãy nhập đáp án.";
        }

        var assignment = _homework.GetByPublicToken(token);
        if (assignment is null)
        {
            return "Không tìm thấy bài tập.";
        }

        if (assignment.Kind != HomeworkKind.Written)
        {
            return "Bài nói không nộp trên trang này.";
        }

        var (student, nameError) = ZaloHomeworkMatch.VerifyStudent(
            _homework.ListClassStudents(assignment.ClassId),
            studentName);
        if (student is null)
        {
            return nameError ?? ZaloHomeworkMatch.StudentNotInClass;
        }

        var target = new ZaloHomeworkTarget(
            assignment.ClassId,
            assignment.ClassName,
            student.Id,
            student.Name,
            assignment.Id,
            assignment.TeacherId,
            assignment.Kind);

        if (!HomeworkGradingRules.CanGrade(assignment.Kind, assignment.AnswerKeyText, assignment.AnswerKeyDriveFileId, out _))
        {
            _homework.SaveWorkText(target.TeacherId, target.AssignmentId, target.StudentId, answer);
            return AwaitingAnswerKey;
        }

        string slip;
        try
        {
            slip = await ZaloHomeworkAutoGrade.GradeWrittenAsync(target, answer, _homework, _gemini, _drive, HomeworkSlipLink.SiteOrigin(), _logger);
        }
        catch (Exception ex)
        {
            // The answer is saved; HomeworkAutoGradeWorker grades it again and sends the slip.
            _logger.LogWarning(ex, "Không chấm được bài nộp từ link {Token}. Bài sẽ được tự chấm lại.", token);
            return GradeLater;
        }

        var chatId = _chats.GetChatId(assignment.ClassId);
        if (string.IsNullOrWhiteSpace(chatId))
        {
            return "Đã nộp bài. Lớp chưa gắn nhóm Zalo.";
        }

        try
        {
            await ZaloSendRetry.SendAsync(_bots, _chats.BotKeyFor(chatId), chatId, slip, _logger);
            return "Đã nộp bài. Phiếu đã gửi vào nhóm Zalo.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không gửi được phiếu bài nộp từ link vào nhóm Zalo. Phiếu sẽ được gửi lại.");
            _worker.QueueSlip(assignment.ClassId, slip);
            return "Đã nộp bài. Phiếu sẽ được gửi lại vào nhóm Zalo.";
        }
    }

    public const string AwaitingAnswerKey = "Đã nộp bài. Bài sẽ được chấm tự động khi giáo viên có đáp án, phiếu sẽ gửi vào nhóm Zalo.";
    public const string GradeLater = "Đã lưu bài làm. Hệ thống đang chấm lại và sẽ gửi phiếu vào nhóm Zalo.";

    public async Task<string> SubmitSpeaking(string? token, string? studentName, byte[]? media, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(studentName))
        {
            return "Hãy nhập họ và tên học viên.";
        }

        var assignment = _homework.GetByPublicToken(token);
        if (assignment is null)
        {
            return "Không tìm thấy bài tập.";
        }

        if (assignment.Kind != HomeworkKind.Speaking)
        {
            return "Đây là bài viết. Hãy nhập đáp án.";
        }

        if (!HomeworkSpeakingUpload.TryAccept(fileName, media?.LongLength ?? 0, out var fileError))
        {
            return fileError;
        }

        var (student, nameError) = ZaloHomeworkMatch.VerifyStudent(
            _homework.ListClassStudents(assignment.ClassId),
            studentName);
        if (student is null)
        {
            return nameError ?? ZaloHomeworkMatch.StudentNotInClass;
        }

        var target = new ZaloHomeworkTarget(
            assignment.ClassId,
            assignment.ClassName,
            student.Id,
            student.Name,
            assignment.Id,
            assignment.TeacherId,
            assignment.Kind);

        string slip;
        try
        {
            slip = await ZaloHomeworkAutoGrade.GradeSpeakingAsync(
                target,
                media ?? Array.Empty<byte>(),
                HomeworkSpeakingUpload.Mime(fileName),
                _homework,
                _gemini,
                HomeworkSlipLink.SiteOrigin(),
                _logger);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Không chấm được bài nói nộp từ link {Token}.", token);
            return ex.Message;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogWarning(ex, "Không chấm được bài nói nộp từ link {Token}.", token);
            return "Gemini chấm quá lâu. Hãy thử lại.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không chấm được bài nói nộp từ link {Token}.", token);
            return "Chưa chấm được bài. Hãy thử lại.";
        }

        var chatId = _chats.GetChatId(assignment.ClassId);
        if (string.IsNullOrWhiteSpace(chatId))
        {
            return "Đã nộp bài. Lớp chưa gắn nhóm Zalo.";
        }

        try
        {
            await ZaloSendRetry.SendAsync(_bots, _chats.BotKeyFor(chatId), chatId, slip, _logger);
            return "Đã nộp bài. Phiếu đã gửi vào nhóm Zalo.";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không gửi được phiếu bài nói từ link vào nhóm Zalo.");
            return "Đã nộp bài. Zalo chưa nhận được phiếu.";
        }
    }
}
