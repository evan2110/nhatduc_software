using System.Globalization;

namespace NhatDucSoftware.Core.Helpers;

/// <summary>Một chủ đề giao diện theo dịp lễ. Effect là tên hiệu ứng rơi trong themes.css.</summary>
public sealed record SeasonalTheme(string Id, string Name, int Priority, string Effect, string WhenText);

public sealed record ThemeGreeting(string Title, string Subtitle, string Ribbon);

public sealed record ThemeWindow(SeasonalTheme Theme, DateTime Start, DateTime End)
{
    public bool Contains(DateTime date) => date.Date >= Start && date.Date <= End;
}

/// <summary>Cấu hình chủ đề lưu trong AppSettings: chế độ (auto / off / mã chủ đề), hiệu ứng rơi, hoa Tết.</summary>
public sealed record ThemeSettings(string Mode, bool Effects, string TetFlower)
{
    public const string Auto = "auto";
    public const string Off = "off";
    public const string Mai = "mai";
    public const string Dao = "dao";

    public static ThemeSettings Default { get; } = new(Auto, true, Mai);

    public static ThemeSettings Parse(string? mode, string? effects, string? tetFlower)
    {
        var m = string.IsNullOrWhiteSpace(mode) ? Auto : mode.Trim().ToLowerInvariant();
        if (m != Auto && m != Off && SeasonalThemes.Find(m) is null)
        {
            m = Auto;
        }

        return new ThemeSettings(
            m,
            !string.Equals(effects?.Trim(), "off", StringComparison.OrdinalIgnoreCase),
            string.Equals(tetFlower?.Trim(), Dao, StringComparison.OrdinalIgnoreCase) ? Dao : Mai);
    }
}

/// <summary>
/// Danh mục chủ đề và quy tắc ngày. Tết và Trung thu tính theo âm lịch
/// (ChineseLunisolarCalendar; lịch Việt Nam theo UTC+7 hiếm khi lệch một ngày so với lịch này).
/// Khi hai dịp trùng ngày, chủ đề có Priority cao hơn thắng.
/// </summary>
public static class SeasonalThemes
{
    private static readonly ChineseLunisolarCalendar Lunar = new();

    /// <summary>Ngày thành lập công ty, dùng cho chủ đề sinh nhật.</summary>
    public static readonly DateTime CompanyFounded = new(2025, 6, 2);

    public static IReadOnlyList<SeasonalTheme> All { get; } =
    [
        new("tet", "Tết Nguyên đán", 100, "mai", "23 tháng Chạp – mùng 10 tháng Giêng (âm lịch)"),
        new("national", "Lễ 30/4 và 2/9", 90, "star-gold", "27/4 – 1/5 và 30/8 – 2/9"),
        new("newyear", "Tết Dương lịch", 80, "star", "29/12 – 2/1"),
        new("midautumn", "Trung thu", 70, "lantern", "10/8 – 16/8 (âm lịch)"),
        new("teacher", "Nhà giáo 20/11", 60, "dao", "13/11 – 21/11"),
        new("xmas", "Giáng sinh", 60, "snow", "18/12 – 26/12"),
        new("women", "Ngày Phụ nữ 8/3 và 20/10", 50, "heart", "5/3 – 8/3 và 17/10 – 20/10"),
        new("kids", "Thiếu nhi 1/6", 50, "confetti", "28/5 – 1/6"),
        new("birthday", "Sinh nhật công ty 2/6", 55, "balloon", "2/6 – 8/6"),
        new("school", "Khai giảng", 40, "leaf", "25/8 – 10/9"),
    ];

    public static SeasonalTheme? Find(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? null
            : All.FirstOrDefault(t => string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Các khoảng thời gian bắt đầu trong năm dương lịch <paramref name="year"/>.</summary>
    public static IReadOnlyList<ThemeWindow> WindowsStartingIn(int year)
    {
        ThemeWindow W(string id, DateTime start, DateTime end) => new(Find(id)!, start, end);
        DateTime D(int month, int day) => new(year, month, day);

        return
        [
            W("tet", LunarToSolar(year - 1, 12, 23), LunarToSolar(year, 1, 10)),
            W("women", D(3, 5), D(3, 8)),
            W("national", D(4, 27), D(5, 1)),
            W("kids", D(5, 28), D(6, 1)),
            W("birthday", D(6, 2), D(6, 8)),
            W("school", D(8, 25), D(9, 10)),
            W("national", D(8, 30), D(9, 2)),
            W("midautumn", LunarToSolar(year, 8, 10), LunarToSolar(year, 8, 16)),
            W("women", D(10, 17), D(10, 20)),
            W("teacher", D(11, 13), D(11, 21)),
            W("xmas", D(12, 18), D(12, 26)),
            W("newyear", D(12, 29), new DateTime(year + 1, 1, 2)),
        ];
    }

    /// <summary>Chủ đề đang diễn ra vào ngày <paramref name="date"/> (giờ Việt Nam), hoặc null.</summary>
    public static SeasonalTheme? ForDate(DateTime date) =>
        WindowsStartingIn(date.Year - 1)
            .Concat(WindowsStartingIn(date.Year))
            .Where(w => w.Contains(date))
            .OrderByDescending(w => w.Theme.Priority)
            .Select(w => w.Theme)
            .FirstOrDefault();

    public static SeasonalTheme? Resolve(ThemeSettings settings, DateTime today) => settings.Mode switch
    {
        ThemeSettings.Off => null,
        ThemeSettings.Auto => ForDate(today),
        _ => Find(settings.Mode),
    };

    /// <summary>Các dịp sắp tới (kể cả dịp đang diễn ra), sớm nhất trước.</summary>
    public static IReadOnlyList<ThemeWindow> Upcoming(DateTime today, int count) =>
        WindowsStartingIn(today.Year)
            .Concat(WindowsStartingIn(today.Year + 1))
            .Where(w => w.End >= today.Date)
            .OrderBy(w => w.Start)
            .Take(count)
            .ToList();

    public static string EffectFor(SeasonalTheme theme, ThemeSettings settings) =>
        theme.Id == "tet" ? settings.TetFlower : theme.Effect;

    /// <summary>Biểu tượng (emoji) đi kèm lời chúc của từng chủ đề.</summary>
    public static string Icon(SeasonalTheme theme) => theme.Id switch
    {
        "tet" => "🧧",
        "national" => "🇻🇳",
        "newyear" => "🎆",
        "midautumn" => "🏮",
        "teacher" => "💐",
        "xmas" => "🎄",
        "women" => "🌷",
        "kids" => "🎈",
        "birthday" => "🎂",
        "school" => "📚",
        _ => "✨",
    };

    public static ThemeGreeting Greeting(SeasonalTheme theme, DateTime today, bool isTeacher)
    {
        switch (theme.Id)
        {
            case "tet":
            {
                var year = today.Month >= 6 ? today.Year + 1 : today.Year;
                var name = $"Xuân {CanChi(year)} {year}";
                return new("Chúc Mừng Năm Mới", $"{name} · An khang thịnh vượng", name);
            }
            case "newyear":
            {
                var year = today.Month == 12 ? today.Year + 1 : today.Year;
                return new($"Chào năm mới {year}", $"Chúc một năm {year} thật nhiều niềm vui và thành công", $"Happy New Year {year}");
            }
            case "teacher":
                return isTeacher
                    ? new("Tri ân thầy cô", "Chúc mừng Ngày Nhà giáo Việt Nam 20/11. Cảm ơn thầy cô đã luôn đồng hành cùng học viên", "Mừng ngày Nhà giáo 20/11")
                    : new("Tuần lễ tri ân 20/11", "Chúc mừng Ngày Nhà giáo Việt Nam. Đừng quên gửi lời cảm ơn tới đội ngũ giáo viên", "Mừng ngày Nhà giáo 20/11");
            case "xmas":
                return new("Giáng sinh an lành", "Merry Christmas! Chúc thầy cô và các em một mùa lễ thật ấm áp", "Merry Christmas");
            case "midautumn":
                return new("Vui Tết Trung thu", "Rằm tháng Tám: chúc các em một đêm hội trăng rằm thật vui", "Tết Trung thu");
            case "school":
                return new("Chào năm học mới", "Chúc thầy cô và các em một năm học mới nhiều thành công", "Năm học mới");
            case "women":
                return today.Month is >= 6 and <= 12
                    ? new("Chúc mừng ngày 20/10", "Ngày Phụ nữ Việt Nam: gửi lời chúc tốt đẹp nhất tới các cô, các chị và các bạn nữ", "Mừng ngày 20/10")
                    : new("Chúc mừng ngày 8/3", "Quốc tế Phụ nữ: gửi lời chúc tốt đẹp nhất tới các cô, các chị và các bạn nữ", "Mừng ngày 8/3");
            case "kids":
                return new("Chúc các bạn nhỏ vui khỏe", "Quốc tế Thiếu nhi 1/6", "Mừng ngày 1/6");
            case "birthday":
            {
                // Sau tháng 6 (admin bật thủ công) thì chúc cho lần sinh nhật năm sau.
                var year = today.Month > 6 ? today.Year + 1 : today.Year;
                var age = Math.Max(year - CompanyFounded.Year, 1);
                return new(
                    $"Mừng sinh nhật Nhật Đức tròn {age} tuổi",
                    $"Thành lập 2/6/{CompanyFounded.Year}. Cảm ơn thầy cô, học viên và phụ huynh đã luôn đồng hành cùng trung tâm",
                    $"Sinh nhật Nhật Đức {age} tuổi");
            }
            case "national":
                return today.Month is >= 3 and <= 7
                    ? new("Mừng 30/4 – 1/5", "Kỷ niệm ngày Giải phóng miền Nam, thống nhất đất nước và Quốc tế Lao động", "Mừng 30/4 – 1/5")
                    : new("Mừng Quốc khánh 2/9", "Kỷ niệm ngày Quốc khánh nước Cộng hòa Xã hội Chủ nghĩa Việt Nam", "Mừng Quốc khánh 2/9");
            default:
                return new(theme.Name, string.Empty, theme.Name);
        }
    }

    /// <summary>Ngày âm lịch (tháng 1–12, không tính tháng nhuận) đổi sang dương lịch.</summary>
    public static DateTime LunarToSolar(int lunarYear, int month, int day)
    {
        // GetLeapMonth trả về vị trí tháng nhuận (vd. 7 nghĩa là tháng thứ 7 là tháng 6 nhuận).
        var leap = Lunar.GetLeapMonth(lunarYear);
        var index = leap > 0 && month >= leap ? month + 1 : month;
        return Lunar.ToDateTime(lunarYear, index, day, 0, 0, 0, 0).Date;
    }

    private static readonly string[] Can = ["Giáp", "Ất", "Bính", "Đinh", "Mậu", "Kỷ", "Canh", "Tân", "Nhâm", "Quý"];
    private static readonly string[] Chi = ["Tý", "Sửu", "Dần", "Mão", "Thìn", "Tỵ", "Ngọ", "Mùi", "Thân", "Dậu", "Tuất", "Hợi"];

    public static string CanChi(int lunarYear) => $"{Can[(lunarYear - 4) % 10]} {Chi[(lunarYear - 4) % 12]}";
}
