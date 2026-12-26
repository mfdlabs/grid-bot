using System;
using System.Linq;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;

namespace Grid.Testing;

/// <summary>
/// Captures structured entries written through a category-generic logger.
/// </summary>
/// <typeparam name="TCategoryName">The logger category type.</typeparam>
public sealed class CapturingCategoryLogger<TCategoryName> : ILogger<TCategoryName>
{
    /// <summary>
    /// Gets the entries captured by this logger.
    /// </summary>
    public List<CapturingLogEntry> Entries { get; } = [];

    /// <inheritdoc />
    public IDisposable BeginScope<TState>(TState state)
        where TState : notnull
        => NullScope.Instance;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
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

        Entries.Add(new CapturingLogEntry(
            logLevel,
            eventId,
            fields,
            exception,
            formatter(state, exception)));
    }
}
