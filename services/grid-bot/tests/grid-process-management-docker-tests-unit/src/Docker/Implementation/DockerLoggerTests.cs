namespace Grid.ProcessManagement.Docker.Tests.Unit.Docker.Implementation;

using System;
using System.Collections.Generic;
using System.Linq;

using global::Docker.DotNet.Models;

using Microsoft.Extensions.Logging;

using Xunit;

public sealed class DockerLoggerTests
{
    /// <summary>
    /// Verifies Docker progress logs contain safe metadata without progress content.
    /// </summary>
    [Fact]
    public void ReportLogsSafeStructuredProgressMetadata()
    {
        var logger = new CapturingLogger();
        var dockerLogger = new DockerLogger(logger);

        dockerLogger.Report(new JSONMessage
        {
            Status = "Downloading",
            ProgressMessage = "secret content that must not be logged"
        });

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Contains("status", entry.Fields.Keys);
        Assert.Contains("progress_message_length", entry.Fields.Keys);
        Assert.DoesNotContain("secret content that must not be logged", entry.Message);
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

            Entries.Add(new LogEntry(logLevel, fields, formatter(state, exception)));
        }
    }

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object> Fields, string Message);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();
        public void Dispose() { }
    }
}
