using System.Data.Common;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

public class AnnouncementService
{
    public const int MaxTitleLength = 200;
    public const int MaxContentLength = 100000;
    public const long MaxImageBytes = 4 * 1024 * 1024;

    private static readonly HashSet<string> AllowedImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif"
    };

    /// <summary>One page of the posts the viewer may read, newest first.</summary>
    public AnnouncementPage GetPage(bool viewerIsAdmin, int page, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        var audiences = AnnouncementAudience.VisibleTo(viewerIsAdmin);

        using var connection = DbContext.CreateConnection();
        connection.Open();

        int total;
        using (var count = connection.CreateCommand())
        {
            count.CommandText = "SELECT COUNT(*) FROM Announcements WHERE Audience = ANY(@audiences);";
            count.Parameters.AddWithValue("@audiences", audiences);
            total = Convert.ToInt32(count.ExecuteScalar());
        }

        var totalPages = Math.Max(1, (total + pageSize - 1) / pageSize);
        page = Math.Clamp(page, 1, totalPages);

        var result = new AnnouncementPage { TotalCount = total };
        using var command = connection.CreateCommand();
        command.CommandText = @"SELECT Id, Title, Content, (ImageData IS NOT NULL), CreatedAt, CreatedBy, Audience
FROM Announcements
WHERE Audience = ANY(@audiences)
ORDER BY Id DESC
LIMIT @limit OFFSET @offset;";
        command.Parameters.AddWithValue("@audiences", audiences);
        command.Parameters.AddWithValue("@limit", pageSize);
        command.Parameters.AddWithValue("@offset", (page - 1) * pageSize);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Items.Add(ReadAnnouncement(reader));
        }

        return result;
    }

    /// <summary>One post the viewer may read, or null.</summary>
    public Announcement? GetById(int id, bool viewerIsAdmin)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"SELECT Id, Title, Content, (ImageData IS NOT NULL), CreatedAt, CreatedBy, Audience
FROM Announcements
WHERE Id = @id AND Audience = ANY(@audiences);";
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@audiences", AnnouncementAudience.VisibleTo(viewerIsAdmin));

        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadAnnouncement(reader) : null;
    }

    private const string UnreadFilter = @"FROM Announcements a
WHERE a.Audience = ANY(@audiences)
  AND (a.CreatedBy IS NULL OR LOWER(TRIM(a.CreatedBy)) <> LOWER(@username))
  AND NOT EXISTS (SELECT 1 FROM AnnouncementReads r WHERE r.AnnouncementId = a.Id AND r.UserId = @userId)";

    /// <summary>Posts the viewer may read but has not opened, leaving out their own posts. Newest first, at most maxItems.</summary>
    public UnreadAnnouncements GetUnread(bool viewerIsAdmin, int userId, string? username, int maxItems)
    {
        var result = new UnreadAnnouncements();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using (var count = connection.CreateCommand())
        {
            count.CommandText = "SELECT COUNT(*) " + UnreadFilter + ";";
            AddUnreadParameters(count, viewerIsAdmin, userId, username);
            result.TotalCount = Convert.ToInt32(count.ExecuteScalar());
        }

        if (result.TotalCount == 0)
        {
            return result;
        }

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT a.Id, a.Title, a.Content, (a.ImageData IS NOT NULL), a.CreatedAt, a.CreatedBy, a.Audience "
            + UnreadFilter + " ORDER BY a.Id DESC LIMIT @limit;";
        AddUnreadParameters(command, viewerIsAdmin, userId, username);
        command.Parameters.AddWithValue("@limit", Math.Clamp(maxItems, 1, 50));

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Items.Add(ReadAnnouncement(reader));
        }

        return result;
    }

    public void MarkRead(int announcementId, int userId)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = @"INSERT INTO AnnouncementReads (AnnouncementId, UserId, ReadAt)
SELECT @id, @userId, @readAt WHERE EXISTS (SELECT 1 FROM Announcements WHERE Id = @id)
ON CONFLICT (AnnouncementId, UserId) DO NOTHING;";
        command.Parameters.AddWithValue("@id", (long)announcementId);
        command.Parameters.AddWithValue("@userId", (long)userId);
        command.Parameters.AddWithValue("@readAt", DateTime.UtcNow.ToString("o"));
        command.ExecuteNonQuery();
    }

    private static void AddUnreadParameters(Npgsql.NpgsqlCommand command, bool viewerIsAdmin, int userId, string? username)
    {
        command.Parameters.AddWithValue("@audiences", AnnouncementAudience.VisibleTo(viewerIsAdmin));
        command.Parameters.AddWithValue("@username", (username ?? "").Trim());
        command.Parameters.AddWithValue("@userId", (long)userId);
    }

    public AnnouncementImage? GetImage(int id, bool viewerIsAdmin)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ImageData, ImageContentType FROM Announcements WHERE Id = @id AND ImageData IS NOT NULL AND Audience = ANY(@audiences);";
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@audiences", AnnouncementAudience.VisibleTo(viewerIsAdmin));

        using var reader = command.ExecuteReader();
        if (!reader.Read() || reader.IsDBNull(0))
        {
            return null;
        }

        var contentType = reader.IsDBNull(1) ? "application/octet-stream" : reader.GetString(1);
        if (!AllowedImageTypes.Contains(contentType))
        {
            return null;
        }

        return new AnnouncementImage
        {
            Data = (byte[])reader.GetValue(0),
            ContentType = contentType
        };
    }

    public void Add(string title, string content, byte[]? imageData, string? imageContentType, string? imageFileName, string? createdBy, string audience = AnnouncementAudience.All)
    {
        if (!AnnouncementAudience.IsValid(audience))
        {
            throw new InvalidOperationException("Người xem không hợp lệ.");
        }

        audience = AnnouncementAudience.Normalize(audience);
        title = title.Trim();
        content = AnnouncementHtml.Sanitize(content);
        Validate(title, content, imageData, imageContentType);

        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Announcements (Title, Content, ImageData, ImageContentType, ImageFileName, CreatedAt, CreatedBy, Audience) VALUES (@title, @content, @imageData, @imageContentType, @imageFileName, @createdAt, @createdBy, @audience);";
        command.Parameters.AddWithValue("@audience", audience);
        command.Parameters.AddWithValue("@title", title);
        command.Parameters.AddWithValue("@content", content);
        command.Parameters.AddWithValue("@imageData", imageData is { Length: > 0 } ? imageData : DBNull.Value);
        command.Parameters.AddWithValue("@imageContentType", imageData is { Length: > 0 } ? imageContentType! : DBNull.Value);
        command.Parameters.AddWithValue("@imageFileName", imageData is { Length: > 0 } && !string.IsNullOrWhiteSpace(imageFileName) ? imageFileName.Trim() : DBNull.Value);
        command.Parameters.AddWithValue("@createdAt", DateTime.UtcNow.ToString("o"));
        command.Parameters.AddWithValue("@createdBy", string.IsNullOrWhiteSpace(createdBy) ? DBNull.Value : createdBy.Trim());
        command.ExecuteNonQuery();
    }

    public static bool IsAuthor(Announcement announcement, string? username) =>
        !string.IsNullOrWhiteSpace(username)
        && !string.IsNullOrWhiteSpace(announcement.CreatedBy)
        && string.Equals(announcement.CreatedBy.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Changes a post; only its author may. A new image replaces the old one; removeImage drops it; otherwise the image stays.
    /// </summary>
    public void Update(int id, string title, string content, byte[]? imageData, string? imageContentType, string? imageFileName, bool removeImage, string? editor, string audience)
    {
        if (string.IsNullOrWhiteSpace(editor))
        {
            throw new InvalidOperationException("Chỉ người đăng bài mới được sửa.");
        }

        if (!AnnouncementAudience.IsValid(audience))
        {
            throw new InvalidOperationException("Người xem không hợp lệ.");
        }

        audience = AnnouncementAudience.Normalize(audience);
        title = title.Trim();
        content = AnnouncementHtml.Sanitize(content);
        Validate(title, content, imageData, imageContentType);

        var newImage = imageData is { Length: > 0 };
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = newImage || removeImage
            ? @"UPDATE Announcements SET Title = @title, Content = @content, Audience = @audience,
    ImageData = @imageData, ImageContentType = @imageContentType, ImageFileName = @imageFileName
WHERE Id = @id AND LOWER(TRIM(CreatedBy)) = LOWER(@editor);"
            : @"UPDATE Announcements SET Title = @title, Content = @content, Audience = @audience
WHERE Id = @id AND LOWER(TRIM(CreatedBy)) = LOWER(@editor);";
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@editor", editor.Trim());
        command.Parameters.AddWithValue("@title", title);
        command.Parameters.AddWithValue("@content", content);
        command.Parameters.AddWithValue("@audience", audience);
        if (newImage || removeImage)
        {
            command.Parameters.AddWithValue("@imageData", newImage ? imageData! : DBNull.Value);
            command.Parameters.AddWithValue("@imageContentType", newImage ? imageContentType! : DBNull.Value);
            command.Parameters.AddWithValue("@imageFileName", newImage && !string.IsNullOrWhiteSpace(imageFileName) ? imageFileName.Trim() : DBNull.Value);
        }

        if (command.ExecuteNonQuery() == 0)
        {
            throw new InvalidOperationException("Không tìm thấy bài thông báo, hoặc bạn không phải người đăng bài.");
        }
    }

    public void Delete(int id)
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Announcements WHERE Id = @id;";
        command.Parameters.AddWithValue("@id", id);
        if (command.ExecuteNonQuery() == 0)
        {
            throw new InvalidOperationException("Không tìm thấy bài thông báo.");
        }
    }

    private static void Validate(string title, string content, byte[]? imageData, string? imageContentType)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InvalidOperationException("Tiêu đề không được để trống.");
        }

        if (title.Length > MaxTitleLength)
        {
            throw new InvalidOperationException($"Tiêu đề tối đa {MaxTitleLength} ký tự.");
        }

        if (AnnouncementHtml.IsBlank(content))
        {
            throw new InvalidOperationException("Nội dung không được để trống.");
        }

        if (content.Length > MaxContentLength)
        {
            throw new InvalidOperationException($"Nội dung tối đa {MaxContentLength} ký tự.");
        }

        if (imageData is not { Length: > 0 })
        {
            return;
        }

        if (imageData.Length > MaxImageBytes)
        {
            throw new InvalidOperationException("Hình ảnh quá lớn. Giới hạn 4MB.");
        }

        if (string.IsNullOrWhiteSpace(imageContentType) || !AllowedImageTypes.Contains(imageContentType))
        {
            throw new InvalidOperationException("Chỉ nhận hình JPG, PNG, WEBP hoặc GIF.");
        }
    }

    private static Announcement ReadAnnouncement(DbDataReader reader) => new()
    {
        Id = Convert.ToInt32(reader.GetValue(0)),
        Title = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
        Content = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
        HasImage = !reader.IsDBNull(3) && Convert.ToBoolean(reader.GetValue(3)),
        CreatedAt = reader.IsDBNull(4) ? string.Empty : reader.GetValue(4)?.ToString() ?? string.Empty,
        CreatedBy = reader.IsDBNull(5) ? null : reader.GetString(5),
        Audience = AnnouncementAudience.Normalize(reader.IsDBNull(6) ? null : reader.GetString(6))
    };
}
