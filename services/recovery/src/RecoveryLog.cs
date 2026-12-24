namespace Grid.Bot;

using System;

using Microsoft.Extensions.Logging;

internal static class RecoveryLog
{
    internal const int BotStartEventId = 1200;
    internal const int BotStopEventId = 1201;
    internal const int RunnerStartupEventId = 1210;
    internal const int ConfigurationInvalidEventId = 1211;
    internal const int MetricsServerEventId = 1212;
    internal const int GrpcClientEventId = 1213;
    internal const int WebhookAlertStartedEventId = 1214;
    internal const int WebhookAlertCompletedEventId = 1215;
    internal const int WebhookAlertFailedEventId = 1216;
    internal const int DiscordEventReceivedEventId = 1220;
    internal const int RecoveryCommandRejectedEventId = 1221;
    internal const int RecoveryInteractionRejectedEventId = 1222;
    internal const int RecoveryShardReadyEventId = 1223;

    internal static void BotStart(ILogger logger, string outcome, TimeSpan duration, Exception exception = null)
        => logger.Log(
            exception is null ? LogLevel.Information : LogLevel.Error,
            new EventId(BotStartEventId, "BotStart"),
            exception,
            "Bot start {operation} {outcome} {duration_ms}",
            "start",
            outcome,
            (long)duration.TotalMilliseconds);

    internal static void BotStop(ILogger logger, string outcome, TimeSpan duration, Exception exception = null)
        => logger.Log(
            exception is null ? LogLevel.Information : LogLevel.Error,
            new EventId(BotStopEventId, "BotStop"),
            exception,
            "Bot stop {operation} {outcome} {duration_ms}",
            "stop",
            outcome,
            (long)duration.TotalMilliseconds);

    internal static void RunnerStartup(ILogger logger, string mode, string version)
        => logger.Log(
            LogLevel.Information,
            new EventId(RunnerStartupEventId, "RunnerStartup"),
            "Recovery runner starting {mode} {version}",
            mode,
            version);

    internal static void ConfigurationInvalid(ILogger logger, string failure, Exception exception = null)
        => logger.Log(
            LogLevel.Error,
            new EventId(ConfigurationInvalidEventId, "ConfigurationInvalid"),
            exception,
            "Recovery configuration invalid {failure}",
            failure);

    internal static void MetricsServerFailed(ILogger logger, int port, Exception exception)
        => logger.Log(
            LogLevel.Warning,
            new EventId(MetricsServerEventId, "MetricsServer"),
            exception,
            "Metrics server failed to start {port} {outcome}",
            port,
            "failed");

    internal static void GrpcClientConfigured(ILogger logger, string endpoint, bool tls, string mode)
        => logger.Log(
            LogLevel.Information,
            new EventId(GrpcClientEventId, "GrpcClientConfigured"),
            "gRPC client configured {endpoint} {tls_enabled} {mode}",
            endpoint,
            tls,
            mode);

    internal static void WebhookAlertStarted(ILogger logger, string topic, int attachmentCount)
        => logger.Log(
            LogLevel.Information,
            new EventId(WebhookAlertStartedEventId, "WebhookAlertStarted"),
            "Webhook alert started {topic} {attachment_count} {outcome}",
            topic,
            attachmentCount,
            "started");

    internal static void WebhookAlertCompleted(ILogger logger, string topic, int attachmentCount, int statusCode, string outcome)
        => logger.Log(
            outcome == "success" ? LogLevel.Information : LogLevel.Warning,
            new EventId(WebhookAlertCompletedEventId, "WebhookAlertCompleted"),
            "Webhook alert completed {topic} {attachment_count} {status_code} {outcome}",
            topic,
            attachmentCount,
            statusCode,
            outcome);

    internal static void WebhookAlertFailed(ILogger logger, string topic, int attachmentCount, Exception exception)
        => logger.Log(
            LogLevel.Error,
            new EventId(WebhookAlertFailedEventId, "WebhookAlertFailed"),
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
            new EventId(DiscordEventReceivedEventId, "DiscordEventReceived"),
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
            new EventId(RecoveryCommandRejectedEventId, "RecoveryCommandRejected"),
            "Recovery command rejected {command} {outcome}",
            command,
            "maintenance");

    internal static void RecoveryInteractionRejected(ILogger logger, string interactionType)
        => logger.Log(
            LogLevel.Information,
            new EventId(RecoveryInteractionRejectedEventId, "RecoveryInteractionRejected"),
            "Recovery interaction rejected {interaction_type} {outcome}",
            interactionType,
            "maintenance");

    internal static void RecoveryShardReady(ILogger logger, ulong shardId, bool firstReady)
        => logger.Log(
            LogLevel.Information,
            new EventId(RecoveryShardReadyEventId, "RecoveryShardReady"),
            "Recovery shard ready {shard_id} {first_ready}",
            shardId,
            firstReady);
}
