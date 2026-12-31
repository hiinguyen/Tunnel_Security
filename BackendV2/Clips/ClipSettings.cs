namespace BackendV2.Clips;

/// <summary>
/// Lịch ghi clip người dùng chỉnh trong trang Cấu hình của Station: cứ <see cref="IntervalMinutes"/> phút
/// ghi một clip dài <see cref="ClipSeconds"/> giây cho mọi camera đã đăng ký, giữ clip <see cref="RetentionDays"/> ngày.
/// </summary>
public sealed record ClipSettings(bool Enabled, int IntervalMinutes, int ClipSeconds, int RetentionDays)
{
    public static readonly ClipSettings Default = new(Enabled: true, IntervalMinutes: 15, ClipSeconds: 5, RetentionDays: 7);

    public static readonly ClipSettingLimits Limits = new(
        MinIntervalMinutes: 1, MaxIntervalMinutes: 24 * 60,
        MinClipSeconds: 1, MaxClipSeconds: 60,
        MinRetentionDays: 1, MaxRetentionDays: 365);

    public TimeSpan Interval => TimeSpan.FromMinutes(IntervalMinutes);
    public TimeSpan ClipLength => TimeSpan.FromSeconds(ClipSeconds);
    public TimeSpan Retention => TimeSpan.FromDays(RetentionDays);

    /// <summary>Lỗi theo tên trường (camelCase như JSON); rỗng khi hợp lệ.</summary>
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        Check(errors, "intervalMinutes", IntervalMinutes, Limits.MinIntervalMinutes, Limits.MaxIntervalMinutes, "Chu kỳ ghi", "phút");
        Check(errors, "clipSeconds", ClipSeconds, Limits.MinClipSeconds, Limits.MaxClipSeconds, "Độ dài clip", "giây");
        Check(errors, "retentionDays", RetentionDays, Limits.MinRetentionDays, Limits.MaxRetentionDays, "Thời gian lưu", "ngày");
        if (errors.Count == 0 && ClipSeconds >= IntervalMinutes * 60)
        {
            errors["clipSeconds"] = ["Độ dài clip phải ngắn hơn chu kỳ ghi."];
        }
        return errors;
    }

    private static void Check(Dictionary<string, string[]> errors, string field, int value, int min, int max, string label, string unit)
    {
        if (value < min || value > max)
        {
            errors[field] = [$"{label} phải từ {min} đến {max} {unit}."];
        }
    }
}

public sealed record ClipSettingLimits(
    int MinIntervalMinutes, int MaxIntervalMinutes,
    int MinClipSeconds, int MaxClipSeconds,
    int MinRetentionDays, int MaxRetentionDays);
