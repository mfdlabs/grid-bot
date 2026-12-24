namespace Grid.Bot.Utility;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

using ILogger = Logging.ILogger;

using IMLogger = Microsoft.Extensions.Logging.ILogger;
using MEventId = Microsoft.Extensions.Logging.EventId;
using MLogLevel = Microsoft.Extensions.Logging.LogLevel;

/// <summary>
/// Implementation of <see cref="IMLogger"/> that forwards to our <see cref="ILogger"/>!
/// </summary>
public class MicrosoftLogger : IMLogger
{
    internal sealed class ScopeProvider
    {
        private readonly AsyncLocal<Scope> _current = new();

        public IDisposable Push(object state)
        {
            var scope = new Scope(this, _current.Value, FormatScope(state));
            _current.Value = scope;

            return scope;
        }

        public IEnumerable<string> GetScopes()
        {
            for (var scope = _current.Value; scope is not null; scope = scope.Parent)
                yield return scope.Value;
        }

        private sealed class Scope(ScopeProvider provider, Scope parent, string value) : IDisposable
        {
            private int _disposed;

            public Scope Parent { get; } = parent;
            public string Value { get; } = value;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
                if (ReferenceEquals(provider._current.Value, this))
                    provider._current.Value = Parent;
            }
        }
    }

    private readonly ILogger _logger;
    private readonly string _categoryName;
    private readonly ScopeProvider _scopeProvider;

    /// <summary>
    /// Initializes a logger without a category. This constructor is retained for callers that
    /// constructed <see cref="MicrosoftLogger"/> directly before category forwarding was added.
    /// </summary>
    /// <param name="logger">Our <see cref="ILogger"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> cannot be null.</exception>
    public MicrosoftLogger(ILogger logger)
        : this(logger, null, new ScopeProvider()) { }

    internal MicrosoftLogger(ILogger logger, string categoryName, ScopeProvider scopeProvider)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _categoryName = categoryName;
        _scopeProvider = scopeProvider ?? throw new ArgumentNullException(nameof(scopeProvider));
    }

    /// <inheritdoc cref="IMLogger.BeginScope{TState}(TState)"/>
    public IDisposable BeginScope<TState>(TState state) => _scopeProvider.Push(state);

    /// <inheritdoc cref="IMLogger.IsEnabled(MLogLevel)"/>
    public bool IsEnabled(MLogLevel logLevel) => true;

    /// <inheritdoc cref="IMLogger.Log{TState}(MLogLevel, MEventId, TState, Exception, Func{TState, Exception, string})"/>
    public void Log<TState>(MLogLevel logLevel, MEventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
    {
        var message = AddContext(formatter(state, exception), eventId);

        switch (logLevel)
        {
            case MLogLevel.Trace:
                _logger.Verbose(message);

                break;
            case MLogLevel.Debug:
                _logger.Debug(message);

                break;
            case MLogLevel.Information:
                _logger.Information(message);

                break;
            case MLogLevel.Warning:
                _logger.Warning(message);

                break;
            case MLogLevel.Error:
            case MLogLevel.Critical:
                if (exception is not null)
                    _logger.Error(exception, message);
                else
                    _logger.Error(message);

                break;
            default:
                _logger.Warning(message);

                break;
        }
    }

    private string AddContext(string message, MEventId eventId)
    {
        var context = new List<string>();

        if (!string.IsNullOrEmpty(_categoryName))
            context.Add($"category={_categoryName}");

        context.Add($"event_id={eventId.Id}");
        if (!string.IsNullOrEmpty(eventId.Name))
            context.Add($"event_name={eventId.Name}");

        if (Activity.Current is { } activity)
        {
            context.Add($"trace_id={activity.TraceId}");
            context.Add($"span_id={activity.SpanId}");
        }

        var scopes = _scopeProvider.GetScopes().Reverse().ToArray();
        if (scopes.Length > 0)
            context.Add($"scope={string.Join("; ", scopes)}");

        return $"[{string.Join(" ", context)}] {message}";
    }

    private static string FormatScope(object state)
    {
        if (state is IEnumerable<KeyValuePair<string, object>> values)
            return string.Join(", ", values.Select(value => $"{value.Key}={value.Value}"));

        return state?.ToString() ?? string.Empty;
    }
}