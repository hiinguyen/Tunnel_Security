using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Station.ServicesV2
{
    /// <summary>API clip tự động của BackendV2 (BackendV2.Controllers.ClipsController, route api/clips).</summary>
    public partial class ApiClient
    {
        public async Task<ClipOverviewDto> GetClipOverviewAsync(CancellationToken cancellationToken = default)
        {
            using var response = await SendAuthorizedAsync(ct => _http.GetAsync("/api/clips", ct), cancellationToken);
            await EnsureSuccessAsync(response, "đọc cấu hình clip");
            return await ReadClipOverviewAsync(response, cancellationToken);
        }

        public async Task<ClipOverviewDto> SaveClipSettingsAsync(ClipSettingsDto settings, CancellationToken cancellationToken = default)
        {
            using var response = await SendAuthorizedAsync(ct => _http.PutAsJsonAsync("/api/clips/settings", settings, ct), cancellationToken);
            await EnsureSuccessAsync(response, "lưu cấu hình clip");
            return await ReadClipOverviewAsync(response, cancellationToken);
        }

        public async Task RunClipCaptureNowAsync(CancellationToken cancellationToken = default)
        {
            using var response = await SendAuthorizedAsync(ct => _http.PostAsync("/api/clips/run", content: null, ct), cancellationToken);
            await EnsureSuccessAsync(response, "chạy ghi clip");
        }

        private static async Task<ClipOverviewDto> ReadClipOverviewAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
            await response.Content.ReadFromJsonAsync<ClipOverviewDto>(_jsonOpts, cancellationToken)
                ?? throw new InvalidOperationException("BackendV2 trả về cấu hình clip rỗng.");
    }

    /// <summary>Khớp BackendV2.Clips.ClipSettings.</summary>
    public sealed record ClipSettingsDto(bool Enabled, int IntervalMinutes, int ClipSeconds, int RetentionDays);

    /// <summary>Khớp BackendV2.Clips.ClipSettingLimits.</summary>
    public sealed record ClipLimitsDto(
        int MinIntervalMinutes, int MaxIntervalMinutes,
        int MinClipSeconds, int MaxClipSeconds,
        int MinRetentionDays, int MaxRetentionDays);

    /// <summary>Khớp BackendV2.Clips.ClipSkip.</summary>
    public sealed record ClipSkipDto(string CameraId, string Reason);

    /// <summary>Khớp BackendV2.Clips.ClipRunSummary.</summary>
    public sealed record ClipRunSummaryDto(
        DateTimeOffset StartedAt,
        DateTimeOffset FinishedAt,
        bool Manual,
        int CameraCount,
        int SavedCount,
        IReadOnlyList<ClipSkipDto> Skipped,
        int ExpiredDeleted,
        string? Error);

    /// <summary>Khớp BackendV2.Clips.ClipCaptureStatus.</summary>
    public sealed record ClipStatusDto(bool IsRunning, DateTimeOffset? NextRunAt, ClipRunSummaryDto? LastRun);

    /// <summary>Khớp BackendV2.Controllers.ClipOverview.</summary>
    public sealed record ClipOverviewDto(ClipSettingsDto Settings, ClipLimitsDto Limits, ClipStatusDto Status, int Fps);
}
