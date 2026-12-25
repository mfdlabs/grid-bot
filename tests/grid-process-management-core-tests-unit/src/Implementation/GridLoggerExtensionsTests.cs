namespace Grid.ProcessManagement.Core.Tests.Unit.Implementation;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

public sealed class GridLoggerExtensionsTests
{
    /// <summary>
    /// Verifies M.E.L. preserves named template fields.
    /// </summary>
    [Fact]
    public void InformationPreservesStructuredState()
    {
        var logger = new CapturingLogger();

        logger.Information("Grid server started; port={port}, outcome={outcome}", 45000, "ready");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("port", entry.Fields.Keys);
        Assert.Contains("outcome", entry.Fields.Keys);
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

            Entries.Add(new LogEntry(logLevel, fields));
        }
    }

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object> Fields);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();
        public void Dispose() { }
    }
}
