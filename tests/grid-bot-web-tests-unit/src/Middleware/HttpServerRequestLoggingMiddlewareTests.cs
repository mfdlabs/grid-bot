namespace Grid.Bot.Web.Tests.Unit.Middleware;

using System;
using System.Threading.Tasks;

using Xunit;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;

using Grid.Testing;
using Grid.Bot.Web.Middleware;

/// <summary>
/// Tests for <see cref="HttpServerRequestLoggingMiddleware"/>.
/// </summary>
public sealed class HttpServerRequestLoggingMiddlewareTests
{
    /// <summary>
    /// Verifies that successful GET requests log structured completion fields.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Fact]
    public async Task Invoke_LogsSuccessfulGetWithStructuredFields()
    {
        var logger = new CapturingCategoryLogger<HttpServerRequestLoggingMiddleware>();
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/v1/items";
        context.Request.QueryString = new QueryString("?limit=10");
        context.SetEndpoint(CreateEndpoint("/v1/items"));

        var middleware = new HttpServerRequestLoggingMiddleware(
            _ =>
            {
                context.Response.StatusCode = StatusCodes.Status201Created;
                return Task.CompletedTask;
            },
            logger);

        await middleware.Invoke(context);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.HttpRequestCompleted.Id, entry.EventId.Id);
        Assert.Equal("HttpRequestCompleted", entry.EventId.Name);
        Assert.Null(entry.Exception);
        Assert.Equal("GET", entry.Fields["method"]);
        Assert.Equal("/v1/items", entry.Fields["path"].ToString());
        Assert.Equal("?limit=10", entry.Fields["query_string"]);
        Assert.Equal("/v1/items", entry.Fields["route"]);
        Assert.Equal(StatusCodes.Status201Created, entry.Fields["status_code"]);
        Assert.Equal("success", entry.Fields["outcome"]);
        Assert.True((long)entry.Fields["duration_ms"] >= 0);
    }

    /// <summary>
    /// Verifies that failures preserve and rethrow the original exception.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Fact]
    public async Task Invoke_LogsFailureAndRethrowsException()
    {
        var logger = new CapturingCategoryLogger<HttpServerRequestLoggingMiddleware>();
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/v1/items";
        var expected = new InvalidOperationException("request failed");
        var middleware = new HttpServerRequestLoggingMiddleware(
            _ => throw expected,
            logger);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.Invoke(context));

        var entry = Assert.Single(logger.Entries);
        Assert.Same(expected, actual);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.HttpRequestFailed.Id, entry.EventId.Id);
        Assert.Equal("HttpRequestFailed", entry.EventId.Name);
        Assert.Same(expected, entry.Exception);
        Assert.False(entry.Fields.ContainsKey("query_string"));
        Assert.Equal("failure", entry.Fields["outcome"]);
    }

    private static RouteEndpoint CreateEndpoint(string route)
        => new(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse(route),
            0,
            EndpointMetadataCollection.Empty,
            route);

}
