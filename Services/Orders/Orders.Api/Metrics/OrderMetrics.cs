using System.Diagnostics.Metrics;

namespace Orders.Api.Metrics;

/// <summary>
/// Бізнес-метрики сервісу замовлень (OpenTelemetry Meter API). Meter "Orders.Api" створюється через IMeterFactory
/// і додається в ServiceDefaults (.AddMeter("Orders.Api")). Реєструється як Singleton (Program.cs).
///
/// Інструменти:
///   orders.created            Counter&lt;long&gt;      {order}  тег order.status (New)
///   orders.confirmed          Counter&lt;long&gt;      {order}  тег order.status (Confirmed)
///   orders.operation.duration Histogram&lt;double&gt;  ms       теги operation (create|confirm|change_status|delete), status (success|failure)
///   orders.operations.active  ObservableGauge     {operation} — скільки бізнес-операцій виконується зараз
///
/// Кардинальність: лише теги з малою кількістю значень; ідентифікаторів замовлень / клієнтів у тегах НЕМАЄ.
/// </summary>
public sealed class OrderMetrics
{
    public const string MeterName = "Orders.Api";

    private readonly Counter<long> _ordersCreated;
    private readonly Counter<long> _ordersConfirmed;
    private readonly Histogram<double> _operationDuration;
    private long _activeOperations;

    public OrderMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _ordersCreated = meter.CreateCounter<long>(
            "orders.created", unit: "{order}", description: "Number of created orders");
        _ordersConfirmed = meter.CreateCounter<long>(
            "orders.confirmed", unit: "{order}", description: "Number of confirmed orders (stock written off)");
        _operationDuration = meter.CreateHistogram<double>(
            "orders.operation.duration", unit: "ms", description: "Duration of order operations");

        // Gauge — знімок поточного стану, значення читається callback-ом у момент збору метрик.
        meter.CreateObservableGauge(
            "orders.operations.active",
            () => Interlocked.Read(ref _activeOperations),
            unit: "{operation}", description: "Order operations currently in progress");
    }

    /// <summary>Збільшується одразу ПІСЛЯ успішного створення.</summary>
    public void OrderCreated(string status) =>
        _ordersCreated.Add(1, new KeyValuePair<string, object?>("order.status", status));

    public void OrderConfirmed() =>
        _ordersConfirmed.Add(1, new KeyValuePair<string, object?>("order.status", "Confirmed"));

    /// <summary>Записується для ВСІХ виконань — і успішних, і невдалих.</summary>
    public void RecordDuration(string operation, bool success, double ms) =>
        _operationDuration.Record(ms,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("status", success ? "success" : "failure"));

    public void OperationStarted() => Interlocked.Increment(ref _activeOperations);
    public void OperationFinished() => Interlocked.Decrement(ref _activeOperations);
}
