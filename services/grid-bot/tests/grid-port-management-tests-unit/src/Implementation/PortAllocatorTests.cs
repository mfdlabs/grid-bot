namespace Grid.PortManagement.Tests.Unit.Implementation;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

public sealed class PortAllocatorTests
{
    /// <summary>
    /// Verifies construction requires an M.E.L. logger.
    /// </summary>
    [Fact]
    public void ConstructorRejectsNullLogger()
    {
        Assert.Throws<ArgumentNullException>(() => new PortAllocator(null));
    }

    /// <summary>
    /// Verifies allocation returns a valid port and emits structured fields.
    /// </summary>
    [Fact]
    public void FindNextAvailablePortReturnsPortInConfiguredRangeAndLogsStructuredOutcome()
    {
        var logger = new CapturingLogger<PortAllocator>();
        var allocator = new PortAllocator(logger);

        var port = allocator.FindNextAvailablePort();

        Assert.InRange(port, 45000, 46999);
        var log = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Information);
        Assert.Contains("port", log.Fields.Keys);
        Assert.Contains("attempts", log.Fields.Keys);
        Assert.Contains("duration_ms", log.Fields.Keys);
        Assert.Contains("outcome", log.Fields.Keys);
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

            Entries.Add(new LogEntry(logLevel, fields));
        }
    }

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object> Fields);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
