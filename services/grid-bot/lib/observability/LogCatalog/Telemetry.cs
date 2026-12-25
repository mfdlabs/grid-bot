namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    /// <summary>An OTLP export batch was dropped. Attributes: signal, reason, count.</summary>
    public static readonly EventId TelemetryBatchDropped = new(1720, nameof(TelemetryBatchDropped));

    /// <summary>An OTLP export failed. Attributes: signal, endpoint, exception_type.</summary>
    public static readonly EventId TelemetryExportFailed = new(1721, nameof(TelemetryExportFailed));

    /// <summary>A local telemetry fallback was activated. Attributes: signal, path, reason.</summary>
    public static readonly EventId TelemetryFallbackActivated = new(1722, nameof(TelemetryFallbackActivated));
}
