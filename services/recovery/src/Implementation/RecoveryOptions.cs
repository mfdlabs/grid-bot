namespace Grid.Bot;

using System;
using System.IO;

using Microsoft.Extensions.Logging;

/// <summary>
/// Options for the recovery service.
/// </summary>
public class RecoveryOptions
{
    /// <summary>
    /// Gets or sets the endpoint for the gRPC grid-bot service. Required unless <see cref="StandaloneMode"/> is enabled.
    /// </summary>
    public string GridBotEndpoint { get; set; }

    /// <summary>
    /// Gets or sets the token for the bot.
    /// </summary>
    public string BotToken { get; set; }

    /// <summary>
    /// Gets or sets the maintenance status message.
    /// </summary>
    public string MaintenanceStatusMessage { get; set; } = "Service experiencing issues, please try again later.";

    /// <summary>
    /// Gets or sets the bot prefix (previous phase commands).
    /// </summary>
    public string BotPrefix { get; set; } = ">";

    /// <summary>
    /// Gets or sets the list of previous phase commands.
    /// </summary>
    public string[] PreviousPhaseCommands { get; set; } = [];

    /// <summary>
    /// Gets or sets the default logger name.
    /// </summary>
    public string DefaultLoggerName { get; set; } = "recovery";

    /// <summary>
    /// Gets or sets the default logger level.
    /// </summary>
    public LogLevel DefaultLoggerLevel { get; set; } = LogLevel.Information;

    /// <summary>
    /// Gets or sets the minimum level for console output. When unset, <see cref="DefaultLoggerLevel"/> is used.
    /// </summary>
    public LogLevel? DefaultLoggerConsoleLevel { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether recovery logs are written to the console.
    /// </summary>
    public bool DefaultLoggerLogToConsole { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether recovery logs are written to a JSON file.
    /// </summary>
    public bool DefaultLoggerLogToFile { get; set; }

    /// <summary>
    /// Gets or sets the minimum level for file output. When unset, <see cref="DefaultLoggerLevel"/> is used.
    /// </summary>
    public LogLevel? DefaultLoggerFileLevel { get; set; }

    /// <summary>
    /// Gets or sets the directory for the optional recovery log file.
    /// </summary>
    public string DefaultLoggerFileDirectory { get; set; } =
        Environment.GetEnvironmentVariable("DEFAULT_LOG_FILE_DIRECTORY")
        ?? Path.Combine(Path.GetTempPath(), "mfdlabs", "logs");

    /// <summary>
    /// Gets or sets the file name for the optional recovery log file.
    /// </summary>
    public string DefaultLoggerFileName { get; set; } = "grid-bot-recovery.log";

    /// <summary>
    /// Gets or sets the maximum size of the active log file in bytes.
    /// </summary>
    public long DefaultLoggerFileMaxBytes { get; set; } = 100 * 1024 * 1024;

    /// <summary>
    /// Gets or sets the number of rotated log files to retain.
    /// </summary>
    public int DefaultLoggerFileRetainedCount { get; set; } = 7;

    /// <summary>
    /// Gets or sets a value indicating whether rotated log files are gzip compressed.
    /// </summary>
    public bool DefaultLoggerFileCompressRotated { get; set; } = true;

    /// <summary>
    /// Gets or sets the maximum combined size of active and rotated log files in bytes.
    /// </summary>
    public long DefaultLoggerFileMaxDirectoryBytes { get; set; } = 1024 * 1024 * 1024;

    /// <summary>
    /// Gets or sets the metrics server port.
    /// </summary>
    public int MetricsServerPort { get; set; } = 8080;

    /// <summary>
    /// Gets or sets a value indicating whether standalone mode is enabled.
    /// </summary>
    public bool StandaloneMode { get; set; }

    /// <summary>
    /// Gets or sets the delay between each bot check worker run.
    /// </summary>
    public TimeSpan BotCheckWorkerDelay { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Gets or sets the max amount of continuous failures before the bot check worker enables maintenance mode.
    /// </summary>
    public int MaxContinuousFailures { get; set; } = 2;

    /// <summary>
    /// Gets or sets the role Id for the alert role.
    /// </summary>
    public ulong AlertRoleId { get; set; }

    /// <summary>
    /// Gets or sets the Discord webhook URL for alerts. Required unless <see cref="StandaloneMode"/> is enabled.
    /// </summary>
    public string DiscordWebhookUrl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the gRPC client should use TLS.
    /// </summary>
    public bool GrpcClientUseTls { get; set; }
}
