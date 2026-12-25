namespace Grid.Bot.Commands.Tests.Unit.Implementation;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.Commands;

/// <summary>
/// Tests structured job lifecycle logging.
/// </summary>
public sealed class JobManagerLoggingTests
{
    /// <summary>
    /// Verifies that job acquisition logs its lifecycle fields.
    /// </summary>
    [Fact]
    public void LogAcquire_LogsStructuredFields()
    {
        var logger = new CapturingLogger();

        JobManager.LogAcquire(
            logger,
            "job-123",
            "rejected",
            "NoReadyInstance",
            waitForReadyInstance: true,
            addToActiveJobs: false,
            TimeSpan.FromMilliseconds(12));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.GridJobAcquired.Id, entry.EventId.Id);
        Assert.Equal("GridJobAcquired", entry.EventId.Name);
        Assert.Equal("job-123", entry.Fields["grid_job_id"]);
        Assert.Equal("rejected", entry.Fields["outcome"]);
        Assert.Equal("NoReadyInstance", entry.Fields["rejection_reason"]);
        Assert.Equal(true, entry.Fields["wait_for_ready_instance"]);
        Assert.Equal(false, entry.Fields["add_to_active_jobs"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
    }

    /// <summary>
    /// Verifies that job close logging preserves exceptions.
    /// </summary>
    [Fact]
    public void LogClose_LogsException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("failed");

        JobManager.LogClose(logger, "job-123", "exception", true, TimeSpan.FromMilliseconds(8), exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.GridJobClosed.Id, entry.EventId.Id);
        Assert.Equal("exception", entry.Fields["outcome"]);
        Assert.Equal(true, entry.Fields["remove_from_active_jobs"]);
        Assert.Equal(8L, entry.Fields["duration_ms"]);
        Assert.Same(exception, entry.Exception);
    }

    private sealed class CapturingLogger : ILogger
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
