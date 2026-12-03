using System.Diagnostics.Metrics;
using Microsoft.Extensions.Caching.Memory;

namespace Catalog.Api.Metrics;

/// <summary>
/// Бізнес-метрики Каталогу (OpenTelemetry Meter API). Meter "Catalog.Api" через IMeterFactory; Singleton (Program.cs);
/// Meter додано в ServiceDefaults (.AddMeter("Catalog.Api")). Метрики кешу L1/L2 — окремий Meter "Platform.Cache" (Лаб. 06).
///
///   products.created            Counter&lt;long&gt;      {product}   тег result (success)
///   products.updated            Counter&lt;long&gt;      {product}   тег operation (update|change_price|add_stock|remove_stock|delete)
///   catalog.operation.duration  Histogram&lt;double&gt;  ms          теги operation, status (success|failure)
///   catalog.cache.l1.entries    ObservableGauge     {entry}     поточна кількість записів у L1 (IMemoryCache)
///
/// Кардинальність низька: productId / brandId у теги не потрапляють.
/// </summary>
public sealed class CatalogMetrics
{
    public const string MeterName = "Catalog.Api";

    private readonly Counter<long> _productsCreated;
    private readonly Counter<long> _productsUpdated;
    private readonly Histogram<double> _operationDuration;

    public CatalogMetrics(IMeterFactory meterFactory, IMemoryCache memoryCache)
    {
        var meter = meterFactory.Create(MeterName);

        _productsCreated = meter.CreateCounter<long>(
            "products.created", unit: "{product}", description: "Number of created products");
        _productsUpdated = meter.CreateCounter<long>(
            "products.updated", unit: "{product}", description: "Number of product changes by operation");
        _operationDuration = meter.CreateHistogram<double>(
            "catalog.operation.duration", unit: "ms", description: "Duration of catalog write operations");

        // Gauge: знімок у момент збору (MemoryCacheOptions.TrackStatistics = true у Program.cs).
        meter.CreateObservableGauge(
            "catalog.cache.l1.entries",
            () => (memoryCache as MemoryCache)?.GetCurrentStatistics()?.CurrentEntryCount ?? 0,
            unit: "{entry}", description: "Current number of entries in L1 memory cache");
    }

    public void ProductCreated() =>
        _productsCreated.Add(1, new KeyValuePair<string, object?>("result", "success"));

    public void ProductUpdated(string operation) =>
        _productsUpdated.Add(1, new KeyValuePair<string, object?>("operation", operation));

    /// <summary>Для ВСІХ виконань, включно з невдалими.</summary>
    public void RecordDuration(string operation, bool success, double ms) =>
        _operationDuration.Record(ms,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("status", success ? "success" : "failure"));
}
