namespace Grid.Bot.Settings.Tests.Unit.Vault;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot;

/// <summary>
/// Tests structured Vault settings write logging.
/// </summary>
public sealed class SettingsWriterLoggingTests
{
    /// <summary>
    /// Verifies settings write start logs safe operation metadata.
    /// </summary>
    [Fact]
    public void LogWriteStarted_UsesSafeFields()
    {
        var logger = new CapturingLogger();

        SettingsWriter.LogWriteStarted(logger, "Maintenance", "maintenance", 2, true);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.SettingsWriteStarted.Id, entry.EventId.Id);
        Assert.Equal("SettingsWriteStarted", entry.EventId.Name);
        Assert.Equal("Maintenance", entry.Fields["section"]);
        Assert.Equal("maintenance", entry.Fields["path"]);
        Assert.Equal(2, entry.Fields["value_count"]);
        Assert.Equal(true, entry.Fields["vault_enabled"]);
    }

    /// <summary>
    /// Verifies settings write failures preserve the exception without logging values.
    /// </summary>
    [Fact]
    public void LogWriteFailed_PreservesException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("Vault unavailable");

        SettingsWriter.LogWriteFailed(logger, "Maintenance", 1, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.SettingsWriteFailed.Id, entry.EventId.Id);
        Assert.Equal("Maintenance", entry.Fields["section"]);
        Assert.Equal(1, entry.Fields["value_count"]);
        Assert.DoesNotContain("value", entry.Fields.Keys);
        Assert.Same(exception, entry.Exception);
    }

    private sealed class CapturingLogger : ILogger<SettingsWriter>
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
