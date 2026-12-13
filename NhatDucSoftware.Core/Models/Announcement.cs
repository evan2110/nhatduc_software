namespace NhatDucSoftware.Core.Models;

public class Announcement
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public bool HasImage { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string? CreatedBy { get; set; }
    public string Audience { get; set; } = "All";
}

public class AnnouncementPage
{
    public List<Announcement> Items { get; set; } = [];
    public int TotalCount { get; set; }
}

/// <summary>Posts the user has not opened yet: the newest few, and how many there are in all.</summary>
public class UnreadAnnouncements
{
    public List<Announcement> Items { get; set; } = [];
    public int TotalCount { get; set; }
}

public class AnnouncementImage
{
    public byte[] Data { get; set; } = [];
    public string ContentType { get; set; } = "application/octet-stream";
}
