using System.Globalization;

namespace NhatDucSoftware.Core.Helpers;

/// <summary>
/// Ngày dùng cho chấm công / điểm danh bổ sung: chỉ hôm nay hoặc các ngày trước đó (giờ Việt Nam).
/// </summary>
public static class EntryDate
{
    private static readonly string[] Formats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy"];

    /// <summary>
    /// Nhận "yyyy-MM-dd", "dd/MM/yyyy", "hôm nay"/"today", "hôm qua"/"yesterday", "hôm kia".
    /// </summary>
    public static DateTime Parse(string? value, DateTime today)
    {
        var text = QuickAttendancePlan.NormalizeName(value);
        switch (text)
        {
            case "" or "today" or "hom nay" or "homnay":
                return today.Date;
            case "yesterday" or "hom qua" or "homqua":
                return today.Date.AddDays(-1);
            case "hom kia" or "homkia":
                return today.Date.AddDays(-2);
        }

        if (DateTime.TryParseExact(value!.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return parsed.Date;
        }

        throw new InvalidOperationException($"Ngày '{value}' không hợp lệ. Dùng yyyy-MM-dd, dd/MM/yyyy, 'hôm nay' hoặc 'hôm qua'.");
    }

    public static void EnsureNotFuture(DateTime date, DateTime today)
    {
        if (date.Date > today.Date)
        {
            throw new InvalidOperationException(
                $"Chỉ được bổ sung cho hôm nay ({today:dd/MM/yyyy}) hoặc các ngày trước đó, không nhận {date:dd/MM/yyyy}.");
        }
    }
}
