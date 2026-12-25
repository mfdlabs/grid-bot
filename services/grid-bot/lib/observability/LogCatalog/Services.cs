namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    /// <summary>Service startup began. Attributes: service, version.</summary>
    public static readonly EventId ServiceStarting = new(1190, nameof(ServiceStarting));

    /// <summary>Service startup completed. Attributes: service, duration_ms.</summary>
    public static readonly EventId ServiceStarted = new(1191, nameof(ServiceStarted));

    /// <summary>Service shutdown began. Attributes: service, reason.</summary>
    public static readonly EventId ServiceStopping = new(1192, nameof(ServiceStopping));

    /// <summary>Configuration reload completed. Attributes: section, changed_keys.</summary>
    public static readonly EventId ConfigurationReloaded = new(1193, nameof(ConfigurationReloaded));
}
