namespace Grid.Bot.Web.Middleware;

using System;
using System.Net;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

/// <summary>
/// Middleware for logging unhandled exceptions and responding with <see cref="HttpStatusCode.InternalServerError"/>.
/// </summary>
public class UnhandledExceptionMiddleware : HttpServerMiddlewareBase
{
    private readonly RequestDelegate _NextHandler;
    private readonly ILogger<UnhandledExceptionMiddleware> _Logger;

    /// <summary>
    /// Initializes a new <see cref="UnhandledExceptionMiddleware"/>.
    /// </summary>
    /// <param name="nextHandler">A delegate for triggering the next handler.</param>
    /// <param name="logger">An <see cref="ILogger{TCategoryName}"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="nextHandler"/>
    /// - <paramref name="logger"/>
    /// </exception>
    public UnhandledExceptionMiddleware(
        RequestDelegate nextHandler,
        ILogger<UnhandledExceptionMiddleware> logger)
    {
        _NextHandler = nextHandler ?? throw new ArgumentNullException(nameof(nextHandler));
        _Logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// The method to invoke the handler.
    /// </summary>
    /// <param name="context">An <see cref="HttpContext"/>.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async Task Invoke(HttpContext context)
    {
        try
        {
            await _NextHandler(context);
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;

            context.Response.ContentType = "text/plain";
            _Logger.LogError(
                Grid.Bot.Observability.LogEventCatalog.UnhandledException,
                ex,
                "Unhandled exception {method} {path} {route} {status_code} {outcome}",
                context.Request.Method,
                context.Request.Path,
                GetEndpointLabel(context),
                context.Response.StatusCode,
                "failure");
            await context.Response.WriteAsync(ex.ToString());
        }
    }
}
