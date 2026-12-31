using System.Threading.Channels;
using BackendV2.Data;
using BackendV2.Gateway.Health;
using BackendV2.Gateway.Ingestion;
using BackendV2.Gateway.Realtime;
using BackendV2.Gateway.Uplink;
using BackendV2.Models;
using Microsoft.EntityFrameworkCore;

namespace BackendV2.Gateway.Alerts;

public abstract record AlertEvent;

/// <summary>Mức đã lọc dao động của một cảm biến thay đổi (xem <see cref="SensorLevelTracker"/>).</summary>
public sealed record SensorLevelChanged(
	string SensorId, string NodeId, int LineId, byte NodeByteId, string Kind, byte Ordinal,
	ReadingLevel Level, double Value, double? Threshold, DateTimeOffset At) : AlertEvent;

/// <summary>Sự kiện hiện trường hoặc phát hiện Edge AI đã phân loại (xem <see cref="FieldEventClassifier"/>).</summary>
public sealed record FieldEventRaised(
	NodeEntry Node, string Rule, int? Code, string? SensorKind, byte? Ordinal, double? Value, string Message, DateTimeOffset At) : AlertEvent;

/// <summary>Node bị xóa khỏi hệ thống: điều kiện của các cảnh báo tự đóng không còn ai theo dõi.</summary>
public sealed record NodeRemoved(string NodeId) : AlertEvent;

internal sealed record StoreRetryDue : AlertEvent;

public sealed record LivenessChanged(HealthTransition Transition) : AlertEvent;

internal sealed record OperatorRequest(Func<Task<object?>> Work, TaskCompletionSource<object?> Done) : AlertEvent;

public sealed record ActiveAlertInfo(Guid Id, int? LineId, AlertSeverity Severity);

public sealed record OpenIncidentInfo(Guid Id, int LineId, AlertSeverity Severity);

public sealed record AlertSnapshot(IReadOnlyList<ActiveAlertInfo> Alerts, IReadOnlyList<OpenIncidentInfo> Incidents)
{
	public static readonly AlertSnapshot Empty = new([], []);
}

/// <summary>Nơi nhận tín hiệu cảnh báo.</summary>
public interface IAlertSink
{
	void Post(AlertEvent e);
}

/// <summary>
/// Vòng đời cảnh báo và tình huống. Mọi sự kiện (từ cảm biến, sống/chết thiết bị, thao tác operator)
/// đi qua một hàng đợi và được xử lý tuần tự bởi một luồng duy nhất, nên trạng thái trong bộ nhớ không cần khóa.
/// </summary>
public sealed class AlertEngine : BackgroundService, IAlertSink
{
	public const string SystemActor = "system";

	private readonly IServiceScopeFactory _scopeFactory;
	private readonly RealtimeNotifier _notifier;
	private readonly UplinkPublisher _uplink;
	private readonly TimeProvider _time;
	private readonly ILogger<AlertEngine> _logger;
	private readonly Channel<AlertEvent> _events = Channel.CreateUnbounded<AlertEvent>(new UnboundedChannelOptions { SingleReader = true });
	private readonly Dictionary<string, Alert> _activeByKey = new();
	private readonly Dictionary<Guid, Incident> _openIncidents = new();
	private readonly Dictionary<Guid, List<Guid>> _incidentAlerts = new();

	private static readonly TimeSpan StoreRetryInterval = TimeSpan.FromSeconds(5);

	// Thay đổi chưa nằm trong CSDL (ghi lỗi, hoặc chỉ là bộ đếm gộp): ghi lại định kỳ tới khi được.
	private readonly Dictionary<Guid, Alert> _dirtyAlerts = new();
	private readonly Dictionary<Guid, Incident> _dirtyIncidents = new();

	// Bản ghi chưa từng ghi được vào CSDL: lần ghi sau phải Insert chứ không Update.
	private readonly HashSet<Guid> _unsavedAlerts = new();
	// Bằng chứng chưa lưu, giữ cùng cảnh báo cho đến khi giao dịch thành công.
	private readonly Dictionary<Guid, List<AlertEvidence>> _pendingEvidence = new();
	private readonly HashSet<Guid> _unsavedIncidents = new();
	private readonly SensorLevelTracker _levels;
	private volatile AlertSnapshot _snapshot = AlertSnapshot.Empty;

	public AlertEngine(
		IServiceScopeFactory scopeFactory, RealtimeNotifier notifier, UplinkPublisher uplink, SensorLevelTracker levels,
		TimeProvider time, ILogger<AlertEngine> logger)
	{
		_scopeFactory = scopeFactory;
		_levels = levels;
		_notifier = notifier;
		_uplink = uplink;
		_time = time;
		_logger = logger;
	}

	public AlertSnapshot Snapshot => _snapshot;

	public void Post(AlertEvent e) => _events.Writer.TryWrite(e);

	public Task<Alert?> AcknowledgeAsync(Guid alertId, string actor) =>
		RunAsync(() => ChangeAlertAsync(alertId, AlertState.Acknowledged, actor));

	public Task<Alert?> ResolveAsync(
	Guid alertId,string actor,AlertConclusion conclusion,string? note = null)
	{
		return RunAsync(() => ChangeAlertAsync(
			alertId,
			AlertState.Resolved,
			actor,
			conclusion,
			note));
	}

	public Task<Incident?> SetIncidentStateAsync(Guid incidentId, IncidentState state, string actor, string? note) =>
		RunAsync(() => ChangeIncidentAsync(incidentId, state, actor, note));

	public override async Task StartAsync(CancellationToken cancellationToken)
	{
		using (var scope = _scopeFactory.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			foreach (var alert in await db.Alerts.AsNoTracking().Where(a => a.State != AlertState.Resolved).ToListAsync(cancellationToken))
			{
				_activeByKey[alert.Key] = alert;
			}

			foreach (var incident in await db.Incidents.AsNoTracking().Where(i => i.State != IncidentState.Closed).ToListAsync(cancellationToken))
			{
				_openIncidents[incident.Id] = incident;
			}

			var openIds = _openIncidents.Keys.ToList();
			var members = await db.Alerts.AsNoTracking()
				.Where(a => a.IncidentId != null && openIds.Contains(a.IncidentId.Value))
				.Select(a => new { a.Id, IncidentId = a.IncidentId!.Value })
				.ToListAsync(cancellationToken);
			foreach (var group in members.GroupBy(m => m.IncidentId))
			{
				_incidentAlerts[group.Key] = group.Select(m => m.Id).ToList();
			}
		}

		RefreshSnapshot();
		await base.StartAsync(cancellationToken);
	}

	public override async Task StopAsync(CancellationToken cancellationToken)
	{
		await base.StopAsync(cancellationToken);
		if (ExecuteTask is { IsCompleted: true } && _dirtyAlerts.Count + _dirtyIncidents.Count > 0)
		{
			await PersistAsync([.. _dirtyAlerts.Values], [.. _dirtyIncidents.Values]);
		}
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		await using var retry = _time.CreateTimer(_ => Post(new StoreRetryDue()), null, StoreRetryInterval, StoreRetryInterval);
		await foreach (var e in _events.Reader.ReadAllAsync(stoppingToken))
		{
			try
			{
				switch (e)
				{
					case SensorLevelChanged s:
						await OnSensorLevelAsync(s);
						break;
					case FieldEventRaised f:
						await OnFieldEventAsync(f);
						break;
					case NodeRemoved n:
						await OnNodeRemovedAsync(n.NodeId);
						break;
					case StoreRetryDue when _dirtyAlerts.Count + _dirtyIncidents.Count > 0:
						await PersistAsync([.. _dirtyAlerts.Values], [.. _dirtyIncidents.Values]);
						break;
					case LivenessChanged l:
						await OnLivenessAsync(l.Transition);
						break;
					case OperatorRequest r:
						r.Done.TrySetResult(await r.Work());
						break;
				}
			}
			catch (Exception ex)
			{
				_logger.LogError(ex, "[Alerts] Failed to process {Event}", e.GetType().Name);
				if (e is OperatorRequest failed)
				{
					failed.Done.TrySetException(ex);
				}
			}

			RefreshSnapshot();
		}
	}

	/// <summary>
	/// Tìm theo khóa mới của nhóm; nếu là An ninh, tìm cả cảnh báo cũ đang mở
	/// theo Node để không tạo sự việc mới chỉ vì thay đổi cách đặt khóa.
	/// </summary>
	private Alert? FindActiveAlert(string key, string? nodeId, int? lineId,
		short? nodeByteId, bool isSecurity)
	{
		if (_activeByKey.TryGetValue(key, out var active))
		{
			return active;
		}

		if (!isSecurity)
		{
			return null;
		}

		return _activeByKey.Values
			.Where(a => a.Rule != AlertRules.Unclassified
				&& (AlertRules.IsSecurity(a) || SensorAlertPolicy.IsIntrusion(a.SensorKind))
				&& ((!string.IsNullOrEmpty(nodeId) && a.NodeId == nodeId)
					|| (lineId.HasValue && nodeByteId.HasValue
						&& a.LineId == lineId && a.NodeByteId == nodeByteId)))
			.OrderByDescending(a => a.UpdatedAt)
			.FirstOrDefault();
	}

	private void QueueSensorEvidence(Alert alert, SensorLevelChanged signal)
	{
		var evidence = new AlertEvidence
		{
			AlertId = alert.Id,
			SensorId = signal.SensorId,
			SensorKind = signal.Kind,
			SensorOrdinal = signal.Ordinal,
			Level = signal.Level,
			Value = signal.Value,
			Threshold = signal.Threshold,
			ObservedAt = signal.At,
			RecordedAt = _time.GetUtcNow()
		};

		if (!_pendingEvidence.TryGetValue(alert.Id, out var entries))
		{
			entries = new List<AlertEvidence>();
			_pendingEvidence[alert.Id] = entries;
		}

		entries.Add(evidence);
		// Cơ chế retry của master sẽ lưu cả cảnh báo lẫn bằng chứng.
		_dirtyAlerts[alert.Id] = alert;
	}

	private async Task OnSensorLevelAsync(SensorLevelChanged e)
	{
		var isSecurity = SensorAlertPolicy.IsIntrusion(e.Kind);
		var key = isSecurity ? DeviceIds.SecurityAlertKey(e.NodeId) : DeviceIds.SensorAlertKey(e.SensorId);
		var active = FindActiveAlert(key, e.NodeId, e.LineId, e.NodeByteId, isSecurity);

		if (e.Level == ReadingLevel.Normal)
		{
			if (active is not null)
			{
				QueueSensorEvidence(active, e);
				if (SensorAlertPolicy.CanAutoResolve(e.Kind))
				{
					await ResolveAsync(active, SystemActor);
				}
				else
				{
					// Radar trở về bình thường chỉ thêm bằng chứng; không đóng An ninh.
					await PersistAsync([active], []);
				}
			}

			return;
		}

		var severity = SensorAlertPolicy.GetSeverity(e.Kind, e.Level);
		if (!isSecurity && active is not null && severity <= active.Severity)
		{
			// Mức môi trường giảm không phải một lần phát hiện mới.
			// Vẫn ghi lại thay đổi tín hiệu nhưng không tăng bộ đếm hay báo lại.
			QueueSensorEvidence(active, e);
			await PersistAsync([active], []);
			return;
		}

		await RaiseAsync(new Alert
		{
			Key = key,
			Rule = $"{e.Kind}_threshold",
			Severity = severity,
			LineId = e.LineId,
			NodeByteId = e.NodeByteId,
			NodeId = e.NodeId,
			SensorId = e.SensorId,
			SensorKind = e.Kind,
			SensorOrdinal = e.Ordinal,
			Value = e.Value,
			Threshold = e.Threshold,
			Message = SensorMessage(e),
			CreatedAt = e.At,
			UpdatedAt = e.At
		}, e);
	}

	private Task OnFieldEventAsync(FieldEventRaised e)
	{
		var (line, nodeByteId, nodeId, _) = e.Node;
		var isUnclassified = e.Rule == AlertRules.Unclassified;
		return RaiseAsync(new Alert
		{
			Key = isUnclassified ? DeviceIds.EventAlertKey(nodeId, e.Code) : DeviceIds.SecurityAlertKey(nodeId),
			Rule = e.Rule,
			Severity = isUnclassified ? AlertSeverity.High : AlertSeverity.Critical,
			LineId = line,
			NodeByteId = nodeByteId,
			NodeId = nodeId,
			SensorId = e is { SensorKind: { } kind, Ordinal: { } ordinal } ? DeviceIds.Sensor(line, nodeByteId, kind, ordinal) : null,
			SensorKind = e.SensorKind,
			SensorOrdinal = e.Ordinal,
			Value = e.Value,
			Message = e.Message,
			CreatedAt = e.At,
			UpdatedAt = e.At
		});
	}

	/// <summary>Mở cảnh báo mới, hoặc gộp tín hiệu vào cảnh báo đang mở cùng khóa.</summary>
	private async Task RaiseAsync(Alert signal, SensorLevelChanged? sensorEvidence = null)
	{
		var isSecurity = signal.Rule != AlertRules.Unclassified
			&& (AlertRules.IsSecurity(signal) || SensorAlertPolicy.IsIntrusion(signal.SensorKind));
		var active = FindActiveAlert(signal.Key, signal.NodeId, signal.LineId, signal.NodeByteId, isSecurity);

		if (active is null)
		{
			_activeByKey[signal.Key] = signal;
			if (sensorEvidence is not null)
			{
				QueueSensorEvidence(signal, sensorEvidence);
			}

			await SaveAlertAsync(signal, isNew: true);
			await CorrelateAsync(signal);
			return;
		}

		active.Occurrences++;
		if (signal.UpdatedAt > active.UpdatedAt)
		{
			active.UpdatedAt = signal.UpdatedAt;
		}

		if (sensorEvidence is not null)
		{
			QueueSensorEvidence(active, sensorEvidence);
			active.SensorId = sensorEvidence.SensorId;
			active.SensorKind = sensorEvidence.Kind;
			active.SensorOrdinal = sensorEvidence.Ordinal;
			active.Value = sensorEvidence.Value;
			active.Threshold = sensorEvidence.Threshold;
			active.Message = signal.Message;
		}

		if (signal.Severity <= active.Severity)
		{
			// Không báo lại cho người trực; bộ đếm được ghi ở lần ghi định kỳ để tín hiệu dồn dập không dội vào CSDL.
			_dirtyAlerts[active.Id] = active;
			await ReopenIncidentAsync(active);
			return;
		}

		// Cảnh báo chỉ tăng mức, giữ mức cao nhất đã gặp cho tới khi đóng.
		active.Severity = signal.Severity;
		active.Value = signal.Value;
		active.Threshold = signal.Threshold;
		active.Message = signal.Message;
		await SaveAlertAsync(active, isNew: false);
		await ReopenIncidentAsync(active);
		await CorrelateAsync(active);
	}

	/// <summary>
	/// Sự việc đã đóng mà cảnh báo an ninh của nó còn mở: tín hiệu mới là một sự việc mới, nếu không lần xâm nhập sau sẽ bị gộp
	/// vào cảnh báo cũ mà không ai được báo.
	/// </summary>
	private async Task ReopenIncidentAsync(Alert alert)
	{
		if (!AlertRules.IsSecurity(alert) || alert.IncidentId is not { } previous || _openIncidents.ContainsKey(previous))
		{
			return;
		}

		alert.IncidentId = null;
		await CorrelateAsync(alert);
		alert.IncidentId ??= previous;
	}

	private async Task OnNodeRemovedAsync(string nodeId)
	{
		foreach (var alert in _activeByKey.Values.Where(a => a.NodeId == nodeId && !AlertRules.IsSecurity(a)).ToList())
		{
			await ResolveAsync(alert, SystemActor);
		}
	}

	private async Task OnLivenessAsync(HealthTransition t)
	{
		if (t.To == Liveness.Unknown)
		{
			return;
		}

		var key = t.IsGateway ? DeviceIds.GatewayOfflineAlertKey(t.LineId) : DeviceIds.NodeOfflineAlertKey(t.LineId, t.NodeByteId!.Value);
		_activeByKey.TryGetValue(key, out var active);

		if (t.To == Liveness.Online)
		{
			if (active is not null)
			{
				await ResolveAsync(active, SystemActor);
			}

			return;
		}

		if (active is not null)
		{
			return;
		}

		var alert = new Alert
		{
			Key = key,
			Rule = t.IsGateway ? "gateway_offline" : "node_offline",
			Severity = t.IsGateway ? AlertSeverity.High : AlertSeverity.Medium,
			LineId = t.LineId,
			NodeByteId = t.NodeByteId,
			NodeId = t.IsGateway ? null : DeviceIds.Node(t.LineId, t.NodeByteId!.Value),
			Message = t.IsGateway
				? $"Mất kết nối NM tuyến {t.LineId}"
				: $"Mất kết nối N{t.NodeByteId} tuyến {t.LineId}",
			CreatedAt = t.At,
			UpdatedAt = t.At
		};
		_activeByKey[key] = alert;
		await SaveAlertAsync(alert, isNew: true);
	}

	private async Task CorrelateAsync(Alert alert)
	{
		var decision = IncidentCorrelator.Decide(alert, _activeByKey.Values, _openIncidents.Values, _time.GetUtcNow());
		Incident incident;
		var isNew = false;
		var members = new List<Alert> { alert };

		if (decision.AttachTo is { } existingId && _openIncidents.TryGetValue(existingId, out var existing))
		{
			incident = existing;
		}
		else if (decision.CreateType is { } type)
		{
			isNew = true;
			incident = new Incident
			{
				Type = type,
				Severity = alert.Severity,
				LineId = alert.LineId!.Value,
				CreatedAt = alert.UpdatedAt,
				UpdatedAt = alert.UpdatedAt
			};
			_openIncidents[incident.Id] = incident;
			members.AddRange(_activeByKey.Values.Where(a => decision.Partners.Contains(a.Id)));
		}
		else
		{
			return;
		}

		var nodes = IncidentCorrelator.ParseNodes(incident.NodeByteIds).ToList();
		foreach (var member in members)
		{
			member.IncidentId = incident.Id;
			nodes.Add(member.NodeByteId!.Value);
			incident.Severity = (AlertSeverity)Math.Max((int)incident.Severity, (int)member.Severity);
			incident.Type = (IncidentType)Math.Max((int)incident.Type, (int)IncidentCorrelator.TypeOf(member));
		}

		incident.NodeByteIds = IncidentCorrelator.FormatNodes(nodes);
		incident.UpdatedAt = _time.GetUtcNow();

		if (isNew)
		{
			_unsavedIncidents.Add(incident.Id);
		}

		var ids = _incidentAlerts.TryGetValue(incident.Id, out var known) ? known : _incidentAlerts[incident.Id] = [];
		ids.AddRange(members.Select(m => m.Id).Where(id => !ids.Contains(id)));

		await PersistAsync(members, [incident]);
		_logger.LogWarning("[Alerts] Incident {Id} ({Type}, {Severity}) on line {Line}, nodes {Nodes}",
			incident.Id, incident.Type, incident.Severity, incident.LineId, incident.NodeByteIds);
		await PublishIncidentAsync(incident);
	}

	private async Task<Alert?> ChangeAlertAsync(Guid alertId,AlertState state,string actor,AlertConclusion? conclusion = null,string? note = null)
	{
		var alert = _activeByKey.Values.FirstOrDefault(a => a.Id == alertId);
		if (alert is null)
		{
			return null;
		}

		if (state == AlertState.Resolved)
		{
			if (alert.State != AlertState.Acknowledged)
			{
				throw new AlertStateConflictException(
					"Phải xác nhận cảnh báo trước khi đóng.");
			}

			if (conclusion is null ||
				!Enum.IsDefined(conclusion.Value))
			{
				throw new ArgumentException(
					"Kết luận xử lý không hợp lệ.");
			}

			if (note is { Length: > 1000 })
			{
				throw new ArgumentException(
					"Ghi chú không được vượt quá 1000 ký tự.");
			}

			alert.Conclusion = conclusion.Value;

			alert.ResolutionNote =
				string.IsNullOrWhiteSpace(note)
					? null
					: note.Trim();

			await ResolveAsync(alert, actor);
			return alert;
		}

		if (alert.State == AlertState.Open)
		{
			alert.State = AlertState.Acknowledged;
			alert.AcknowledgedAt = _time.GetUtcNow();
			alert.AcknowledgedBy = actor;
			alert.UpdatedAt = alert.AcknowledgedAt.Value;
			await SaveAlertAsync(alert, isNew: false);
		}

		return alert;
	}

	private async Task<Incident?> ChangeIncidentAsync(Guid incidentId, IncidentState state, string actor, string? note)
	{
		if (!_openIncidents.TryGetValue(incidentId, out var incident))
		{
			return null;
		}

		incident.State = state;
		incident.Operator = actor;
		incident.Note = note ?? incident.Note;
		incident.UpdatedAt = _time.GetUtcNow();
		if (state == IncidentState.Closed)
		{
			incident.ClosedAt = incident.UpdatedAt;
			_openIncidents.Remove(incidentId);
		}

		await PersistAsync([], [incident]);
		await PublishIncidentAsync(incident);
		if (state == IncidentState.Closed)
		{
			_incidentAlerts.Remove(incidentId);
		}

		return incident;
	}

	private async Task ResolveAsync(Alert alert, string actor)
	{
		alert.State = AlertState.Resolved;
		alert.ResolvedAt = _time.GetUtcNow();
		alert.ResolvedBy = actor;
		alert.UpdatedAt = alert.ResolvedAt.Value;
		_activeByKey.Remove(alert.Key);
		if (actor != SystemActor)
		{
			// Operator đóng tay khi cảm biến có thể vẫn vượt ngưỡng: quên mức đã lọc để lần đo sau báo lại.
			ForgetLevels(alert);
		}

		await SaveAlertAsync(alert, isNew: false);
	}

	private void ForgetLevels(Alert alert)
	{
		if (AlertRules.IsSecurity(alert) && alert.NodeId is not null)
		{
			_levels.ResetAll($"{alert.NodeId}-{AlertRules.RadarKind}-"); // Cảnh báo an ninh gộp mọi radar của node.
		}
		else if (alert.SensorId is not null)
		{
			_levels.Reset(alert.SensorId);
		}
	}

	private async Task SaveAlertAsync(Alert alert, bool isNew)
	{
		if (isNew)
		{
			_unsavedAlerts.Add(alert.Id);
		}

		await PersistAsync([alert], []);
		_logger.LogInformation("[Alerts] {State} {Severity} {Key}: {Message}", alert.State, alert.Severity, alert.Key, alert.Message);
		await _notifier.BroadcastAsync(RealtimeNotifier.AlertChanged, alert);
		_uplink.PublishAlert(alert);
		_uplink.RequestSafetyRefresh();
	}

	/// <summary>
	/// Ghi CSDL nhưng không để lỗi CSDL chặn việc báo cho Station và Center: trạng thái trong bộ nhớ là nguồn đúng,
	/// bản ghi chưa ghi được nằm trong danh sách ghi lại, thử lại mỗi <see cref="StoreRetryInterval"/>.
	/// </summary>
	private async Task PersistAsync(IReadOnlyList<Alert> alerts, IReadOnlyList<Incident> incidents)
	{
		// Cảnh báo trỏ tới tình huống chưa ghi được thì phải ghi kèm tình huống đó, nếu không vi phạm khóa ngoại.
		var allIncidents = incidents
			.Concat(alerts.Where(a => a.IncidentId is { } id && _unsavedIncidents.Contains(id))
				.Select(a => FindIncident(a.IncidentId!.Value)).OfType<Incident>())
			.DistinctBy(i => i.Id)
			.ToList();

		var pendingAlertIds = alerts.Select(a => a.Id)
			.Distinct()
			.Where(id => _pendingEvidence.ContainsKey(id))
			.ToList();
		var evidenceEntries = pendingAlertIds
			.SelectMany(id => _pendingEvidence[id])
			.ToList();

		try
		{
			using var scope = _scopeFactory.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			foreach (var incident in allIncidents)
			{
				if (_unsavedIncidents.Contains(incident.Id))
				{
					db.Incidents.Add(incident);
				}
				else
				{
					db.Incidents.Update(incident);
				}
			}

			foreach (var alert in alerts)
			{
				if (_unsavedAlerts.Contains(alert.Id))
				{
					db.Alerts.Add(alert);
				}
				else
				{
					db.Alerts.Update(alert);
				}
			}

			db.AlertEvidenceEntries.AddRange(evidenceEntries);
			await db.SaveChangesAsync();

			// Chỉ bỏ bằng chứng khỏi hàng đợi khi ghi thành công.
			foreach (var alertId in pendingAlertIds)
			{
				_pendingEvidence.Remove(alertId);
			}

			_unsavedIncidents.ExceptWith(allIncidents.Select(i => i.Id));
			_unsavedAlerts.ExceptWith(alerts.Select(a => a.Id));
			foreach (var alert in alerts)
			{
				_dirtyAlerts.Remove(alert.Id);
			}

			foreach (var incident in allIncidents)
			{
				_dirtyIncidents.Remove(incident.Id);
			}
		}
		catch (Exception ex)
		{
			foreach (var alert in alerts)
			{
				_dirtyAlerts[alert.Id] = alert;
			}

			foreach (var incident in allIncidents)
			{
				_dirtyIncidents[incident.Id] = incident;
			}

			_logger.LogError("[Alerts] Failed to persist {Alerts} alert(s) / {Incidents} incident(s), will retry: {Message}",
				alerts.Count, allIncidents.Count, ex.GetBaseException().Message);
		}
	}

	private Incident? FindIncident(Guid id) =>
		_openIncidents.TryGetValue(id, out var open) ? open : _dirtyIncidents.GetValueOrDefault(id);

	private async Task PublishIncidentAsync(Incident incident)
	{
		var alertIds = _incidentAlerts.TryGetValue(incident.Id, out var ids) ? ids.ToList() : [];

		await _notifier.BroadcastAsync(RealtimeNotifier.IncidentChanged, new { incident, alertIds });
		_uplink.PublishIncident(incident, alertIds);
		_uplink.RequestSafetyRefresh();
	}

	private async Task<T?> RunAsync<T>(
	Func<Task<T?>> work) where T : class
	{
		var done = new TaskCompletionSource<object?>(
			TaskCreationOptions.RunContinuationsAsynchronously);

		Post(new OperatorRequest(
			async () => await work(), done));

		return (T?)await done.Task;
	}

	private void RefreshSnapshot() =>
		_snapshot = new AlertSnapshot(
			_activeByKey.Values.Select(a => new ActiveAlertInfo(a.Id, a.LineId, a.Severity)).ToList(),
			_openIncidents.Values.Select(i => new OpenIncidentInfo(i.Id, i.LineId, i.Severity)).ToList());

	private static string SensorMessage(SensorLevelChanged e)
	{
		var profile = SensorFrameDecoder.Profiles[e.Kind];
		var level = e.Level == ReadingLevel.Critical ? "nguy hiểm" : "cảnh báo";
		return $"{profile.Name} vượt ngưỡng {level} tại N{e.NodeByteId} tuyến {e.LineId}: {e.Value:0.##} {profile.Unit} (ngưỡng {e.Threshold:0.##})";
	}
}
