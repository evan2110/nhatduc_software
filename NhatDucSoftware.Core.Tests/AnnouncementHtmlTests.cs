using NhatDucSoftware.Core.Helpers;

namespace NhatDucSoftware.Core.Tests;

public class AnnouncementHtmlTests
{
    private const string MediaPath = "/homework/media/0123456789abcdef0123456789abcdef";

    [Fact]
    public void PastedBase64Image_IsStoredAndKept()
    {
        var html = "<p><img src=\"data:image/png;base64,iVBORw0KGgo=\" style=\"width: 300px\"></p>";
        byte[]? saved = null;

        var replaced = AnnouncementHtml.ReplaceDataImages(html, data => { saved = data; return MediaPath; });
        var clean = AnnouncementHtml.Sanitize(replaced);

        Assert.NotNull(saved);
        Assert.Equal(0x89, saved![0]);
        Assert.Contains($"src=\"{MediaPath}\"", clean);
        Assert.False(AnnouncementHtml.IsBlank(clean));
    }

    [Theory]
    [InlineData("nhatduc", "nhatduc", true)]
    [InlineData("NhatDuc ", "nhatduc", true)]
    [InlineData("nhatduc", "admin2", false)]
    [InlineData(null, "nhatduc", false)]
    [InlineData("nhatduc", null, false)]
    public void OnlyTheAuthor_MayEdit(string? createdBy, string? username, bool expected)
    {
        var post = new NhatDucSoftware.Core.Models.Announcement { CreatedBy = createdBy };

        Assert.Equal(expected, NhatDucSoftware.Core.Services.AnnouncementService.IsAuthor(post, username));
    }

    [Fact]
    public void HtmlWithoutDataImages_IsUnchanged()
    {
        var html = "<p>Xin chào</p>";

        Assert.Equal(html, AnnouncementHtml.ReplaceDataImages(html, _ => throw new InvalidOperationException()));
    }
}
