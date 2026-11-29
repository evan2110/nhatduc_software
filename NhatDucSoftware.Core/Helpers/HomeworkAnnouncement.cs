using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Core.Helpers;

public static class HomeworkAnnouncement
{
    // Emoji, đường kẻ và màu chữ giúp tin giao bài khác hẳn tin PHIẾU CHẤM khi phụ huynh lướt nhóm.
    public const string Header = "📢📚 BÀI TẬP MỚI 📚📢";
    public const string Divider = "━━━━━━━━━━━━━━";
    private const string ClassLabel = "🏫 Lớp: ";
    private const string TitleLabel = "📖 Bài: ";

    // Dùng "\n" thay cho Environment.NewLine: Zalo tính vị trí style theo đúng chuỗi gửi đi,
    // và ZaloBotClient sẽ đổi "\r\n" thành "\n", làm lệch vị trí nếu chạy trên Windows.
    public static string Build(string className, string title, DateTime assignedOn, string link)
    {
        return string.Join('\n',
            Header,
            Divider,
            ClassLabel + className.Trim(),
            TitleLabel + title.Trim(),
            $"📅 Ngày giao: {assignedOn:dd/MM/yyyy}",
            $"👉 Đề bài: {link.Trim()}");
    }

    /// <summary>
    /// Header đỏ, đậm, chữ lớn; tên lớp và tên bài in đậm. Vị trí tính trên chính chuỗi Build trả về.
    /// </summary>
    public static IReadOnlyList<ZaloTextStyle> Styles(string text)
    {
        var styles = new List<ZaloTextStyle>();
        if (text.StartsWith(Header, StringComparison.Ordinal))
        {
            styles.Add(new ZaloTextStyle(0, Header.Length, [ZaloStyle.Bold, ZaloStyle.Large, ZaloStyle.Red]));
        }

        AddBoldValue(text, ClassLabel, styles);
        AddBoldValue(text, TitleLabel, styles);
        return styles;
    }

    private static void AddBoldValue(string text, string label, List<ZaloTextStyle> styles)
    {
        var at = text.IndexOf("\n" + label, StringComparison.Ordinal);
        if (at < 0)
        {
            return;
        }

        var start = at + 1 + label.Length;
        var end = text.IndexOf('\n', start);
        var len = (end < 0 ? text.Length : end) - start;
        if (len > 0)
        {
            styles.Add(new ZaloTextStyle(start, len, [ZaloStyle.Bold]));
        }
    }
}
