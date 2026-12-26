namespace Grid.Bot.Web.Tests.Unit.Middleware;

using System;
using System.IO;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Routing.Patterns;

using Xunit;

using Grid.Testing;
using Grid.Bot.Observability;
using Grid.Bot.Web.Middleware;

/// <summary>
/// Tests for <see cref="UnhandledExceptionMiddleware"/>.
/// </summary>
public sealed class UnhandledExceptionMiddlewareTests
{
    /// <summary>
    /// Verifies that unhandled exceptions are logged with structured request details and returned unchanged.
    /// </summary>
    /// <returns>An awaitable task</returns>
    [Fact]
    public async Task Invoke_LogsExceptionAndReturnsInternalServerError()
    {
        var logger = new CapturingCategoryLogger<UnhandledExceptionMiddleware>();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.Request.Method = "POST";
        context.Request.Path = "/v1/items";
        context.SetEndpoint(CreateEndpoint("/v1/items"));
        var expected = new InvalidOperationException("request failed");
        var middleware = new UnhandledExceptionMiddleware(_ => throw expected, logger);

        await middleware.Invoke(context);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(LogEventCatalog.UnhandledException.Id, entry.EventId.Id);
        Assert.Equal("UnhandledException", entry.EventId.Name);
        Assert.Same(expected, entry.Exception);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.Equal("text/plain", context.Response.ContentType);
        Assert.Equal(expected.ToString(), await ReadBody(context));
        Assert.Equal("POST", entry.Fields["method"]);
        Assert.Equal("/v1/items", entry.Fields["path"].ToString());
        Assert.Equal("/v1/items", entry.Fields["route"]);
        Assert.Equal(StatusCodes.Status500InternalServerError, entry.Fields["status_code"]);
        Assert.Equal("failure", entry.Fields["outcome"]);
    }

    private static RouteEndpoint CreateEndpoint(string route)
        => new(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse(route),
            0,
            EndpointMetadataCollection.Empty,
            route);

    private static async Task<string> ReadBody(DefaultHttpContext context)
    {
        context.Response.Body.Position = 0;
        return await new StreamReader(context.Response.Body).ReadToEndAsync();
    }

}
