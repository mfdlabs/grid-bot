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
        Assert.Equal(OnCommandExecuted.CommandExecutedEventId, entry.EventId.Id);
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
        Assert.Equal(OnInteractionExecuted.InteractionExecutedEventId, entry.EventId.Id);
        Assert.Equal("InteractionExecuted", entry.EventId.Name);
        Assert.Equal("ban", entry.Fields["command_name"]);
        Assert.Equal("interaction", entry.Fields["command_type"]);
        Assert.Equal("BadArgs", entry.Fields["result"]);
        Assert.Equal("user_error", entry.Fields["outcome"]);
        Assert.Equal((ulong)44, entry.Fields["discord_user_id"]);
        Assert.Equal((ulong)55, entry.Fields["discord_channel_id"]);
        Assert.Null(entry.Fields["discord_guild_id"]);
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

            Entries.Add(new LogEntry(logLevel, eventId, fields));
        }
    }

    private sealed record LogEntry(
        LogLevel Level,
        EventId EventId,
        Dictionary<string, object> Fields);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
