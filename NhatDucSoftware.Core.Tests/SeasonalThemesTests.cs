using NhatDucSoftware.Core.Helpers;

namespace NhatDucSoftware.Core.Tests;

public class SeasonalThemesTests
{
    [Theory]
    [InlineData(2026, 2026, 2, 17)]
    [InlineData(2027, 2027, 2, 6)]
    public void LunarNewYear_MatchesVietnameseCalendar(int lunarYear, int y, int m, int d)
    {
        Assert.Equal(new DateTime(y, m, d), SeasonalThemes.LunarToSolar(lunarYear, 1, 1));
    }

    [Fact]
    public void LunarToSolar_SkipsLeapMonth()
    {
        // 2028 có tháng 5 nhuận: rằm tháng 8 rơi vào 03/10/2028, không phải tháng 9.
        Assert.Equal(new DateTime(2028, 10, 3), SeasonalThemes.LunarToSolar(2028, 8, 15));
    }

    [Theory]
    [InlineData(2027, 1, 30, "tet")]      // 23 tháng Chạp
    [InlineData(2027, 2, 15, "tet")]      // mùng 10
    [InlineData(2026, 12, 18, "xmas")]
    [InlineData(2026, 12, 26, "xmas")]
    [InlineData(2026, 12, 29, "newyear")]
    [InlineData(2027, 1, 2, "newyear")]
    [InlineData(2026, 11, 20, "teacher")]
    [InlineData(2027, 9, 1, "national")]  // trùng Khai giảng: 2/9 ưu tiên hơn
    [InlineData(2027, 9, 15, "midautumn")]
    [InlineData(2027, 3, 8, "women")]
    [InlineData(2027, 10, 20, "women")]
    [InlineData(2027, 6, 1, "kids")]
    [InlineData(2027, 6, 2, "birthday")]
    [InlineData(2027, 6, 8, "birthday")]
    [InlineData(2027, 8, 26, "school")]
    public void ForDate_PicksTheOccasion(int y, int m, int d, string expected)
    {
        Assert.Equal(expected, SeasonalThemes.ForDate(new DateTime(y, m, d))?.Id);
    }

    [Theory]
    [InlineData(2026, 12, 13)]
    [InlineData(2026, 12, 27)]
    [InlineData(2027, 1, 29)]
    [InlineData(2027, 2, 16)]
    [InlineData(2027, 7, 10)]
    public void ForDate_IsNullBetweenOccasions(int y, int m, int d)
    {
        Assert.Null(SeasonalThemes.ForDate(new DateTime(y, m, d)));
    }

    [Fact]
    public void Resolve_HonoursMode()
    {
        var xmasDay = new DateTime(2026, 12, 24);

        Assert.Equal("xmas", SeasonalThemes.Resolve(ThemeSettings.Default, xmasDay)?.Id);
        Assert.Null(SeasonalThemes.Resolve(ThemeSettings.Default with { Mode = ThemeSettings.Off }, xmasDay));
        Assert.Equal("tet", SeasonalThemes.Resolve(ThemeSettings.Default with { Mode = "tet" }, xmasDay)?.Id);
    }

    [Fact]
    public void Parse_FallsBackToSafeValues()
    {
        var s = ThemeSettings.Parse("khong-co", null, "xyz");

        Assert.Equal(ThemeSettings.Auto, s.Mode);
        Assert.True(s.Effects);
        Assert.Equal(ThemeSettings.Mai, s.TetFlower);
        Assert.False(ThemeSettings.Parse("TET", "off", "Dao").Effects);
        Assert.Equal("tet", ThemeSettings.Parse("TET", "off", "Dao").Mode);
        Assert.Equal(ThemeSettings.Dao, ThemeSettings.Parse("TET", "off", "Dao").TetFlower);
    }

    [Fact]
    public void TetEffect_FollowsChosenFlower()
    {
        var tet = SeasonalThemes.Find("tet")!;

        Assert.Equal("dao", SeasonalThemes.EffectFor(tet, ThemeSettings.Default with { TetFlower = ThemeSettings.Dao }));
        Assert.Equal("snow", SeasonalThemes.EffectFor(SeasonalThemes.Find("xmas")!, ThemeSettings.Default));
    }

    [Fact]
    public void TetGreeting_NamesTheComingLunarYear()
    {
        var tet = SeasonalThemes.Find("tet")!;

        // Admin bật thủ công từ tháng 12/2026: chúc cho Tết 2027.
        Assert.Equal("Xuân Đinh Mùi 2027", SeasonalThemes.Greeting(tet, new DateTime(2026, 12, 20), false).Ribbon);
        Assert.Equal("Xuân Đinh Mùi 2027", SeasonalThemes.Greeting(tet, new DateTime(2027, 2, 6), false).Ribbon);
        Assert.Equal("Bính Ngọ", SeasonalThemes.CanChi(2026));
    }

    [Fact]
    public void BirthdayGreeting_CountsYearsSinceFounding()
    {
        var birthday = SeasonalThemes.Find("birthday")!;

        Assert.Equal("Sinh nhật Nhật Đức 1 tuổi", SeasonalThemes.Greeting(birthday, new DateTime(2026, 6, 2), false).Ribbon);
        Assert.Equal("Sinh nhật Nhật Đức 2 tuổi", SeasonalThemes.Greeting(birthday, new DateTime(2027, 6, 5), false).Ribbon);
        // Admin bật thủ công từ tháng 12/2026: chúc cho sinh nhật 2/6/2027.
        Assert.Equal("Sinh nhật Nhật Đức 2 tuổi", SeasonalThemes.Greeting(birthday, new DateTime(2026, 12, 20), false).Ribbon);
    }

    [Fact]
    public void EveryTheme_HasItsOwnIcon()
    {
        var icons = SeasonalThemes.All.Select(SeasonalThemes.Icon).ToList();

        Assert.DoesNotContain("✨", icons);
        Assert.Equal(icons.Count, icons.Distinct().Count());
        Assert.Equal("🎄", SeasonalThemes.Icon(SeasonalThemes.Find("xmas")!));
    }

    [Fact]
    public void Upcoming_StartsWithCurrentOrNextOccasion()
    {
        var list = SeasonalThemes.Upcoming(new DateTime(2026, 12, 13), 3);

        Assert.Equal(["xmas", "newyear", "tet"], list.Select(w => w.Theme.Id));
        Assert.Equal(new DateTime(2027, 1, 30), list[2].Start);
    }
}
