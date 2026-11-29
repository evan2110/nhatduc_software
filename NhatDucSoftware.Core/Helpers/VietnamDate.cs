namespace NhatDucSoftware.Core.Helpers;

/// <summary>
/// Giờ Việt Nam (UTC+7), không phụ thuộc múi giờ của máy chủ.
/// Máy chủ Render chạy UTC: DateTime.Today/Now ở đó lệch 7 tiếng, nên 0h–7h sáng
/// "hôm nay" vẫn là ngày hôm trước. Mọi logic theo ngày phải dùng lớp này.
/// </summary>
public static class VietnamDate
{
    private static readonly TimeZoneInfo? Zone = FindZone();

    public static DateTime Now => FromUtc(DateTime.UtcNow);

    public static DateTime Today => Now.Date;

    public static DateTime FromUtc(DateTime utc)
    {
        utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var local = Zone is null ? utc.AddHours(7) : TimeZoneInfo.ConvertTimeFromUtc(utc, Zone);
        return DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
    }

    private static TimeZoneInfo? FindZone()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return null;
    }
}
