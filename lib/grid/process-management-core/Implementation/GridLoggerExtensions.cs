namespace Microsoft.Extensions.Logging;

using System;

using Microsoft.Extensions.Logging;

/// <summary>
/// Convenience extension methods for the grid process-management logger.
/// </summary>
public static class GridLoggerExtensions
{
    /// <summary>Writes a debug-level message.</summary>
    public static void Debug(this ILogger logger, string message, params object[] args)
        => logger.LogDebug(message, args);

    /// <summary>Writes a trace-level message.</summary>
    public static void Verbose(this ILogger logger, string message, params object[] args)
        => logger.LogTrace(message, args);

    /// <summary>Writes an information-level message.</summary>
    public static void Information(this ILogger logger, string message, params object[] args)
        => logger.LogInformation(message, args);

    /// <summary>Writes a warning-level message.</summary>
    public static void Warning(this ILogger logger, string message, params object[] args)
        => logger.LogWarning(message, args);

    /// <summary>Writes an error-level message.</summary>
    public static void Error(this ILogger logger, string message, params object[] args)
        => logger.LogError(message, args);

    /// <summary>Writes an error-level message with an exception.</summary>
    public static void Error(this ILogger logger, Exception exception, string message, params object[] args)
        => logger.LogError(exception, message, args);
}
