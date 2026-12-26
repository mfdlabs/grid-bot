namespace Grid.Bot.Events;

using System;
using System.Linq;
using System.Net.WebSockets;
using System.Threading.Tasks;
using System.Collections.Generic;

using Discord;
using Discord.Net;
using Discord.WebSocket;

using Discord.Commands;
using Discord.Interactions;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Prometheus;

using Metrics;
using Utility;

/// <summary>
/// Event invoked when Discord.Net creates a log message.
/// </summary>
public class OnLogMessage
{
    private readonly IOptionsMonitor<DiscordOptions> _options;


#if DEBUG || DEBUG_LOGGING_IN_PROD
    private readonly IDiscordWebhookAlertManager _discordWebhookAlertManager;
    private readonly IBacktraceUtility _backtraceUtility;
#endif

    private readonly ILogger<OnLogMessage> _logger;

    private readonly Counter _totalLogMessages = GridBotMetrics.DiscordLogs.Messages;
    private readonly Counter _totalSerializerErrors = GridBotMetrics.DiscordLogs.SerializerErrors;

    private const string _serializerErrorMessage = "Serializer Error";

    // These are specific strings that fill the log files up drastically.
    private static readonly HashSet<string> _messagesToBeConsideredDebug =
    [
        "Disconnecting",
        "Disconnected",
        "Connecting",
        "Connected",
        "Resumed previous session"
    ];

    private DiscordOptions _settings => _options.CurrentValue;

#if DEBUG || DEBUG_LOGGING_IN_PROD
    /// <summary>
    /// Construct a new instance of <see cref="OnLogMessage"/>.
    /// </summary>
    /// <param name="options">The <see cref="DiscordOptions"/>.</param>
    /// <param name="logger">The <see cref="ILogger{TCategoryName}"/>.</param>
    /// <param name="discordWebhookAlertManager">The <see cref="IDiscordWebhookAlertManager"/>.</param>
    /// <param name="backtraceUtility">The <see cref="IBacktraceUtility"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="options"/> cannot be null.
    /// - <paramref name="discordWebhookAlertManager"/> cannot be null.
    /// - <paramref name="backtraceUtility"/> cannot be null.
    /// </exception>
    public OnLogMessage(IOptionsMonitor<DiscordOptions> options, ILogger<OnLogMessage> logger, IDiscordWebhookAlertManager discordWebhookAlertManager, IBacktraceUtility backtraceUtility)
#else
    /// <summary>
    /// Construct a new instance of <see cref="OnLogMessage"/>.
    /// </summary>
    /// <param name="options">The <see cref="DiscordOptions"/>.</param>
    /// <param name="logger">The <see cref="ILogger{TCategoryName}"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="options"/> cannot be null.
    /// - <paramref name="logger"/> cannot be null.
    /// </exception>
    public OnLogMessage(IOptionsMonitor<DiscordOptions> options, ILogger<OnLogMessage> logger)
#endif
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

#if DEBUG || DEBUG_LOGGING_IN_PROD
        _discordWebhookAlertManager = discordWebhookAlertManager ?? throw new ArgumentNullException(nameof(discordWebhookAlertManager));
        _backtraceUtility = backtraceUtility ?? throw new ArgumentNullException(nameof(backtraceUtility));
#endif

    }

    /// <summary>
    /// Invoke the event handler.
    /// </summary>
    /// <param name="message">The <see cref="LogMessage"/></param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// - <paramref name="message"/> cannot be null.
    /// </exception>
    public Task Invoke(LogMessage message)
    {
        _totalLogMessages.WithLabels(message.Severity.ToString()).Inc();

        if (message.Exception != null)
        {
#if DEBUG || DEBUG_LOGGING_IN_PROD
            if (!_settings.DebugAllowGatewayWebsocketExceptions) {
                if (message.Exception is GatewayReconnectException)
                    return Task.CompletedTask;

                // Closed web socket exceptions are expected when the bot is shutting down.
                if (message.Exception.InnerException is WebSocketException)
                    return Task.CompletedTask;

                if (message.Exception is WebSocketClosedException || message.Exception.InnerException is WebSocketClosedException)
                    return Task.CompletedTask;
            }

            if (message.Exception is TaskCanceledException &&
                !_settings.DebugAllowTaskCanceledExceptions)
                return Task.CompletedTask;

            // Temporary fix for discord-net/Discord.Net#3128
            // Just keep it out of Backtrace and increment a counter.
            if (message.Message == _serializerErrorMessage)
            {
                _totalSerializerErrors.Inc();

                // Debug log the serializer error, in case we need to see it.
                _logger.LogDebug(
                    message.Exception,
                    "Discord serializer error; source={source}",
                    message.Source
                );

                return Task.CompletedTask;
            }

            if (message.Exception is InteractionException or CommandException) // Handled by the command handler.
                return Task.CompletedTask;

            _logger.LogError(
                message.Exception,
                "Discord log message exception; source={source}, message={message}",
                message.Source,
                message.Message
            );

            _backtraceUtility.UploadException(message.Exception);

            var content = $"""
                **Severity**: {message.Severity}
                **Source**: {message.Source}
                **Message**: {message.Message ?? "No message"}

                The global exception handler caught an exception:
                ```{message.Exception}```
                """;

            _discordWebhookAlertManager.SendAlertAsync(
                "Discord.Net Log Message Exception",
                content,
                Color.Red
            );
#endif
            return Task.CompletedTask;
        }

        if (!_settings.ShouldLogDiscordInternals)
            return Task.CompletedTask;

        switch (message)
        {
            case { Severity: LogSeverity.Warning }:
                _logger.LogWarning("Discord internal warning; source={source}, message={message}", message.Source, message.Message);
                break;
            case { Severity: LogSeverity.Debug }:
                _logger.LogDebug("Discord internal debug; source={source}, message={message}", message.Source, message.Message);
                break;
            case { Severity: LogSeverity.Info }:
                if (_messagesToBeConsideredDebug.Any(m => m.Equals(message.Message, StringComparison.Ordinal)))
                    _logger.LogDebug("Discord internal debug; source={source}, message={message}", message.Source, message.Message);
                else
                    _logger.LogInformation("Discord internal info; source={source}, message={message}", message.Source, message.Message);
                break;
            case { Severity: LogSeverity.Verbose }:
                _logger.LogDebug("Discord internal verbose; source={source}, message={message}", message.Source, message.Message);
                break;
            case { Severity: LogSeverity.Error | LogSeverity.Critical }:
                _logger.LogError("Discord internal error; source={source}, message={message}", message.Source, message.Message);
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        return Task.CompletedTask;
    }
}
