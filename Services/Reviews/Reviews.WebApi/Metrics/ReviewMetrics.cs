using System.Diagnostics.Metrics;

namespace Reviews.WebApi.Metrics;

/// <summary>
/// Бізнес-метрики сервісу відгуків. Meter "Reviews.WebApi" через IMeterFactory; Singleton; додано в ServiceDefaults.
///
///   reviews.created             Counter&lt;long&gt;      {review}  тег review.rating (1..5 — 5 значень, низька кардинальність)
///   reviews.operation.duration  Histogram&lt;double&gt;  ms        теги operation (create), status (success|failure)
///   reviews.operations.active   ObservableGauge     {operation}
/// </summary>
public sealed class ReviewMetrics
{
    public const string MeterName = "Reviews.WebApi";

    private readonly Counter<long> _reviewsCreated;
    private readonly Histogram<double> _operationDuration;
    private long _active;

    public ReviewMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _reviewsCreated = meter.CreateCounter<long>(
            "reviews.created", unit: "{review}", description: "Number of created reviews");
        _operationDuration = meter.CreateHistogram<double>(
            "reviews.operation.duration", unit: "ms", description: "Duration of review operations");
        meter.CreateObservableGauge(
            "reviews.operations.active", () => Interlocked.Read(ref _active),
            unit: "{operation}", description: "Review operations currently in progress");
    }

    public void ReviewCreated(int rating) =>
        _reviewsCreated.Add(1, new KeyValuePair<string, object?>("review.rating", rating));

    /// <summary>Для ВСІХ виконань, включно з невдалими.</summary>
    public void RecordDuration(string operation, bool success, double ms) =>
        _operationDuration.Record(ms,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("status", success ? "success" : "failure"));

    public void OperationStarted() => Interlocked.Increment(ref _active);
    public void OperationFinished() => Interlocked.Decrement(ref _active);
}
