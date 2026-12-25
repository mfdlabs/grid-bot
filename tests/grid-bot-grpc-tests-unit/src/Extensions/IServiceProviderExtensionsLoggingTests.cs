namespace Grid.Bot.Grpc.Tests.Unit.Extensions;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.Grpc;

/// <summary>
/// Tests structured gRPC server lifecycle logging.
/// </summary>
public sealed class IServiceProviderExtensionsLoggingTests
{
    /// <summary>
    /// Verifies lifecycle logs include endpoint, TLS, and outcome fields.
    /// </summary>
    [Fact]
    public void LogServerStarting_LogsStructuredFields()
    {
        var logger = new CapturingLogger();

        IServiceProviderExtensions.LogServerStarting(logger, "http://+:5000", true);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.GrpcServerStarting.Id, entry.EventId.Id);
        Assert.Equal("GrpcServerStarting", entry.EventId.Name);
        Assert.Equal("http://+:5000", entry.Fields["endpoint"]);
        Assert.Equal(true, entry.Fields["tls_enabled"]);
        Assert.Equal("starting", entry.Fields["outcome"]);
    }

    /// <summary>
    /// Verifies TLS fallback logs the configuration exception and structured fields.
    /// </summary>
    [Fact]
    public void LogTlsFallback_PreservesFailureException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("certificate failed");

        IServiceProviderExtensions.LogTlsFallback(logger, "http://+:5000", exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.GrpcServerTlsFallback.Id, entry.EventId.Id);
        Assert.Equal("http://+:5000", entry.Fields["endpoint"]);
        Assert.Equal(true, entry.Fields["tls_enabled"]);
        Assert.Equal("fallback", entry.Fields["outcome"]);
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
