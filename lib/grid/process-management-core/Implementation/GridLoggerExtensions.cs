namespace Microsoft.Extensions.Logging;

using System;

using Microsoft.Extensions.Logging;

public static class GridLoggerExtensions
{
    public static void Debug(this ILogger logger, string message, params object[] args)
        => logger.LogDebug(message, args);

    public static void Verbose(this ILogger logger, string message, params object[] args)
        => logger.LogTrace(message, args);

    public static void Information(this ILogger logger, string message, params object[] args)
        => logger.LogInformation(message, args);

    public static void Warning(this ILogger logger, string message, params object[] args)
        => logger.LogWarning(message, args);

    public static void Error(this ILogger logger, string message, params object[] args)
        => logger.LogError(message, args);

    public static void Error(this ILogger logger, Exception exception, string message, params object[] args)
        => logger.LogError(exception, message, args);
}
