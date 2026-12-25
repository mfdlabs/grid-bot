namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>Catalog event for <c>ScriptRejected</c>.</summary>
    public static readonly EventId ScriptRejected = new(1300, nameof(ScriptRejected));
    /// <summary>Catalog event for <c>ScriptFailed</c>.</summary>
    public static readonly EventId ScriptFailed = new(1301, nameof(ScriptFailed));
    /// <summary>Catalog event for <c>ScriptCompleted</c>.</summary>
    public static readonly EventId ScriptCompleted = new(1302, nameof(ScriptCompleted));
}
