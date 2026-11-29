using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Web.Services;

public static class ZaloSendRetry
{
    public static Task SendAsync(ZaloBotDirectory bots, string? botKey, string chatId, string text, ILogger? logger = null, IReadOnlyList<ZaloTextStyle>? styles = null)
    {
        return HomeworkAutoRetry.UntilAsync(
            async () =>
            {
                await bots.SendTextToAsync(botKey, chatId, text, styles);
                return true;
            },
            static sent => sent,
            HomeworkAutoRetry.IsTransientSend,
            onRetry: (exception, attempt) => logger?.LogWarning(exception, "Gửi Zalo lần {Attempt} chưa được.", attempt));
    }
}
