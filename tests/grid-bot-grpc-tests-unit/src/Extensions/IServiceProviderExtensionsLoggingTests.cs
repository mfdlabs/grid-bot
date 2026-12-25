namespace Grid.Bot.Grpc.Tests.Unit.Extensions;

using System;

using Xunit;
using Microsoft.Extensions.Logging;

using Grid.Testing;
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
        var logger = new CapturingCategoryLogger<GridBotGrpcServer>();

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
        var logger = new CapturingCategoryLogger<GridBotGrpcServer>();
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

}
