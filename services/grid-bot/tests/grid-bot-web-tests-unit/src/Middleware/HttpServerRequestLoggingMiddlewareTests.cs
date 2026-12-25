namespace Grid.Bot.Web.Tests.Unit.Middleware;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.Web.Middleware;

/// <summary>
/// Tests for <see cref="HttpServerRequestLoggingMiddleware"/>.
/// </summary>
public sealed class HttpServerRequestLoggingMiddlewareTests
{
    /// <summary>
    /// Verifies that successful GET requests log structured completion fields.
    /// </summary>
    [Fact]
    public async Task Invoke_LogsSuccessfulGetWithStructuredFields()
    {
        var logger = new CapturingLogger<HttpServerRequestLoggingMiddleware>();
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
    [Fact]
    public async Task Invoke_LogsFailureAndRethrowsException()
    {
        var logger = new CapturingLogger<HttpServerRequestLoggingMiddleware>();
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

            Entries.Add(new LogEntry(logLevel, eventId, exception, fields));
        }
    }

    private sealed record LogEntry(
        LogLevel Level,
        EventId EventId,
        Exception Exception,
        Dictionary<string, object> Fields);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
