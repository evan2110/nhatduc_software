using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Web.Services;

/// <summary>
/// Chủ đề theo dịp lễ đang áp dụng cho mọi người dùng. Cấu hình nằm trong bảng AppSettings
/// và được giữ trong bộ nhớ 5 phút, vì layout đọc nó ở mỗi lần chuyển trang.
/// </summary>
public sealed class ThemeService
{
    public const string ModeKey = "UI_THEME_MODE";
    public const string EffectsKey = "UI_THEME_EFFECTS";
    public const string TetFlowerKey = "UI_THEME_TET_FLOWER";

    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);

    private readonly object _lock = new();
    private ThemeSettings? _cached;
    private DateTime _cachedAtUtc;

    public ThemeSettings Settings
    {
        get
        {
            lock (_lock)
            {
                if (_cached is not null && DateTime.UtcNow - _cachedAtUtc < CacheFor)
                {
                    return _cached;
                }
            }

            ThemeSettings loaded;
            try
            {
                loaded = ThemeSettings.Parse(
                    AppSettingsService.Get(ModeKey),
                    AppSettingsService.Get(EffectsKey),
                    AppSettingsService.Get(TetFlowerKey));
            }
            catch (Exception ex)
            {
                // Không có DB thì vẫn hiển thị trang với chủ đề tính theo ngày.
                Console.WriteLine($"Không đọc được cấu hình chủ đề: {ex.Message}");
                loaded = ThemeSettings.Default;
            }

            lock (_lock)
            {
                _cached = loaded;
                _cachedAtUtc = DateTime.UtcNow;
            }

            return loaded;
        }
    }

    public SeasonalTheme? Current => SeasonalThemes.Resolve(Settings, VietnamDate.Today);

    public void Save(ThemeSettings settings)
    {
        AppSettingsService.Upsert(ModeKey, settings.Mode);
        AppSettingsService.Upsert(EffectsKey, settings.Effects ? "on" : "off");
        AppSettingsService.Upsert(TetFlowerKey, settings.TetFlower);

        lock (_lock)
        {
            _cached = settings;
            _cachedAtUtc = DateTime.UtcNow;
        }
    }
}
