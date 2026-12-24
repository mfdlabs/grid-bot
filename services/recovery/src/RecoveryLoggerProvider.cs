namespace Grid.Bot;

using System;
using System.Collections.Generic;
using System.Linq;

using CustomLogger = Logging.ILogger;

using Microsoft.Extensions.Logging;

internal sealed class RecoveryLoggerProvider(CustomLogger logger) : ILoggerProvider
{
    private readonly CustomLogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public ILogger CreateLogger(string categoryName) => new RecoveryLogger(_logger, categoryName);

    public void Dispose() { }

    private sealed class RecoveryLogger(CustomLogger logger, string categoryName) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception exception,
            Func<TState, Exception, string> formatter)
        {
            var message = formatter(state, exception);
            var fields = state is IEnumerable<KeyValuePair<string, object>> values
                ? values
                    .Where(pair => pair.Key != "{OriginalFormat}")
                    .Select(pair => $"{pair.Key}={pair.Value}")
                : [];
            var formatted = $"[{categoryName} event_id={eventId.Id}] {message}";
            if (fields.Any())
                formatted += $" ({string.Join(", ", fields)})";

            switch (logLevel)
            {
                case LogLevel.Trace:
                    logger.Verbose(formatted);
                    break;
                case LogLevel.Debug:
                    logger.Debug(formatted);
                    break;
                case LogLevel.Warning:
                    logger.Warning(formatted);
                    break;
                case LogLevel.Error:
                case LogLevel.Critical:
                    logger.Error(exception, formatted);
                    break;
                default:
                    logger.Information(formatted);
                    break;
            }
        }
    }

    private sealed class NullScope : IDisposable
    {
        internal static NullScope Instance { get; } = new();

        public void Dispose() { }
    }
}
