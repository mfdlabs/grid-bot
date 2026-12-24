namespace Grid.Bot.Grpc.Tests.Unit.Implementation;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.Grpc;

/// <summary>
/// Tests structured gRPC request logging.
/// </summary>
public sealed class GridBotGrpcServerLoggingTests
{
    /// <summary>
    /// Verifies request start logs include method and peer fields.
    /// </summary>
    [Fact]
    public void LogRequestStarted_LogsStructuredFields()
    {
        var logger = new CapturingLogger();

        GridBotGrpcServer.LogRequestStarted(logger, GridBotGrpcServer.CheckHealthStartedEventId, "CheckHealth", "ipv4:127.0.0.1:5000");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(GridBotGrpcServer.CheckHealthStartedEventId, entry.EventId.Id);
        Assert.Equal("CheckHealthStarted", entry.EventId.Name);
        Assert.Equal("CheckHealth", entry.Fields["grpc_method"]);
        Assert.Equal("ipv4:127.0.0.1:5000", entry.Fields["peer"]);
        Assert.Equal("started", entry.Fields["outcome"]);
    }

    /// <summary>
    /// Verifies request failure logs preserve the exception and structured fields.
    /// </summary>
    [Fact]
    public void LogRequestFailed_PreservesFailureException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("request failed");

        GridBotGrpcServer.LogRequestFailed(logger, GridBotGrpcServer.SetStatusFailedEventId, "SetStatus", null, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(GridBotGrpcServer.SetStatusFailedEventId, entry.EventId.Id);
        Assert.Equal("SetStatusFailed", entry.EventId.Name);
        Assert.Equal("SetStatus", entry.Fields["grpc_method"]);
        Assert.Equal("unknown", entry.Fields["peer"]);
        Assert.Equal("failure", entry.Fields["outcome"]);
        Assert.Same(exception, entry.Exception);
    }

    private sealed class CapturingLogger : ILogger<GridBotGrpcServer>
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
