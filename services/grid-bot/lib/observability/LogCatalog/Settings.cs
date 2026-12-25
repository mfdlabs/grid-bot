namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>A settings write started. Attributes: section, path, value_count, vault_enabled.</summary>
    public static readonly EventId SettingsWriteStarted = new(1660, nameof(SettingsWriteStarted));
    /// <summary>A settings write completed. Attributes: section, value_count, outcome.</summary>
    public static readonly EventId SettingsWriteCompleted = new(1661, nameof(SettingsWriteCompleted));
    /// <summary>A settings write failed. Attributes: section, value_count, exception_type.</summary>
    public static readonly EventId SettingsWriteFailed = new(1662, nameof(SettingsWriteFailed));
}
