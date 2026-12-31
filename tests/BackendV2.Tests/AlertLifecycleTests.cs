using BackendV2.Data;
using BackendV2.Gateway;
using BackendV2.Gateway.Alerts;
using BackendV2.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace BackendV2.Tests;

public class AlertLifecycleTests
{
	[Fact]
	public async Task Alert_can_only_be_resolved_after_acknowledgement()
	{
		// Tạo database tạm trong bộ nhớ.
		await using var connection =
			new SqliteConnection("Data Source=:memory:");

		await connection.OpenAsync();

		// Khởi tạo các dịch vụ cần thiết.
		var services = new ServiceCollection();

		services.AddLogging();
		services.AddSignalR();

		services.AddDataProtection()
			.UseEphemeralDataProtectionProvider();

		services.AddDbContext<AppDbContext>(options =>
			options.UseSqlite(connection));

		services.AddGateway(
			new ConfigurationBuilder().Build());

		var clock = new FakeTimeProvider(
		new DateTimeOffset(
		2026, 12, 31, 2, 0, 0, TimeSpan.Zero));

		services.AddSingleton<TimeProvider>(clock);

		await using var provider =
			services.BuildServiceProvider(
				new ServiceProviderOptions
				{
					ValidateScopes = true
				});

		var alertId = Guid.NewGuid();
		var now = clock.GetUtcNow();

		// Tạo một cảnh báo chưa được xác nhận.
		using (var scope = provider.CreateScope())
		{
			var db = scope.ServiceProvider
				.GetRequiredService<AppDbContext>();

			await db.Database.EnsureCreatedAsync();

			db.Alerts.Add(new Alert
			{
				Id = alertId,
				Key = "intrusion:L1-N1",
				Rule = "radar_threshold",
				Severity = AlertSeverity.Critical,
				State = AlertState.Open,

				LineId = 1,
				NodeByteId = 1,
				NodeId = "L1-N1",

				SensorKind = "radar",
				Message = "Phat hien xam nhap",

				CreatedAt = now,
				UpdatedAt = now
			});

			await db.SaveChangesAsync();
		}

		var engine = provider
			.GetRequiredService<AlertEngine>();

		await engine.StartAsync(CancellationToken.None);

		try
		{
			// Thử đóng khi chưa xác nhận.
			var error =
				await Assert.ThrowsAsync
					<AlertStateConflictException>(
						async () =>
						{
							await engine.ResolveAsync(
							alertId,
							"test-admin",
							AlertConclusion.Test)
								.WaitAsync(
									TimeSpan.FromSeconds(5));
						});

			Assert.Contains("xác nhận", error.Message);

			// Kiểm tra lại database.
			using var scope = provider.CreateScope();

			var db = scope.ServiceProvider
				.GetRequiredService<AppDbContext>();

			var alert = await db.Alerts
				.AsNoTracking()
				.SingleAsync(a => a.Id == alertId);

			// Cảnh báo phải vẫn mở.
			Assert.Equal(AlertState.Open, alert.State);
			Assert.Null(alert.ResolvedAt);
			Assert.Null(alert.ResolvedBy);

			// Xác nhận cảnh báo lần đầu.
			var acknowledged = await engine.AcknowledgeAsync(
				alertId, "operator-1")
				.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.NotNull(acknowledged);
			Assert.Equal(AlertState.Acknowledged, acknowledged.State);
			Assert.Equal("operator-1", acknowledged.AcknowledgedBy);
			Assert.NotNull(acknowledged.AcknowledgedAt);
			Assert.Equal(AlertSeverity.Critical, acknowledged.Severity);

			// Lưu lại thời điểm xác nhận ban đầu.
			var firstAcknowledgedAt = acknowledged.AcknowledgedAt;
			clock.Advance(TimeSpan.FromSeconds(10));

			// Thử xác nhận lần thứ hai bằng người dùng khác.
			var repeated = await engine.AcknowledgeAsync(
				alertId, "operator-2")
				.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.NotNull(repeated);
			Assert.Equal(AlertState.Acknowledged, repeated.State);

			// Không được ghi đè thông tin xác nhận đầu tiên.
			Assert.Equal("operator-1", repeated.AcknowledgedBy);
			Assert.Equal(firstAcknowledgedAt, repeated.AcknowledgedAt);

			// Đóng cảnh báo sau khi đã xác nhận.
			var resolved = await engine.ResolveAsync(
				alertId,
				"operator-2",
				AlertConclusion.FalseAlarm,
				"Da kiem tra hien truong");

			Assert.NotNull(resolved);
			Assert.Equal(AlertState.Resolved, resolved.State);
			Assert.Equal("operator-2", resolved.ResolvedBy);
			Assert.NotNull(resolved.ResolvedAt);

			// Kiểm tra dữ liệu thực tế đã được lưu.
			var saved = await db.Alerts
				.AsNoTracking()
				.SingleAsync(a => a.Id == alertId);

			Assert.Equal(AlertState.Resolved, saved.State);
			Assert.Equal("operator-1", saved.AcknowledgedBy);
			Assert.Equal(firstAcknowledgedAt, saved.AcknowledgedAt);
			Assert.Equal("operator-2", saved.ResolvedBy);
			Assert.NotNull(saved.ResolvedAt);
			Assert.Equal(AlertSeverity.Critical, saved.Severity);
			Assert.Equal(AlertConclusion.FalseAlarm, saved.Conclusion);

			Assert.Equal("Da kiem tra hien truong", saved.ResolutionNote);
		}
		finally
		{
			using var timeout =
				new CancellationTokenSource(
					TimeSpan.FromSeconds(5));

			await engine.StopAsync(timeout.Token);
		}
	}
}