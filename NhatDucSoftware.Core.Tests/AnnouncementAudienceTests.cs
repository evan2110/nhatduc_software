using NhatDucSoftware.Core.Helpers;

namespace NhatDucSoftware.Core.Tests;

public class AnnouncementAudienceTests
{
    [Fact]
    public void Teachers_DoNotSeeAdminOnlyPosts()
    {
        var visible = AnnouncementAudience.VisibleTo(viewerIsAdmin: false);

        Assert.Contains(AnnouncementAudience.All, visible);
        Assert.Contains(AnnouncementAudience.Teacher, visible);
        Assert.DoesNotContain(AnnouncementAudience.Admin, visible);
    }

    [Fact]
    public void Admins_SeeEveryPost()
    {
        Assert.Equal(AnnouncementAudience.Values, AnnouncementAudience.VisibleTo(viewerIsAdmin: true));
    }

    [Theory]
    [InlineData("admin", "Admin")]
    [InlineData(" Teacher ", "Teacher")]
    [InlineData(null, "All")]
    [InlineData("", "All")]
    [InlineData("Student", "All")]
    public void Normalize_MapsUnknownValuesToAll(string? input, string expected)
    {
        Assert.Equal(expected, AnnouncementAudience.Normalize(input));
    }

    [Fact]
    public void IsValid_RejectsUnknownAudiences()
    {
        Assert.True(AnnouncementAudience.IsValid("teacher"));
        Assert.False(AnnouncementAudience.IsValid("Student"));
        Assert.False(AnnouncementAudience.IsValid(null));
    }
}
