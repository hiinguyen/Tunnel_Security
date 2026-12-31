using System;

namespace Station.ServicesV2
{
    /// <summary>
    /// Khớp BackendV2.Models.Alert: thân của GET /api/alerts và của sự kiện SignalR "AlertChanged".
    /// Enum là int vì BackendV2 không cấu hình JsonStringEnumConverter.
    /// </summary>
    public sealed record BackendAlertDto
    {
        public const int StateOpen = 0;
        public const int StateAcknowledged = 1;
        public const int StateResolved = 2;

        public const int SeverityMedium = 1;
        public const int SeverityHigh = 2;
        public const int SeverityCritical = 3;

        public Guid Id { get; init; }
        public string Key { get; init; } = string.Empty;
        public string Rule { get; init; } = string.Empty;
        public int Severity { get; init; }
        public int State { get; init; }
        public int? LineId { get; init; }
        public short? NodeByteId { get; init; }
        public string? NodeId { get; init; }
        public string? SensorId { get; init; }
        public string? SensorKind { get; init; }
        public short? SensorOrdinal { get; init; }
        public double? Value { get; init; }
        public double? Threshold { get; init; }
        public string Message { get; init; } = string.Empty;
        public DateTimeOffset CreatedAt { get; init; }
        public DateTimeOffset UpdatedAt { get; init; }
        public DateTimeOffset? AcknowledgedAt { get; init; }
        public string? AcknowledgedBy { get; init; }
        public DateTimeOffset? ResolvedAt { get; init; }
        public string? ResolvedBy { get; init; }
        public Guid? IncidentId { get; init; }
    }

    /// <summary>Khớp thứ tự khai báo của Liveness trong BackendV2.</summary>
    public enum Liveness
    {
        Unknown = 0,
        Online = 1,
        Offline = 2
    }

    /// <summary>Sự kiện SignalR "NodeChanged".</summary>
    public sealed record NodeChangedDto
    {
        public string NodeId { get; init; } = string.Empty;
        public Liveness State { get; init; }
    }

    /// <summary>Phần Station dùng của GET /api/lines.</summary>
    public sealed record LineDto
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
    }

    /// <summary>Phần Station dùng của GET /api/lines/{id}/nodes (trạng thái đang có trong bộ nhớ backend).</summary>
    public sealed record LineNodeDto
    {
        public string Id { get; init; } = string.Empty;
        public Liveness State { get; init; }
    }
}
