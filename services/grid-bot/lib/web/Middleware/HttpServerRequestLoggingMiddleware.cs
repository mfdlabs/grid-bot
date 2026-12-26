namespace Grid.Bot.Web.Middleware;

using System;
using System.Diagnostics;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;

using Microsoft.Extensions.Logging;

using Grid.Bot.Observability;

/// <summary>
/// Middleware for logging HTTP requests.
/// </summary>
public sealed class HttpServerRequestLoggingMiddleware : HttpServerMiddlewareBase
{
    private readonly RequestDelegate _next;
    private readonly ILogger<HttpServerRequestLoggingMiddleware> _logger;

    /// <summary>
    /// Construct a new instance of <see cref="HttpServerRequestLoggingMiddleware"/>
    /// </summary>
    /// <param name="next">The <see cref="RequestDelegate"/></param>
    /// <param name="logger">The <see cref="ILogger{TCategoryName}"/></param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="next"/> is <see langword="null"/>.
    /// - <paramref name="logger"/> is <see langword="null"/>.
    /// </exception>
    public HttpServerRequestLoggingMiddleware(
        RequestDelegate next,
        ILogger<HttpServerRequestLoggingMiddleware> logger)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Invoke the middleware.
    /// </summary>
    /// <param name="context">The <see cref="HttpContext"/></param>
    /// <returns>An awaitable <see cref="Task"/></returns>
    /// <exception cref="Exception">Rethrows any exception encountered during request processing.</exception>
    public async Task Invoke(HttpContext context)
    {
        var latency = Stopwatch.StartNew();

        try
        {
            await _next(context);

            LogRequest(
                LogLevel.Debug,
                LogEventCatalog.HttpRequestCompleted,
                context,
                latency.ElapsedMilliseconds,
                "success");
        }
        catch (Exception ex)
        {
            LogRequest(
                LogLevel.Error,
                LogEventCatalog.HttpRequestFailed,
                context,
                latency.ElapsedMilliseconds,
                "failure",
                ex);

            throw;
        }
    }

    private void LogRequest(
        LogLevel level,
        EventId eventId,
        HttpContext context,
        long durationMilliseconds,
        string outcome,
        Exception exception = null)
    {
        var route = GetEndpointLabel(context);
        var statusCode = context.Response.StatusCode;
        var message = outcome == "failure"
            ? "HTTP request failed {method} {path}"
            : "HTTP request completed {method} {path}";

        if (string.Equals(context.Request.Method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            _logger.Log(
                level,
                eventId,
                exception,
                message + " {query_string} {route} {status_code} {duration_ms} {outcome}",
                context.Request.Method,
                context.Request.Path,
                context.Request.QueryString.Value ?? string.Empty,
                route,
                statusCode,
                durationMilliseconds,
                outcome);
        }
        else
        {
            _logger.Log(
                level,
                eventId,
                exception,
                message + " {route} {status_code} {duration_ms} {outcome}",
                context.Request.Method,
                context.Request.Path,
                route,
                statusCode,
                durationMilliseconds,
                outcome);
        }
    }

}
