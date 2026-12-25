namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    /// <summary>Vault loading began. Attributes: mount, secret_count.</summary>
    public static readonly EventId VaultLoadStarted = new(1500, nameof(VaultLoadStarted));

    /// <summary>Vault loading completed. Attributes: mount, outcome, duration_ms.</summary>
    public static readonly EventId VaultLoadCompleted = new(1501, nameof(VaultLoadCompleted));

    /// <summary>A Vault refresh failed. Attributes: mount, path, exception_type.</summary>
    public static readonly EventId VaultRefreshFailed = new(1502, nameof(VaultRefreshFailed));
}
