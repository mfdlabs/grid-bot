namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>
    /// Emitted when OTLP log export is enabled.
    /// Attributes: endpoint, protocol, minimum_level, session_id.
    /// </summary>
    public static readonly EventId LogExportEnabled = new(1003, nameof(LogExportEnabled));

    /// <summary>
    /// Emitted when OTLP log export is disabled.
    /// </summary>
    public static readonly EventId LogExportDisabled = new(1004, nameof(LogExportDisabled));
}
