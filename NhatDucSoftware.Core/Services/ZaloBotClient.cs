using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NhatDucSoftware.Core.Helpers;

namespace NhatDucSoftware.Core.Services;

public static class ZaloBotRequest
{
    public static string SendMessageEndpoint(string token) =>
        $"https://bot-api.zaloplatforms.com/bot{token}/sendMessage";

    public static string SetWebhookEndpoint(string token) =>
        $"https://bot-api.zaloplatforms.com/bot{token}/setWebhook";
}

/// <summary>
/// One text_styles run of Zalo sendMessage. Start and Len count UTF-16 code units,
/// which is how .NET strings index, so an emoji takes 2.
/// </summary>
public sealed record ZaloTextStyle(int Start, int Len, IReadOnlyList<string> St);

public static class ZaloStyle
{
    public const string Bold = "b";
    public const string Large = "f_18";
    public const string Red = "c_db342e";
    public const string Green = "c_15a85f";
    public const string Orange = "c_f27806";
}

public sealed class ZaloBotClient
{
    public const string NotConfiguredMessage = "Chưa cấu hình Zalo Bot.";
    public const string SendFailedMessage = "Zalo chưa nhận được tin kết quả.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly HttpClient _http;
    private readonly string _token;
    private readonly string _chatId;
    private readonly ILogger<ZaloBotClient>? _logger;

    public ZaloBotClient(HttpClient http, string token, string chatId, ILogger<ZaloBotClient>? logger = null)
    {
        _http = http;
        _token = token ?? "";
        _chatId = chatId ?? "";
        _logger = logger;
    }

    public Task SendTextAsync(string text, CancellationToken cancellationToken = default)
    {
        return SendTextToAsync(_chatId, text, cancellationToken);
    }

    public Task SendTextToAsync(string chatId, string text, CancellationToken cancellationToken = default)
    {
        return SendTextToAsync(chatId, text, null, cancellationToken);
    }

    public async Task SendTextToAsync(string chatId, string text, IReadOnlyList<ZaloTextStyle>? styles, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_token) || string.IsNullOrWhiteSpace(chatId))
        {
            throw new InvalidOperationException(NotConfiguredMessage);
        }

        var chunks = HomeworkResultMessage.Split(text);
        // Style offsets point into the whole text, so they only hold when it goes out
        // as one unchanged chunk. Otherwise send plain rather than style the wrong letters.
        var keepStyles = styles is { Count: > 0 } && chunks.Count == 1 && chunks[0] == text;
        foreach (var chunk in chunks)
        {
            await SendChunkAsync(chatId, chunk, keepStyles ? styles : null, cancellationToken);
        }
    }

    public async Task SetWebhookAsync(string url, string secret, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_token))
        {
            throw new InvalidOperationException(NotConfiguredMessage);
        }

        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Webhook URL phải là HTTPS công khai.");
        }

        if (string.IsNullOrWhiteSpace(secret) || secret.Length is < 8 or > 256)
        {
            throw new InvalidOperationException("secret_token phải dài từ 8 đến 256 ký tự.");
        }

        var payload = JsonSerializer.Serialize(new { url, secret_token = secret }, JsonOptions);
        using var request = new HttpRequestMessage(HttpMethod.Post, ZaloBotRequest.SetWebhookEndpoint(_token));
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var description = "";
        var accepted = response.IsSuccessStatusCode && IsOk(body, out description);
        if (!accepted)
        {
            _logger?.LogWarning("Zalo setWebhook failed with HTTP {StatusCode}: {Description}", (int)response.StatusCode, description);
            throw new InvalidOperationException("Không đăng ký được webhook Zalo.");
        }
    }

    private async Task SendChunkAsync(string chatId, string text, IReadOnlyList<ZaloTextStyle>? styles, CancellationToken cancellationToken)
    {
        var payload = styles is null
            ? JsonSerializer.Serialize(new { chat_id = chatId, text }, JsonOptions)
            : JsonSerializer.Serialize(new
            {
                chat_id = chatId,
                text,
                text_styles = styles.Select(style => new { start = style.Start, len = style.Len, st = style.St })
            }, JsonOptions);
        using var request = new HttpRequestMessage(HttpMethod.Post, ZaloBotRequest.SendMessageEndpoint(_token));
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var description = "";
        var accepted = response.IsSuccessStatusCode && IsOk(body, out description);
        if (!accepted)
        {
            _logger?.LogWarning("Zalo sendMessage failed with HTTP {StatusCode}: {Description}", (int)response.StatusCode, description);
            throw new InvalidOperationException(SendFailedMessage);
        }
    }

    private static bool IsOk(string body, out string description)
    {
        description = "";
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("description", out var descriptionElement))
            {
                description = descriptionElement.GetString() ?? "";
            }

            return document.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            description = "Phản hồi không phải JSON.";
            return false;
        }
    }
}
