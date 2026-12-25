namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>A script was rejected. Attributes: source, context_type, rejection_reason, duration_ms, script_hash.</summary>
    public static readonly EventId ScriptRejected = new(1320, nameof(ScriptRejected));
    /// <summary>A script execution failed. Attributes: source, context_type, outcome, exception_type, duration_ms, script_hash.</summary>
    public static readonly EventId ScriptFailed = new(1321, nameof(ScriptFailed));
    /// <summary>A script execution completed. Attributes: source, context_type, outcome, duration_ms, script_hash.</summary>
    public static readonly EventId ScriptCompleted = new(1322, nameof(ScriptCompleted));
}
