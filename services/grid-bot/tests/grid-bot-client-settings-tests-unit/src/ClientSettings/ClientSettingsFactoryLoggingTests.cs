namespace Grid.Bot.ClientSettings.Tests.Unit.ClientSettings;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.ClientSettings;

/// <summary>
/// Tests structured client-settings lifecycle logging.
/// </summary>
public sealed class ClientSettingsFactoryLoggingTests
{
    /// <summary>
    /// Verifies refresh completion logs counts and duration without setting values.
    /// </summary>
    [Fact]
    public void LogRefreshCompleted_UsesSafeFields()
    {
        var logger = new CapturingLogger();

        ClientSettingsFactory.LogRefreshCompleted(logger, 3, TimeSpan.FromMilliseconds(12), "success");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ClientSettingsRefreshCompleted.Id, entry.EventId.Id);
        Assert.Equal(3, entry.Fields["application_count"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
        Assert.Equal("success", entry.Fields["outcome"]);
    }

    /// <summary>
    /// Verifies client-settings write failures preserve exceptions.
    /// </summary>
    [Fact]
    public void LogWriteFailed_PreservesException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("write failed");

        ClientSettingsFactory.LogWriteFailed(logger, "Example", 2, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ClientSettingsWriteFailed.Id, entry.EventId.Id);
        Assert.Equal("Example", entry.Fields["application"]);
        Assert.Equal(2, entry.Fields["setting_count"]);
        Assert.Same(exception, entry.Exception);
    }

    private sealed class CapturingLogger : ILogger<ClientSettingsFactory>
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
