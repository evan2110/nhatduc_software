namespace NhatDucSoftware.Core.Helpers;

/// <summary>Who may read an announcement. Admins always see every post so they can manage it.</summary>
public static class AnnouncementAudience
{
    public const string All = "All";
    public const string Admin = "Admin";
    public const string Teacher = "Teacher";

    public static readonly IReadOnlyList<string> Values = [All, Admin, Teacher];

    public static string Normalize(string? value) =>
        Values.FirstOrDefault(v => string.Equals(v, value?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? All;

    public static bool IsValid(string? value) =>
        Values.Any(v => string.Equals(v, value?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The audiences a viewer may read: admins see everything, teachers skip admin-only posts.</summary>
    public static string[] VisibleTo(bool viewerIsAdmin) =>
        viewerIsAdmin ? [All, Admin, Teacher] : [All, Teacher];

    public static string Label(string? audience) => Normalize(audience) switch
    {
        Admin => "Chỉ Admin",
        Teacher => "Chỉ giáo viên",
        _ => "Tất cả"
    };
}
