using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ConstraintStore;

/// <summary>
/// High-performance metrics infrastructure for event store operations using System.Diagnostics.Metrics.
/// </summary>
/// <remarks>
/// <para>Provides observable metrics compatible with OpenTelemetry and other monitoring systems.</para>
/// <para>Performance characteristics:</para>
/// <list type="bullet">
///   <item>Near-zero overhead when no listeners are attached</item>
///   <item>Lock-free metric recording</item>
///   <item>Batched aggregation for high-frequency operations</item>
///   <item>Optimized for ultra-hot path code execution</item>
/// </list>
/// <para>Metrics are exported via the standard .NET Metrics API and can be consumed by:</para>
/// <list type="bullet">
///   <item>OpenTelemetry collectors</item>
///   <item>Application Insights</item>
///   <item>Prometheus exporters</item>
///   <item>Custom metric listeners</item>
/// </list>
/// </remarks>
/// <example>
/// To enable a metrics collection with OpenTelemetry:
/// <code>
/// services.AddOpenTelemetry()
///     .WithMetrics(builder => builder
///         .AddMeter(EventStoreMetrics.MeterName));
/// </code>
/// </example>
public sealed class ConstraintStoreMetrics : IDisposable
{
    /// <summary>
    /// The meter name for all event store metrics.
    /// Use this when configuring metric exporters and listeners.
    /// </summary>
    public const string MeterName = "DRC.EventSourcing";

    private readonly Meter _meter;
    private readonly string _storeName;

    // Counters - accumulate values over time
    private readonly Counter<long> _keysReserved;
    private readonly Counter<long> _keysRead;
    private readonly Counter<long> _keysConfirmed;
    private readonly Counter<long> _keysReleased;

    // Histograms - track distribution of values
    private readonly Histogram<double> _reservedDuration;
    private readonly Histogram<double> _releasedDuration;
    private readonly Histogram<double> _confirmedDuration;
    private readonly Histogram<double> _readDuration;
    
    // Observable gauges - poll current state
    private long _activeConnections;
    private long _activeTransactions;

 
    public ConstraintStoreMetrics(string storeName)
    {
        _storeName = storeName ?? throw new ArgumentNullException(nameof(storeName));
        _meter = new Meter(MeterName, "1.0.0");

        // Initialize counters
        _keysReserved = _meter.CreateCounter<long>(
            "constraint.keys.reserved",
            unit: "domain-keys",
            description: "Total number of keys reserved for append operations");

        _keysRead = _meter.CreateCounter<long>(
            "constraint.keys.read",
            unit: "domain-keys",
            description: "Total number of keys read for read operations");

        _keysConfirmed = _meter.CreateCounter<long>(
            "constraint.keys.confirmed",
            unit: "domain-keys",
            description: "Total number of keys confirmed");


        _keysReleased = _meter.CreateCounter<long>(
            "constraint.keys.released",
            unit: "domain-keys",
            description: "Total number of keys released");

        // Initialize observable gauges
        _meter.CreateObservableGauge(
            "constraint.connections.active",
            () => new Measurement<long>(_activeConnections, new KeyValuePair<string, object?>("store", _storeName)),
            unit: "connections",
            description: "Number of active database connections");

        _meter.CreateObservableGauge(
            "constraint.transactions.active",
            () => new Measurement<long>(_activeTransactions, new KeyValuePair<string, object?>("store", _storeName)),
            unit: "transactions",
            description: "Number of active database transactions");
    }

    public void RecordReserved(string domain, double durationMs)
    {
        var tags = new TagList
        {
            { "store", _storeName },
            { "domain", domain }
        };

        _keysReserved.Add(1, tags);
        _reservedDuration.Record(durationMs, tags);
    }

    public void RecordRead(string domain, double durationMs)
    {
        var tags = new TagList
        {
            { "store", _storeName },
            { "domain", domain }
        };

        _keysRead.Add(1, tags);
        _readDuration.Record(durationMs, tags);
    }

    public void RecordConfirm(string domain, double durationMs)
    {
        var tags = new TagList
        {
            { "store", _storeName },
            { "domain", domain }
        };

        _keysConfirmed.Add(1, tags);
        _confirmedDuration.Record(durationMs, tags);
    }

    
    public void RecordReleased(string domain  ,double durationMs)
    {
        var tags = new TagList
        {
            { "store", _storeName },
            { "domain", domain }
        };

        _keysReleased.Add(1, tags);
        _releasedDuration.Record(durationMs, tags);
    }


    /// <summary>
    /// Increments the active connection count.
    /// Call this when opening a database connection.
    /// </summary>
    public void IncrementActiveConnections() => Interlocked.Increment(ref _activeConnections);

    /// <summary>
    /// Decrements the active connection count.
    /// Call this when closing a database connection.
    /// </summary>
    public void DecrementActiveConnections() => Interlocked.Decrement(ref _activeConnections);

    /// <summary>
    /// Increments the active transaction count.
    /// Call this when beginning a database transaction.
    /// </summary>
    public void IncrementActiveTransactions() => Interlocked.Increment(ref _activeTransactions);

    /// <summary>
    /// Decrements the active transaction count.
    /// Call this when committing or rolling back a transaction.
    /// </summary>
    public void DecrementActiveTransactions() => Interlocked.Decrement(ref _activeTransactions);

    public IDisposable CreateTimerScope(Action<double> onComplete)
    {
        return new TimerScope(onComplete);
    }

    public void Dispose()
    {
        _meter?.Dispose();
    }

    /// <summary>
    /// Internal timer scope for measuring operation duration with minimal overhead.
    /// </summary>
    private sealed class TimerScope : IDisposable
    {
        private readonly Action<double> _onComplete;
        private readonly long _startTimestamp;

        public TimerScope(Action<double> onComplete)
        {
            _onComplete = onComplete;
            _startTimestamp = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            var elapsedTicks = Stopwatch.GetTimestamp() - _startTimestamp;
            var elapsedMs = (double)elapsedTicks / Stopwatch.Frequency * 1000.0;
            _onComplete(elapsedMs);
        }
    }
}