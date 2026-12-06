using System.Collections.Concurrent;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Web.Services;

// Grades written homework that was saved without a score or comment (Gemini failed, no answer key yet,
// or the student changed the answer), then sends the slip link to the class Zalo group.
// A submission is finished only when its grade is saved and the slip has reached Zalo; until then it is retried.
public sealed class HomeworkAutoGradeWorker : BackgroundService
{
    // Leaves fresh saves alone so a teacher pressing Chấm, or a link submit still grading, finishes first.
    public static readonly TimeSpan GracePeriod = TimeSpan.FromMinutes(5);
    // Rows saved before WorkTextSavedAt existed are picked up only for assignments this recent.
    public const int LegacyDays = 14;
    private const int BatchSize = 10;
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<HomeworkAutoGradeWorker> _logger;
    private readonly Dictionary<(int AssignmentId, int StudentId), Attempt> _gradeAttempts = new();
    private readonly ConcurrentDictionary<Guid, PendingSlip> _pendingSlips = new();

    public HomeworkAutoGradeWorker(IServiceScopeFactory scopes, ILogger<HomeworkAutoGradeWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    // A slip whose grade is saved but whose Zalo send failed. The worker keeps sending it until Zalo takes it.
    public void QueueSlip(int classId, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _pendingSlips[Guid.NewGuid()] = new PendingSlip(classId, text, 0, DateTime.UtcNow);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the app finish starting before the first sweep.
        await Delay(TimeSpan.FromSeconds(30), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SendPendingSlipsAsync(stoppingToken);
                await GradeCandidatesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Vòng tự chấm bài tập bị lỗi.");
            }

            await Delay(SweepInterval, stoppingToken);
        }
    }

    private async Task GradeCandidatesAsync(CancellationToken stoppingToken)
    {
        List<HomeworkAutoGradeCandidate> candidates;
        using (var scope = _scopes.CreateScope())
        {
            var homework = scope.ServiceProvider.GetRequiredService<HomeworkService>();
            candidates = homework.ListAutoGradeCandidates(
                DateTime.UtcNow - GracePeriod,
                VietnamDate.Today.AddDays(-LegacyDays),
                BatchSize * 5);
        }

        ForgetFinished(candidates);

        var now = DateTime.UtcNow;
        var due = candidates
            .Where(c => !_gradeAttempts.TryGetValue((c.AssignmentId, c.StudentId), out var attempt) || attempt.NextAt <= now)
            .Take(BatchSize)
            .ToList();

        foreach (var candidate in due)
        {
            stoppingToken.ThrowIfCancellationRequested();
            await GradeOneAsync(candidate);
        }
    }

    // A row that no longer shows up was graded elsewhere (teacher, link submit) or removed: drop its retry state.
    private void ForgetFinished(List<HomeworkAutoGradeCandidate> candidates)
    {
        var open = candidates.Select(c => (c.AssignmentId, c.StudentId)).ToHashSet();
        foreach (var key in _gradeAttempts.Keys.Where(key => !open.Contains(key)).ToList())
        {
            _gradeAttempts.Remove(key);
        }
    }

    private async Task GradeOneAsync(HomeworkAutoGradeCandidate candidate)
    {
        var key = (candidate.AssignmentId, candidate.StudentId);
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;
        var target = new ZaloHomeworkTarget(
            candidate.ClassId,
            candidate.ClassName,
            candidate.StudentId,
            candidate.StudentName,
            candidate.AssignmentId,
            candidate.TeacherId,
            HomeworkKind.Written);

        string slip;
        try
        {
            slip = await ZaloHomeworkAutoGrade.GradeWrittenAsync(
                target,
                candidate.WorkText,
                services.GetRequiredService<HomeworkService>(),
                services.GetRequiredService<GeminiHomeworkClient>(),
                services.GetRequiredService<GoogleDriveService>(),
                HomeworkSlipLink.SiteOrigin(),
                _logger);
        }
        catch (Exception ex)
        {
            var failures = (_gradeAttempts.TryGetValue(key, out var previous) ? previous.Failures : 0) + 1;
            var wait = HomeworkAutoGradeBackoff.Delay(failures);
            _gradeAttempts[key] = new Attempt(failures, DateTime.UtcNow + wait);
            _logger.LogWarning(
                ex,
                "Tự chấm chưa được bài {AssignmentId} của học viên {StudentId} (lần {Failures}). Thử lại sau {Wait}.",
                candidate.AssignmentId,
                candidate.StudentId,
                failures,
                wait);
            return;
        }

        _gradeAttempts.Remove(key);
        _logger.LogInformation(
            "Đã tự chấm bài {AssignmentId} của học viên {StudentId}.",
            candidate.AssignmentId,
            candidate.StudentId);

        if (!await TrySendSlipAsync(services, candidate.ClassId, slip))
        {
            QueueSlip(candidate.ClassId, slip);
        }
    }

    private async Task SendPendingSlipsAsync(CancellationToken stoppingToken)
    {
        var now = DateTime.UtcNow;
        foreach (var (id, slip) in _pendingSlips.ToArray())
        {
            stoppingToken.ThrowIfCancellationRequested();
            if (slip.NextAt > now)
            {
                continue;
            }

            using var scope = _scopes.CreateScope();
            if (await TrySendSlipAsync(scope.ServiceProvider, slip.ClassId, slip.Text))
            {
                _pendingSlips.TryRemove(id, out _);
                continue;
            }

            var failures = slip.Failures + 1;
            _pendingSlips[id] = slip with { Failures = failures, NextAt = DateTime.UtcNow + HomeworkAutoGradeBackoff.Delay(failures) };
        }
    }

    // True once the slip is in Zalo, or when the class has no Zalo group (nothing to send to).
    private async Task<bool> TrySendSlipAsync(IServiceProvider services, int classId, string text)
    {
        var chats = services.GetRequiredService<ZaloChatService>();
        var chatId = chats.GetChatId(classId);
        if (string.IsNullOrWhiteSpace(chatId))
        {
            _logger.LogInformation("Lớp {ClassId} chưa gắn nhóm Zalo nên phiếu tự chấm không được gửi.", classId);
            return true;
        }

        try
        {
            await ZaloSendRetry.SendAsync(services.GetRequiredService<ZaloBotDirectory>(), chats.BotKeyFor(chatId), chatId, text, _logger);
            return true;
        }
        catch (InvalidOperationException ex) when (ex.Message == ZaloBotClient.NotConfiguredMessage)
        {
            _logger.LogWarning("Chưa cấu hình Zalo Bot nên phiếu tự chấm của lớp {ClassId} chưa gửi được.", classId);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Chưa gửi được phiếu tự chấm vào nhóm Zalo của lớp {ClassId}.", classId);
            return false;
        }
    }

    private static async Task Delay(TimeSpan wait, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(wait, stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private sealed record Attempt(int Failures, DateTime NextAt);

    private sealed record PendingSlip(int ClassId, string Text, int Failures, DateTime NextAt);
}
