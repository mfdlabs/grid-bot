namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

/// <summary>
/// Stable event identifiers used by the observability pipeline.
/// </summary>
public static partial class LogEventCatalog
{
    /// <summary>A client-settings refresh was requested. Attributes: from_vault, application_count.</summary>
    public static readonly EventId ClientSettingsRefreshRequested = new(1700, nameof(ClientSettingsRefreshRequested));
    /// <summary>A client-settings refresh started. Attributes: from_vault.</summary>
    public static readonly EventId ClientSettingsRefreshStarted = new(1701, nameof(ClientSettingsRefreshStarted));
    /// <summary>A client-settings refresh completed. Attributes: setting_count, duration_ms, outcome.</summary>
    public static readonly EventId ClientSettingsRefreshCompleted = new(1702, nameof(ClientSettingsRefreshCompleted));
    /// <summary>A client-settings refresh failed. Attributes: duration_ms, exception_type.</summary>
    public static readonly EventId ClientSettingsRefreshFailed = new(1703, nameof(ClientSettingsRefreshFailed));
    /// <summary>A client-settings write completed. Attributes: application, setting_count.</summary>
    public static readonly EventId ClientSettingsWriteCompleted = new(1704, nameof(ClientSettingsWriteCompleted));
    /// <summary>A client-settings write failed. Attributes: application, setting_count, exception_type.</summary>
    public static readonly EventId ClientSettingsWriteFailed = new(1705, nameof(ClientSettingsWriteFailed));
    /// <summary>A client setting value changed. Attributes: application, setting, setting_type, source.</summary>
    public static readonly EventId ClientSettingsValueUpdate = new(1706, nameof(ClientSettingsValueUpdate));
}
