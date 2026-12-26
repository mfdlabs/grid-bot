using System;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;

namespace Grid.Testing;

/// <summary>
/// Represents a captured structured log entry.
/// </summary>
/// <param name="Level">The captured log level.</param>
/// <param name="EventId">The captured event identifier.</param>
/// <param name="Fields">The structured log fields.</param>
/// <param name="Exception">The captured exception, if one was logged.</param>
/// <param name="Message">The formatted log message.</param>
public sealed record CapturingLogEntry(
    LogLevel Level,
    EventId EventId,
    Dictionary<string, object> Fields,
    Exception Exception,
    string Message);
