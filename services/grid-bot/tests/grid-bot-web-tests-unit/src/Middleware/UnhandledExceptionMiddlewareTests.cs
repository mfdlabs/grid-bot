namespace Grid.Bot.Web.Tests.Unit.Middleware;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;

using Xunit;

using Grid.Bot.Web.Middleware;

/// <summary>
/// Tests for <see cref="UnhandledExceptionMiddleware"/>.
/// </summary>
public sealed class UnhandledExceptionMiddlewareTests
{
    /// <summary>
    /// Verifies that unhandled exceptions are logged with structured request details and returned unchanged.
    /// </summary>
    [Fact]
    public async Task Invoke_LogsExceptionAndReturnsInternalServerError()
    {
        var logger = new CapturingLogger<UnhandledExceptionMiddleware>();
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
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.UnhandledException.Id, entry.EventId.Id);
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

    private static async Task<string> ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await new StreamReader(context.Response.Body).ReadToEndAsync();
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
