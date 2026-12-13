using NhatDucSoftware.Core.Helpers;

namespace NhatDucSoftware.Core.Tests;

public class AnnouncementDisplayTests
{
    private static readonly DateTime Now = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("2026-12-13T09:00:00.0000000Z", true)]
    [InlineData("2026-12-10T10:00:01.0000000Z", true)]
    [InlineData("2026-12-10T10:00:00.0000000Z", false)]
    [InlineData("2026-12-01T10:00:00.0000000Z", false)]
    [InlineData("2026-12-14T10:00:00.0000000Z", false)]
    [InlineData("", false)]
    [InlineData("not a date", false)]
    public void IsNew_OnlyForPostsUnderThreeDaysOld(string createdAt, bool expected)
    {
        Assert.Equal(expected, AnnouncementDisplay.IsNew(createdAt, Now));
    }

    [Fact]
    public void FormatCreatedAt_ShowsVietnamTime()
    {
        Assert.Equal("13/12/2026 17:20", AnnouncementDisplay.FormatCreatedAt("2026-12-13T10:20:00.0000000Z"));
    }

    [Fact]
    public void Excerpt_StripsMarkupAndKeepsWordsApart()
    {
        Assert.Equal("Dòng một Dòng hai & ba", AnnouncementDisplay.Excerpt("<p>Dòng <b>một</b></p><p>Dòng hai&nbsp;&amp; ba</p>"));
    }

    [Fact]
    public void Excerpt_CutsLongText()
    {
        var result = AnnouncementDisplay.Excerpt("<p>" + new string('a', 300) + "</p>", 10);

        Assert.Equal(new string('a', 10) + "…", result);
    }
}
