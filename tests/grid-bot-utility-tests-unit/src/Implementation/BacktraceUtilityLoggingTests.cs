namespace Grid.Bot.Utility.Tests.Unit.Implementation;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.Utility;

/// <summary>
/// Tests structured Backtrace diagnostics.
/// </summary>
public sealed class BacktraceUtilityLoggingTests
{
    /// <summary>
    /// Verifies that an exception upload includes its operation and outcome.
    /// </summary>
    [Fact]
    public void LogExceptionUpload_LogsStructuredFields()
    {
        var logger = new CapturingLogger();

        BacktraceUtility.LogExceptionUpload(logger, "success");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ExceptionUpload.Id, entry.EventId.Id);
        Assert.Equal("ExceptionUpload", entry.EventId.Name);
        Assert.Equal("exception_upload", entry.Fields["operation"]);
        Assert.Equal(0, entry.Fields["file_count"]);
        Assert.Equal(false, entry.Fields["delete"]);
        Assert.Equal("success", entry.Fields["outcome"]);
        Assert.Null(entry.Exception);
    }

    /// <summary>
    /// Verifies that failed log-file uploads preserve the exception.
    /// </summary>
    [Fact]
    public void LogLogFileUpload_FailureLogsExceptionAndFields()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("upload failed");

        BacktraceUtility.LogLogFileUpload(logger, 3, true, "failure", exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.LogFileUpload.Id, entry.EventId.Id);
        Assert.Equal("log_file_upload", entry.Fields["operation"]);
        Assert.Equal(3, entry.Fields["file_count"]);
        Assert.Equal(true, entry.Fields["delete"]);
        Assert.Equal("failure", entry.Fields["outcome"]);
        Assert.Same(exception, entry.Exception);
    }

    /// <summary>
    /// Verifies that log-file deletion diagnostics include the delete flag.
    /// </summary>
    [Fact]
    public void LogLogFileDelete_LogsStructuredFields()
    {
        var logger = new CapturingLogger();

        BacktraceUtility.LogLogFileDelete(logger, 1, true, "success");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.LogFileDelete.Id, entry.EventId.Id);
        Assert.Equal("LogFileDelete", entry.EventId.Name);
        Assert.Equal("log_file_delete", entry.Fields["operation"]);
        Assert.Equal(1, entry.Fields["file_count"]);
        Assert.Equal(true, entry.Fields["delete"]);
        Assert.Equal("success", entry.Fields["outcome"]);
    }

    private sealed class CapturingLogger : ILogger<BacktraceUtility>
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
