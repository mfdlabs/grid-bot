namespace Grid.Bot.Events.Tests.Unit.Events;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.Events;

/// <summary>
/// Tests structured command and interaction completion logging.
/// </summary>
public sealed class CommandExecutionLoggingTests
{
    /// <summary>
    /// Verifies that rejected text commands include the rejection reason and duration.
    /// </summary>
    [Fact]
    public void OnMessage_LogsStructuredRejection()
    {
        var logger = new CapturingLogger<Grid.Bot.Events.OnMessage>();

        Grid.Bot.Events.OnMessage.LogRejected(logger, "status", "maintenance", 11, 22, "33", 4);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.MessageCommandRejected.Id, entry.EventId.Id);
        Assert.Equal("MessageCommandRejected", entry.EventId.Name);
        Assert.Equal("status", entry.Fields["command_name"]);
        Assert.Equal("rejected", entry.Fields["outcome"]);
        Assert.Equal("maintenance", entry.Fields["rejection_reason"]);
        Assert.Equal(4L, entry.Fields["duration_ms"]);
        Assert.Equal("33", entry.Fields["discord_guild_id"]);
    }

    /// <summary>
    /// Verifies that failed text commands retain the exception and lifecycle fields.
    /// </summary>
    [Fact]
    public void OnMessage_LogsStructuredFailure()
    {
        var logger = new CapturingLogger<Grid.Bot.Events.OnMessage>();
        var exception = new InvalidOperationException("failed");

        Grid.Bot.Events.OnMessage.LogFailure(logger, "status", "exception", 11, 22, "DM", 8, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.MessageCommandFailed.Id, entry.EventId.Id);
        Assert.Equal("exception", entry.Fields["outcome"]);
        Assert.Equal(8L, entry.Fields["duration_ms"]);
        Assert.Same(exception, entry.Exception);
    }

    /// <summary>
    /// Verifies that completed text commands include identifiers and duration.
    /// </summary>
    [Fact]
    public void OnMessage_LogsStructuredCompletion()
    {
        var logger = new CapturingLogger<Grid.Bot.Events.OnMessage>();

        Grid.Bot.Events.OnMessage.LogCompletion(logger, "status", "success", 11, 22, "33", 12);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.MessageCommandCompleted.Id, entry.EventId.Id);
        Assert.Equal("success", entry.Fields["outcome"]);
        Assert.Equal((ulong)11, entry.Fields["discord_user_id"]);
        Assert.Equal((ulong)22, entry.Fields["discord_channel_id"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
    }

    /// <summary>
    /// Verifies that text command completion fields are logged.
    /// </summary>
    [Fact]
    public void OnCommandExecuted_LogsStructuredCompletion()
    {
        var logger = new CapturingLogger<OnCommandExecuted>();

        OnCommandExecuted.LogCompletion(
            logger,
            LogLevel.Information,
            "status",
            "success",
            "success",
            11,
            22,
            33);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.CommandExecuted.Id, entry.EventId.Id);
        Assert.Equal("CommandExecuted", entry.EventId.Name);
        Assert.Equal("status", entry.Fields["command_name"]);
        Assert.Equal("text", entry.Fields["command_type"]);
        Assert.Equal("success", entry.Fields["result"]);
        Assert.Equal("success", entry.Fields["outcome"]);
        Assert.Equal((ulong)11, entry.Fields["discord_user_id"]);
        Assert.Equal((ulong)22, entry.Fields["discord_channel_id"]);
        Assert.Equal((ulong)33, entry.Fields["discord_guild_id"]);
    }

    /// <summary>
    /// Verifies that interaction failure fields and identifiers are logged.
    /// </summary>
    [Fact]
    public void OnInteractionExecuted_LogsFailureOutcomeAndIdentifiers()
    {
        var logger = new CapturingLogger<OnInteractionExecuted>();

        OnInteractionExecuted.LogCompletion(
            logger,
            LogLevel.Warning,
            "ban",
            "BadArgs",
            "user_error",
            44,
            55,
            null);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.InteractionExecuted.Id, entry.EventId.Id);
        Assert.Equal("InteractionExecuted", entry.EventId.Name);
        Assert.Equal("ban", entry.Fields["command_name"]);
        Assert.Equal("interaction", entry.Fields["command_type"]);
        Assert.Equal("BadArgs", entry.Fields["result"]);
        Assert.Equal("user_error", entry.Fields["outcome"]);
        Assert.Equal((ulong)44, entry.Fields["discord_user_id"]);
        Assert.Equal((ulong)55, entry.Fields["discord_channel_id"]);
        Assert.Null(entry.Fields["discord_guild_id"]);
    }

    /// <summary>
    /// Verifies that interaction lifecycle rejection fields are structured.
    /// </summary>
    [Fact]
    public void OnInteraction_LogsStructuredRejection()
    {
        var logger = new CapturingLogger<OnInteraction>();

        OnInteraction.LogRejected(logger, "ban", "ApplicationCommand", "blacklisted", 11, 22, 33, 4);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.InteractionRejected.Id, entry.EventId.Id);
        Assert.Equal("InteractionRejected", entry.EventId.Name);
        Assert.Equal("ban", entry.Fields["command_name"]);
        Assert.Equal("ApplicationCommand", entry.Fields["interaction_type"]);
        Assert.Equal("rejected", entry.Fields["outcome"]);
        Assert.Equal("blacklisted", entry.Fields["rejection_reason"]);
        Assert.Equal(4L, entry.Fields["duration_ms"]);
    }

    /// <summary>
    /// Verifies that interaction starts include the lifecycle fields.
    /// </summary>
    [Fact]
    public void OnInteraction_LogsStructuredStart()
    {
        var logger = new CapturingLogger<OnInteraction>();

        OnInteraction.LogStarted(logger, "ban", "ApplicationCommand", 11, 22, null, 2);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.InteractionStarted.Id, entry.EventId.Id);
        Assert.Equal("started", entry.Fields["outcome"]);
        Assert.Equal(2L, entry.Fields["duration_ms"]);
        Assert.Null(entry.Fields["discord_guild_id"]);
    }

    /// <summary>
    /// Verifies that interaction failures preserve the exception and lifecycle fields.
    /// </summary>
    [Fact]
    public void OnInteraction_LogsStructuredFailure()
    {
        var logger = new CapturingLogger<OnInteraction>();
        var exception = new InvalidOperationException("failed");

        OnInteraction.LogFailure(logger, "ban", "ApplicationCommand", "exception", 11, 22, null, 8, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.InteractionFailed.Id, entry.EventId.Id);
        Assert.Equal("exception", entry.Fields["outcome"]);
        Assert.Equal(8L, entry.Fields["duration_ms"]);
        Assert.Same(exception, entry.Exception);
    }

    /// <summary>
    /// Verifies that interaction completion fields include identifiers and duration.
    /// </summary>
    [Fact]
    public void OnInteraction_LogsStructuredCompletion()
    {
        var logger = new CapturingLogger<OnInteraction>();

        OnInteraction.LogCompletion(logger, "ban", "ApplicationCommand", "success", 11, 22, 33, 12);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.InteractionCompleted.Id, entry.EventId.Id);
        Assert.Equal("success", entry.Fields["outcome"]);
        Assert.Equal((ulong)11, entry.Fields["discord_user_id"]);
        Assert.Equal((ulong)22, entry.Fields["discord_channel_id"]);
        Assert.Equal((ulong)33, entry.Fields["discord_guild_id"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception exception,
            Func<TState, Exception, string> formatter)
        {
            var fields = state is IEnumerable<KeyValuePair<string, object>> values
                ? values
                    .Where(pair => pair.Key != "{OriginalFormat}")
                    .ToDictionary(pair => pair.Key, pair => pair.Value)
                : new Dictionary<string, object>();

            Entries.Add(new LogEntry(logLevel, eventId, fields, exception));
        }
    }

    private sealed record LogEntry(
        LogLevel Level,
        EventId EventId,
        Dictionary<string, object> Fields,
        Exception Exception);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
