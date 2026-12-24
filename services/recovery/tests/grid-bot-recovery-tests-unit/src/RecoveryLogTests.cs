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
        Assert.Equal(RecoveryLog.BotStartEventId, entry.EventId.Id);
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
        Assert.Equal(RecoveryLog.RunnerStartupEventId, entry.EventId.Id);
        Assert.Equal("standalone", entry.Fields["mode"]);
        Assert.Equal("dev", entry.Fields["version"]);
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
