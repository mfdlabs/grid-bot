namespace Grid.Bot;

using System;

using Microsoft.Extensions.Logging;

using Grid.Bot.Observability;

internal static class RecoveryLog
{
    internal static void BotStart(ILogger logger, string outcome, TimeSpan duration, Exception exception = null)
        => logger.Log(
            exception is null ? LogLevel.Information : LogLevel.Error,
            LogEventCatalog.BotStart,
            exception,
            "Bot start {operation} {outcome} {duration_ms}",
            "start",
            outcome,
            (long)duration.TotalMilliseconds);

    internal static void BotStop(ILogger logger, string outcome, TimeSpan duration, Exception exception = null)
        => logger.Log(
            exception is null ? LogLevel.Information : LogLevel.Error,
            LogEventCatalog.BotStop,
            exception,
            "Bot stop {operation} {outcome} {duration_ms}",
            "stop",
            outcome,
            (long)duration.TotalMilliseconds);

    internal static void RunnerStartup(ILogger logger, string mode, string version)
        => logger.Log(
            LogLevel.Information,
            LogEventCatalog.RunnerStartup,
            "Recovery runner starting {mode} {version}",
            mode,
            version);

    internal static void ConfigurationInvalid(ILogger logger, string failure, Exception exception = null)
        => logger.Log(
            LogLevel.Error,
            LogEventCatalog.ConfigurationInvalid,
            exception,
            "Recovery configuration invalid {failure}",
            failure);

    internal static void MetricsServerFailed(ILogger logger, int port, Exception exception)
        => logger.Log(
            LogLevel.Warning,
            LogEventCatalog.MetricsServer,
            exception,
            "Metrics server failed to start {port} {outcome}",
            port,
            "failed");

    internal static void GrpcClientConfigured(ILogger logger, string endpoint, bool tls, string mode)
        => logger.Log(
            LogLevel.Information,
            LogEventCatalog.GrpcClientConfigured,
            "gRPC client configured {endpoint} {tls_enabled} {mode}",
            endpoint,
            tls,
            mode);

    internal static void WebhookAlertStarted(ILogger logger, string topic, int attachmentCount)
        => logger.Log(
            LogLevel.Information,
            LogEventCatalog.WebhookAlertStarted,
            "Webhook alert started {topic} {attachment_count} {outcome}",
            topic,
            attachmentCount,
            "started");

    internal static void WebhookAlertCompleted(ILogger logger, string topic, int attachmentCount, int statusCode, string outcome)
        => logger.Log(
            outcome == "success" ? LogLevel.Information : LogLevel.Warning,
            LogEventCatalog.WebhookAlertCompleted,
            "Webhook alert completed {topic} {attachment_count} {status_code} {outcome}",
            topic,
            attachmentCount,
            statusCode,
            outcome);

    internal static void WebhookAlertFailed(ILogger logger, string topic, int attachmentCount, Exception exception)
        => logger.Log(
            LogLevel.Error,
            LogEventCatalog.WebhookAlertFailed,
            exception,
            "Webhook alert failed {topic} {attachment_count} {outcome}",
            topic,
            attachmentCount,
            "failed");

    internal static void DiscordEventReceived(
        ILogger logger,
        string severity,
        string source,
        bool ignored,
        Exception exception = null)
        => logger.Log(
            exception is null ? GetDiscordLogLevel(severity) : LogLevel.Error,
            LogEventCatalog.DiscordEventReceived,
            exception,
            "Discord event received {severity} {source} {ignored}",
            severity,
            source,
            ignored);

    private static LogLevel GetDiscordLogLevel(string severity)
        => severity switch
        {
            "Warning" => LogLevel.Warning,
            "Error" or "Critical" => LogLevel.Error,
            "Debug" or "Verbose" => LogLevel.Debug,
            _ => LogLevel.Information
        };

    internal static void RecoveryCommandRejected(ILogger logger, string command)
        => logger.Log(
            LogLevel.Warning,
            LogEventCatalog.RecoveryCommandRejected,
            "Recovery command rejected {command} {outcome}",
            command,
            "maintenance");

    internal static void RecoveryInteractionRejected(ILogger logger, string interactionType)
        => logger.Log(
            LogLevel.Information,
            LogEventCatalog.RecoveryInteractionRejected,
            "Recovery interaction rejected {interaction_type} {outcome}",
            interactionType,
            "maintenance");

    internal static void RecoveryShardReady(ILogger logger, ulong shardId, bool firstReady)
        => logger.Log(
            LogLevel.Information,
            LogEventCatalog.RecoveryShardReady,
            "Recovery shard ready {shard_id} {first_ready}",
            shardId,
            firstReady);
}
