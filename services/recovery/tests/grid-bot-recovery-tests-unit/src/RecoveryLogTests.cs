namespace Grid.Bot.Recovery.Tests.Unit;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

/// <summary>
/// Tests structured recovery service logging.
/// </summary>
public sealed class RecoveryLogTests
{
    /// <summary>
    /// Verifies bot start logging preserves event and failure fields.
    /// </summary>
    [Fact]
    public void BotStart_UsesStableEventAndStructuredFields()
    {
        var logger = new CapturingLogger();

        RecoveryLog.BotStart(logger, "failed", TimeSpan.FromMilliseconds(12), new InvalidOperationException("failure"));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.BotStart.Id, entry.EventId.Id);
        Assert.Equal("BotStart", entry.EventId.Name);
        Assert.Equal("start", entry.Fields["operation"]);
        Assert.Equal("failed", entry.Fields["outcome"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    /// <summary>
    /// Verifies recovery startup logging includes mode and version.
    /// </summary>
    [Fact]
    public void RunnerStartup_UsesStructuredModeAndVersion()
    {
        var logger = new CapturingLogger();

        RecoveryLog.RunnerStartup(logger, "standalone", "dev");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.RunnerStartup.Id, entry.EventId.Id);
        Assert.Equal("standalone", entry.Fields["mode"]);
        Assert.Equal("dev", entry.Fields["version"]);
    }

    /// <summary>
    /// Verifies webhook completion logging includes safe delivery metadata.
    /// </summary>
    [Fact]
    public void WebhookAlertCompleted_UsesStructuredDeliveryFields()
    {
        var logger = new CapturingLogger();

        RecoveryLog.WebhookAlertCompleted(logger, "Bot Check Failure", 2, 204, "success");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.WebhookAlertCompleted.Id, entry.EventId.Id);
        Assert.Equal("WebhookAlertCompleted", entry.EventId.Name);
        Assert.Equal("Bot Check Failure", entry.Fields["topic"]);
        Assert.Equal(2, entry.Fields["attachment_count"]);
        Assert.Equal(204, entry.Fields["status_code"]);
        Assert.Equal("success", entry.Fields["outcome"]);
    }

    /// <summary>
    /// Verifies webhook failure logging preserves the delivery exception.
    /// </summary>
    [Fact]
    public void WebhookAlertFailed_PreservesException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("delivery failed");

        RecoveryLog.WebhookAlertFailed(logger, "Bot Check Failure", 0, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.WebhookAlertFailed.Id, entry.EventId.Id);
        Assert.Equal("Bot Check Failure", entry.Fields["topic"]);
        Assert.Equal(0, entry.Fields["attachment_count"]);
        Assert.Equal("failed", entry.Fields["outcome"]);
        Assert.Same(exception, entry.Exception);
    }

    /// <summary>
    /// Verifies Discord event logging captures source, severity, and filtering.
    /// </summary>
    [Fact]
    public void DiscordEventReceived_UsesStructuredFields()
    {
        var logger = new CapturingLogger();

        RecoveryLog.DiscordEventReceived(logger, "Warning", "Gateway", true);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.DiscordEventReceived.Id, entry.EventId.Id);
        Assert.Equal("Warning", entry.Fields["severity"]);
        Assert.Equal("Gateway", entry.Fields["source"]);
        Assert.Equal(true, entry.Fields["ignored"]);
    }

    /// <summary>
    /// Verifies rejected command logging preserves only the command identifier.
    /// </summary>
    [Fact]
    public void RecoveryCommandRejected_UsesCommandField()
    {
        var logger = new CapturingLogger();

        RecoveryLog.RecoveryCommandRejected(logger, "status");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.RecoveryCommandRejected.Id, entry.EventId.Id);
        Assert.Equal("status", entry.Fields["command"]);
        Assert.Equal("maintenance", entry.Fields["outcome"]);
    }

    /// <summary>
    /// Verifies shard readiness logging distinguishes the first ready event.
    /// </summary>
    [Fact]
    public void RecoveryShardReady_UsesShardAndFirstReadyFields()
    {
        var logger = new CapturingLogger();

        RecoveryLog.RecoveryShardReady(logger, 3, true);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.RecoveryShardReady.Id, entry.EventId.Id);
        Assert.Equal((ulong)3, entry.Fields["shard_id"]);
        Assert.Equal(true, entry.Fields["first_ready"]);
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception exception,
            Func<TState, Exception, string> formatter)
        {
            var fields = state is IEnumerable<KeyValuePair<string, object>> values
                ? values.Where(pair => pair.Key != "{OriginalFormat}").ToDictionary(pair => pair.Key, pair => pair.Value)
                : new Dictionary<string, object>();
            Entries.Add(new LogEntry(eventId, fields, exception));
        }
    }

    private sealed record LogEntry(EventId EventId, Dictionary<string, object> Fields, Exception Exception);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();
        public void Dispose() { }
    }
}
