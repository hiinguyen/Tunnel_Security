using BackendV2.Data;
using BackendV2.Models;
using Microsoft.Extensions.Options;

namespace BackendV2.Gateway.Ingestion;

/// <summary>Ghi số đo (docs mục 8.2); quy tắc giữ và thử lại ở <see cref="TimeSeriesBatchWriter{T}"/>.</summary>
public sealed class ReadingWriter(
    IOptions<ReadingWriterOptions> options, IServiceScopeFactory scopeFactory, TimeSeriesSchema schema, TimeProvider time,
    ILogger<ReadingWriter> logger)
    : TimeSeriesBatchWriter<Reading>(
        options.Value.Capacity, options.Value.BatchSize, TimeSpan.FromMilliseconds(options.Value.FlushIntervalMs),
        scopeFactory, schema, time, logger);
