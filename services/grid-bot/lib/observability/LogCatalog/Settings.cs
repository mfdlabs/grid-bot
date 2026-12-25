namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>Catalog event for <c>SettingsWriteStarted</c>.</summary>
    public static readonly EventId SettingsWriteStarted = new(1600, nameof(SettingsWriteStarted));
    /// <summary>Catalog event for <c>SettingsWriteCompleted</c>.</summary>
    public static readonly EventId SettingsWriteCompleted = new(1601, nameof(SettingsWriteCompleted));
    /// <summary>Catalog event for <c>SettingsWriteFailed</c>.</summary>
    public static readonly EventId SettingsWriteFailed = new(1602, nameof(SettingsWriteFailed));
}
