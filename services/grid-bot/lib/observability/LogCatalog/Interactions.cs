namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>Catalog event for <c>InteractionRejected</c>.</summary>
    public static readonly EventId InteractionRejected = new(1105, nameof(InteractionRejected));
    /// <summary>Catalog event for <c>InteractionStarted</c>.</summary>
    public static readonly EventId InteractionStarted = new(1106, nameof(InteractionStarted));
    /// <summary>Catalog event for <c>InteractionTimedOut</c>.</summary>
    public static readonly EventId InteractionTimedOut = new(1107, nameof(InteractionTimedOut));
    /// <summary>Catalog event for <c>InteractionFailed</c>.</summary>
    public static readonly EventId InteractionFailed = new(1108, nameof(InteractionFailed));
    /// <summary>Catalog event for <c>InteractionCompleted</c>.</summary>
    public static readonly EventId InteractionCompleted = new(1109, nameof(InteractionCompleted));
    /// <summary>Catalog event for <c>InteractionExecuted</c>.</summary>
    public static readonly EventId InteractionExecuted = new(1101, nameof(InteractionExecuted));
}
