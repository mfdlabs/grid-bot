namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>An interaction was rejected. Attributes: command, interaction_type, rejection_reason, duration_ms.</summary>
    public static readonly EventId InteractionRejected = new(1105, nameof(InteractionRejected));
    /// <summary>An interaction started. Attributes: command, interaction_type, duration_ms.</summary>
    public static readonly EventId InteractionStarted = new(1106, nameof(InteractionStarted));
    /// <summary>An interaction timed out. Attributes: command, interaction_type, timeout_ms, duration_ms.</summary>
    public static readonly EventId InteractionTimedOut = new(1107, nameof(InteractionTimedOut));
    /// <summary>An interaction failed. Attributes: command, interaction_type, outcome, exception_type, duration_ms.</summary>
    public static readonly EventId InteractionFailed = new(1108, nameof(InteractionFailed));
    /// <summary>An interaction completed. Attributes: command, interaction_type, outcome, duration_ms.</summary>
    public static readonly EventId InteractionCompleted = new(1109, nameof(InteractionCompleted));
    /// <summary>An interaction executed. Attributes: command, outcome, duration_ms.</summary>
    public static readonly EventId InteractionExecuted = new(1101, nameof(InteractionExecuted));
}
