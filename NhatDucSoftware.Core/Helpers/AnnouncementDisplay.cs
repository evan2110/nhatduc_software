using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace NhatDucSoftware.Core.Helpers;

public static class AnnouncementDisplay
{
    public const int NewForDays = 3;

    /// <summary>CreatedAt is stored as a UTC round-trip string.</summary>
    public static DateTime? ParseCreatedAtUtc(string? createdAt)
    {
        if (string.IsNullOrWhiteSpace(createdAt)
            || !DateTime.TryParse(createdAt, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return null;
        }

        return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
    }

    /// <summary>True while the post is less than three days old.</summary>
    public static bool IsNew(string? createdAt, DateTime utcNow)
    {
        var created = ParseCreatedAtUtc(createdAt);
        if (created is null)
        {
            return false;
        }

        var age = utcNow - created.Value;
        return age >= TimeSpan.Zero && age < TimeSpan.FromDays(NewForDays);
    }

    /// <summary>Vietnam-time "dd/MM/yyyy HH:mm", whatever the server's time zone.</summary>
    public static string FormatCreatedAt(string? createdAt)
    {
        var created = ParseCreatedAtUtc(createdAt);
        return created is null ? createdAt ?? "" : VietnamDate.FromUtc(created.Value).ToString("dd/MM/yyyy HH:mm");
    }

    /// <summary>The post's text without markup, cut to maxLength characters.</summary>
    public static string Excerpt(string? html, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "";
        }

        var text = Regex.Replace(html, @"<(br|/p|/div|/li|/h[1-6])\b[^>]*>", " ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", "");
        text = WebUtility.HtmlDecode(text).Replace(' ', ' ');
        text = Regex.Replace(text, @"\s+", " ").Trim();

        return text.Length <= maxLength ? text : text[..maxLength].TrimEnd() + "…";
    }
}
