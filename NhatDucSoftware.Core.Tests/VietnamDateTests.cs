using NhatDucSoftware.Core.Helpers;

namespace NhatDucSoftware.Core.Tests;

public class VietnamDateTests
{
    [Fact]
    public void FromUtc_EarlyMorningInVietnamIsAlreadyTheNextDay()
    {
        // 18:30 UTC ngày 29 = 01:30 sáng ngày 30 ở Việt Nam: máy chủ UTC vẫn coi là ngày 29.
        var local = VietnamDate.FromUtc(new DateTime(2026, 11, 29, 18, 30, 0, DateTimeKind.Utc));

        Assert.Equal(new DateTime(2026, 11, 30, 1, 30, 0), local);
    }

    [Fact]
    public void FromUtc_AfternoonStaysOnSameDay()
    {
        var local = VietnamDate.FromUtc(new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc));

        Assert.Equal(new DateTime(2026, 11, 29, 16, 0, 0), local);
    }

    [Fact]
    public void Today_MatchesUtcPlusSeven()
    {
        var expected = DateTime.UtcNow.AddHours(7).Date;
        var today = VietnamDate.Today;

        // Cho phép trường hợp hiếm khi test chạy đúng lúc nửa đêm.
        Assert.True(today == expected || today == expected.AddDays(1) || today == expected.AddDays(-1));
        Assert.Equal(DateTimeKind.Unspecified, today.Kind);
    }
}
