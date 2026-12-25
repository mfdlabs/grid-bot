namespace Grid.Bot.Telemetry;

using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Diagnostics.CodeAnalysis;

using Grid.Bot.Metrics;

/// <summary>
/// Defines the tracing source, span names, and attribute names used by the Grid.Bot service.
/// </summary>
/// <remarks>
/// Spans are only created while a tracer is listening to <see cref="Source"/>, so starting one while
/// tracing is disabled returns <see langword="null"/> and is effectively free.
/// </remarks>
[SuppressMessage("Style", "GRID004:Place types in the appropriate folder", Justification = "Only file in this project")]
public static partial class GridBotTelemetry
{
    /// <summary>
    /// The name of the <see cref="ActivitySource"/>. Tracers subscribe to this name.
    /// </summary>
    public const string SourceName = "Grid.Bot";

    /// <summary>
    /// The <see cref="ActivitySource"/> that all Grid.Bot spans are started from.
    /// </summary>
    public static readonly ActivitySource Source = new(SourceName);

    /// <summary>
    /// Records an outcome on a span. Unexpected failures and timeouts mark the span as an error.
    /// </summary>
    /// <param name="activity">The span, which may be <see langword="null"/> when tracing is disabled.</param>
    /// <param name="outcome">A value from <see cref="MetricOutcomes"/>.</param>
    /// <returns>The span.</returns>
    public static Activity SetOutcome(this Activity activity, string outcome)
    {
        if (activity is null)
            return null;

        activity.SetTag(Tags.Outcome, outcome);

        if (outcome is MetricOutcomes.Exception or MetricOutcomes.Timeout)
            activity.SetStatus(ActivityStatusCode.Error, outcome);

        return activity;
    }

    /// <summary>
    /// Runs an operation inside a span. A thrown exception marks the span as an error and is rethrown.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="spanName">The name of the span, from <see cref="Spans"/>.</param>
    /// <param name="operation">The operation to run.</param>
    /// <param name="kind">The <see cref="ActivityKind"/> of the span.</param>
    /// <returns>The result of <paramref name="operation"/>.</returns>
    /// <exception cref="Exception">Rethrows any exception thrown by <paramref name="operation"/> after marking the span as an error.</exception>
    public static T Run<T>(string spanName, Func<T> operation, ActivityKind kind = ActivityKind.Internal)
    {
        using var activity = Source.StartActivity(spanName, kind);

        try
        {
            return operation();
        }
        catch (Exception ex)
        {
            activity.SetError(ex);

            throw;
        }
    }

    /// <summary>
    /// Runs an asynchronous operation inside a span. A thrown exception marks the span as an error and is rethrown.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="spanName">The name of the span, from <see cref="Spans"/>.</param>
    /// <param name="operation">The operation to run.</param>
    /// <param name="kind">The <see cref="ActivityKind"/> of the span.</param>
    /// <returns>The result of <paramref name="operation"/>.</returns>
    /// <exception cref="Exception">Rethrows any exception thrown by <paramref name="operation"/> after marking the span as an error.</exception>
    public static async Task<T> RunAsync<T>(string spanName, Func<Task<T>> operation, ActivityKind kind = ActivityKind.Internal)
    {
        using var activity = Source.StartActivity(spanName, kind);

        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            activity.SetError(ex);

            throw;
        }
    }

    /// <summary>
    /// Runs an asynchronous operation inside a span. A thrown exception marks the span as an error and is rethrown.
    /// </summary>
    /// <param name="spanName">The name of the span, from <see cref="Spans"/>.</param>
    /// <param name="operation">The operation to run.</param>
    /// <param name="kind">The <see cref="ActivityKind"/> of the span.</param>
    /// <param name="configure">An optional callback to tag the span. Only called when the span is being recorded.</param>
    /// <returns>A <see cref="Task"/> that completes when <paramref name="operation"/> does.</returns>
    /// <exception cref="Exception">Rethrows any exception thrown by <paramref name="operation"/> after marking the span as an error.</exception>
    public static async Task RunAsync(
        string spanName,
        Func<Task> operation,
        ActivityKind kind = ActivityKind.Internal,
        Action<Activity> configure = null
    )
    {
        using var activity = Source.StartActivity(spanName, kind);

        if (activity is not null)
            configure?.Invoke(activity);

        try
        {
            await operation().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            activity.SetError(ex);

            throw;
        }
    }

    // Only the exception type is recorded, messages can contain user input.
    private static void SetError(this Activity activity, Exception exception)
    {
        if (activity is null)
            return;

        activity.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
        activity.SetTag("exception.type", exception.GetType().FullName);
    }

    /// <summary>
    /// Gets a log prefix identifying the current trace, or an empty string when there is none.
    /// </summary>
    /// <returns>A value like <c>trace_id=4bf92f3577b34da6a3ce929d0e0e4736</c>.</returns>
    public static string GetTraceLogPrefix()
        => Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? $"trace_id={activity.TraceId}"
            : string.Empty;
}
