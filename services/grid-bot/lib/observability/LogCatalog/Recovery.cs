namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>The recovery bot started. Attributes: environment, host_name, runner_mode.</summary>
    public static readonly EventId BotStart = new(1200, nameof(BotStart));
    /// <summary>The recovery bot stopped. Attributes: reason, duration_ms.</summary>
    public static readonly EventId BotStop = new(1201, nameof(BotStop));
    /// <summary>The recovery runner started. Attributes: service_name, environment.</summary>
    public static readonly EventId RunnerStartup = new(1210, nameof(RunnerStartup));
    /// <summary>Recovery configuration was invalid. Attributes: setting_name, validation_error.</summary>
    public static readonly EventId ConfigurationInvalid = new(1211, nameof(ConfigurationInvalid));
    /// <summary>The recovery metrics server changed state. Attributes: endpoint, outcome.</summary>
    public static readonly EventId MetricsServer = new(1212, nameof(MetricsServer));
    /// <summary>The recovery gRPC client was configured. Attributes: endpoint, tls_enabled, outcome.</summary>
    public static readonly EventId GrpcClientConfigured = new(1213, nameof(GrpcClientConfigured));
    /// <summary>A recovery webhook alert started. Attributes: alert_type, webhook_name.</summary>
    public static readonly EventId WebhookAlertStarted = new(1214, nameof(WebhookAlertStarted));
    /// <summary>A recovery webhook alert completed. Attributes: alert_type, webhook_name, outcome, duration_ms.</summary>
    public static readonly EventId WebhookAlertCompleted = new(1215, nameof(WebhookAlertCompleted));
    /// <summary>A recovery webhook alert failed. Attributes: alert_type, webhook_name, exception_type, duration_ms.</summary>
    public static readonly EventId WebhookAlertFailed = new(1216, nameof(WebhookAlertFailed));
    /// <summary>A Discord event was received by recovery. Attributes: event_type, shard_id.</summary>
    public static readonly EventId DiscordEventReceived = new(1220, nameof(DiscordEventReceived));
    /// <summary>A recovery command was rejected. Attributes: command, rejection_reason.</summary>
    public static readonly EventId RecoveryCommandRejected = new(1221, nameof(RecoveryCommandRejected));
    /// <summary>A recovery interaction was rejected. Attributes: interaction_type, rejection_reason.</summary>
    public static readonly EventId RecoveryInteractionRejected = new(1222, nameof(RecoveryInteractionRejected));
    /// <summary>A recovery Discord shard became ready. Attributes: shard_id, guild_count.</summary>
    public static readonly EventId RecoveryShardReady = new(1223, nameof(RecoveryShardReady));
}
