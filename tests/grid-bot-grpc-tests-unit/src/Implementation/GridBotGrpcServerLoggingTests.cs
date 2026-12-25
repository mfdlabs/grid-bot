namespace Grid.Bot.Grpc.Tests.Unit.Implementation;

using System;

using Xunit;
using Microsoft.Extensions.Logging;

using Grid.Testing;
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
        var logger = new CapturingCategoryLogger<GridBotGrpcServer>();

        GridBotGrpcServer.LogRequestStarted(logger, "CheckHealth", "ipv4:127.0.0.1:5000");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.CheckHealthStarted.Id, entry.EventId.Id);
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
        var logger = new CapturingCategoryLogger<GridBotGrpcServer>();
        var exception = new InvalidOperationException("request failed");

        GridBotGrpcServer.LogRequestFailed(logger, "SetStatus", null, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.SetStatusFailed.Id, entry.EventId.Id);
        Assert.Equal("SetStatusFailed", entry.EventId.Name);
        Assert.Equal("SetStatus", entry.Fields["grpc_method"]);
        Assert.Equal("unknown", entry.Fields["peer"]);
        Assert.Equal("failure", entry.Fields["outcome"]);
        Assert.Same(exception, entry.Exception);
    }

}
