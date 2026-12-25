namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

/// <summary>
/// Stable event identifiers used by the observability pipeline.
/// </summary>
public static partial class LogEventCatalog
{
    /// <summary>Catalog event for <c>ClientSettingsRefreshRequested</c>.</summary>
    public static readonly EventId ClientSettingsRefreshRequested = new(1700, nameof(ClientSettingsRefreshRequested));
    /// <summary>Catalog event for <c>ClientSettingsRefreshStarted</c>.</summary>
    public static readonly EventId ClientSettingsRefreshStarted = new(1701, nameof(ClientSettingsRefreshStarted));
    /// <summary>Catalog event for <c>ClientSettingsRefreshCompleted</c>.</summary>
    public static readonly EventId ClientSettingsRefreshCompleted = new(1702, nameof(ClientSettingsRefreshCompleted));
    /// <summary>Catalog event for <c>ClientSettingsRefreshFailed</c>.</summary>
    public static readonly EventId ClientSettingsRefreshFailed = new(1703, nameof(ClientSettingsRefreshFailed));
    /// <summary>Catalog event for <c>ClientSettingsWriteCompleted</c>.</summary>
    public static readonly EventId ClientSettingsWriteCompleted = new(1704, nameof(ClientSettingsWriteCompleted));
    /// <summary>Catalog event for <c>ClientSettingsWriteFailed</c>.</summary>
    public static readonly EventId ClientSettingsWriteFailed = new(1705, nameof(ClientSettingsWriteFailed));
    /// <summary>Catalog event for <c>ClientSettingsValueUpdate</c>.</summary>
    public static readonly EventId ClientSettingsValueUpdate = new(1706, nameof(ClientSettingsValueUpdate));
}
