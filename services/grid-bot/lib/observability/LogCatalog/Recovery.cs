namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>Catalog event for <c>BotStart</c>.</summary>
    public static readonly EventId BotStart = new(1200, nameof(BotStart));
    /// <summary>Catalog event for <c>BotStop</c>.</summary>
    public static readonly EventId BotStop = new(1201, nameof(BotStop));
    /// <summary>Catalog event for <c>RunnerStartup</c>.</summary>
    public static readonly EventId RunnerStartup = new(1210, nameof(RunnerStartup));
    /// <summary>Catalog event for <c>ConfigurationInvalid</c>.</summary>
    public static readonly EventId ConfigurationInvalid = new(1211, nameof(ConfigurationInvalid));
    /// <summary>Catalog event for <c>MetricsServer</c>.</summary>
    public static readonly EventId MetricsServer = new(1212, nameof(MetricsServer));
    /// <summary>Catalog event for <c>GrpcClientConfigured</c>.</summary>
    public static readonly EventId GrpcClientConfigured = new(1213, nameof(GrpcClientConfigured));
    /// <summary>Catalog event for <c>WebhookAlertStarted</c>.</summary>
    public static readonly EventId WebhookAlertStarted = new(1214, nameof(WebhookAlertStarted));
    /// <summary>Catalog event for <c>WebhookAlertCompleted</c>.</summary>
    public static readonly EventId WebhookAlertCompleted = new(1215, nameof(WebhookAlertCompleted));
    /// <summary>Catalog event for <c>WebhookAlertFailed</c>.</summary>
    public static readonly EventId WebhookAlertFailed = new(1216, nameof(WebhookAlertFailed));
    /// <summary>Catalog event for <c>DiscordEventReceived</c>.</summary>
    public static readonly EventId DiscordEventReceived = new(1220, nameof(DiscordEventReceived));
    /// <summary>Catalog event for <c>RecoveryCommandRejected</c>.</summary>
    public static readonly EventId RecoveryCommandRejected = new(1221, nameof(RecoveryCommandRejected));
    /// <summary>Catalog event for <c>RecoveryInteractionRejected</c>.</summary>
    public static readonly EventId RecoveryInteractionRejected = new(1222, nameof(RecoveryInteractionRejected));
    /// <summary>Catalog event for <c>RecoveryShardReady</c>.</summary>
    public static readonly EventId RecoveryShardReady = new(1223, nameof(RecoveryShardReady));
}
