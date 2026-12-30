namespace BackendV2.Models;

/// <summary>
/// Bằng chứng từ cảm biến liên quan đến một cảnh báo.
/// </summary>
public class AlertEvidence
{
	public Guid Id { get; set; } = Guid.NewGuid();

	public Guid AlertId { get; set; }

	public string SensorId { get; set; } = string.Empty;
	public string SensorKind { get; set; } = string.Empty;
	public short SensorOrdinal { get; set; }

	public ReadingLevel Level { get; set; }
	public double Value { get; set; }
	public double? Threshold { get; set; }

	public DateTimeOffset ObservedAt { get; set; }
	public DateTimeOffset RecordedAt { get; set; }
}