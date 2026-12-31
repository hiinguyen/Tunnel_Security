using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Station.ServicesV2
{
    /// <summary>API cảnh báo (route api/alerts) và trạng thái tuyến/node (route api/lines) của BackendV2.</summary>
    public partial class ApiClient
    {
        private const int MaxActiveAlerts = 1000; // Trần limit của GET /api/alerts.
        private const int RecentAlerts = 200;

        public Task<List<BackendAlertDto>> GetActiveAlertsAsync() =>
            GetListAsync<BackendAlertDto>($"/api/alerts?activeOnly=true&limit={MaxActiveAlerts}");

        public Task<List<BackendAlertDto>> GetRecentAlertsAsync() =>
            GetListAsync<BackendAlertDto>($"/api/alerts?limit={RecentAlerts}");

        public Task<List<LineDto>> GetLinesAsync() => GetListAsync<LineDto>("/api/lines");

        public Task<List<LineNodeDto>> GetLineNodesAsync(int lineId) => GetListAsync<LineNodeDto>($"/api/lines/{lineId}/nodes");

        /// <summary>Trả về null khi cảnh báo không còn mở trên backend (404).</summary>
        public Task<BackendAlertDto?> AcknowledgeAlertAsync(Guid alertId, CancellationToken cancellationToken = default) =>
            PostAlertActionAsync(alertId, "acknowledge", "xác nhận cảnh báo", cancellationToken);

        /// <inheritdoc cref="AcknowledgeAlertAsync"/>

		public Task<BackendAlertDto?> ResolveAlertAsync(Guid alertId,int conclusion,string? note,CancellationToken cancellationToken = default) => PostAlertActionAsync(
		alertId,"resolve","kết thúc cảnh báo",cancellationToken,
		new
		{
			conclusion,
			note
		});

		private async Task<BackendAlertDto?> PostAlertActionAsync(Guid alertId,string action,string actionText,	CancellationToken cancellationToken,object? body = null)
		{
			using var response = await SendAuthorizedAsync(
				async ct =>
				{
					using var content = body is null
						? null
						: JsonContent.Create(body);

					return await _http.PostAsync(
						$"/api/alerts/{alertId}/{action}",
						content,
						ct);
				},
				cancellationToken);

			if (response.StatusCode == HttpStatusCode.NotFound)
				return null;

			await EnsureSuccessAsync(response, actionText);

			return await response.Content
				.ReadFromJsonAsync<BackendAlertDto>(
					_jsonOpts,
					cancellationToken)
				?? throw new InvalidOperationException(
					"BackendV2 trả về cảnh báo rỗng.");
		}
		private async Task<BackendAlertDto?> PostAlertActionAsync(
            Guid alertId, string action, string actionText, CancellationToken cancellationToken)
        {
            using var response = await SendAuthorizedAsync(
                ct => _http.PostAsync($"/api/alerts/{alertId}/{action}", content: null, ct), cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;

            await EnsureSuccessAsync(response, actionText);
            return await response.Content.ReadFromJsonAsync<BackendAlertDto>(_jsonOpts, cancellationToken)
                ?? throw new InvalidOperationException("BackendV2 trả về cảnh báo rỗng.");
        }
    }
}
