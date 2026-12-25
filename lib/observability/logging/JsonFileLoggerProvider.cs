namespace Grid.Logging;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Logging;

/// <summary>
/// Writes Microsoft.Extensions.Logging records as JSON lines to a file.
/// </summary>
public sealed class JsonFileLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private readonly StreamWriter _writer;
    private readonly object _sync = new();
    private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();

    /// <summary>
    /// Creates a file logger provider.
    /// </summary>
    /// <param name="directory">The output directory.</param>
    /// <param name="fileName">The output file name.</param>
    public JsonFileLoggerProvider(string directory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("A log directory is required.", nameof(directory));

        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("A log file name is required.", nameof(fileName));

        Directory.CreateDirectory(directory);

        var path = Path.Combine(directory, fileName);
        _writer = new StreamWriter(
            new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        };
    }

    /// <summary>
    /// Gets the full path for the configured log file.
    /// </summary>
    /// <param name="directory">The output directory.</param>
    /// <param name="fileName">The output file name.</param>
    /// <returns>The full log file path.</returns>
    public static string GetPath(string directory, string fileName)
        => Path.GetFullPath(Path.Combine(directory, fileName));

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
        => new JsonFileLogger(categoryName, _writer, _sync, _scopeProvider);

    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
        => _scopeProvider = scopeProvider ?? throw new ArgumentNullException(nameof(scopeProvider));

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_sync)
            _writer.Dispose();
    }

    private sealed class JsonFileLogger(
        string categoryName,
        StreamWriter writer,
        object sync,
        IExternalScopeProvider scopeProvider) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => scopeProvider.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception exception,
            Func<TState, Exception, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var record = new Dictionary<string, object>
            {
                ["timestamp"] = DateTimeOffset.UtcNow,
                ["log_level"] = logLevel.ToString(),
                ["category"] = categoryName,
                ["event_id"] = eventId.Id,
                ["event_name"] = eventId.Name,
                ["message"] = formatter(state, exception),
            };

            AddState(record, state);

            var scopes = new List<object>();
            scopeProvider.ForEachScope((scope, values) => values.Add(Normalize(scope)), scopes);

            if (scopes.Count > 0)
                record["scopes"] = scopes;

            if (Activity.Current is { } activity)
            {
                record["trace_id"] = activity.TraceId.ToString();
                record["span_id"] = activity.SpanId.ToString();
            }

            if (exception is not null)
            {
                record["exception_type"] = exception.GetType().FullName;
                record["exception_message"] = exception.Message;
            }

            var line = JsonSerializer.Serialize(record);

            lock (sync)
                writer.WriteLine(line);
        }

        private static void AddState<TState>(Dictionary<string, object> record, TState state)
        {
            if (state is not IEnumerable<KeyValuePair<string, object>> values)
                return;

            foreach (var pair in values.Where(pair => pair.Key != "{OriginalFormat}"))
                record[pair.Key] = Normalize(pair.Value);
        }

        private static object Normalize(object value)
            => value switch
            {
                null => null,
                string or bool or byte or sbyte or short or ushort or int or uint
                    or long or ulong or float or double or decimal => value,
                Enum item => item.ToString(),
                DateTime item => item,
                DateTimeOffset item => item,
                Guid item => item.ToString(),
                _ => value.ToString()
            };
    }
}
