namespace BackendV2.Gateway.Alerts;

/// <summary>
/// Lỗi khi thao tác không phù hợp với
/// trạng thái hiện tại của cảnh báo.
/// </summary>
public sealed class AlertStateConflictException : Exception
{
	public AlertStateConflictException(string message)
		: base(message)
	{
	}
}