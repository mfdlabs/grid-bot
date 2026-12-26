namespace Grid.Bot.Events;

using System;
using System.Net.WebSockets;
using System.Threading.Tasks;

using Discord;
using Discord.Net;
using Discord.WebSocket;

using Microsoft.Extensions.Logging;

using Prometheus;

/// <summary>
/// Event invoked when Discord.Net creates a log message.
/// </summary>
public class OnLogMessage
{
    private readonly ILogger<OnLogMessage> _logger;

    private readonly Counter _totalLogMessages = Metrics.CreateCounter(
        "gridbot_recovery_discord_log_messages_total",
        "The total number of Discord log messages by severity.",
        "severity"
    );

    /// <summary>
    /// Initializes the Discord log event handler.
    /// </summary>
    /// <param name="logger">The structured logger.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="logger"/> is null.</exception>
    public OnLogMessage(ILogger<OnLogMessage> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Invoke the event handler.
    /// </summary>
    /// <param name="message">The <see cref="LogMessage"/></param>
    /// <returns>A completed task.</returns>
    public Task Invoke(LogMessage message)
    {
        _totalLogMessages.WithLabels(message.Severity.ToString()).Inc();

        if (message.Exception != null)
        {
            if (message.Exception is GatewayReconnectException)
            {
                RecoveryLog.DiscordEventReceived(_logger, message.Severity.ToString(), message.Source, true);
                return Task.CompletedTask;
            }

            // Closed web socket exceptions are expected when the bot is shutting down.
            if (message.Exception.InnerException is WebSocketException)
            {
                RecoveryLog.DiscordEventReceived(_logger, message.Severity.ToString(), message.Source, true);
                return Task.CompletedTask;
            }

            if (message.Exception is WebSocketClosedException || message.Exception.InnerException is WebSocketClosedException)
            {
                RecoveryLog.DiscordEventReceived(_logger, message.Severity.ToString(), message.Source, true);
                return Task.CompletedTask;
            }

            if (message.Exception is TaskCanceledException)
            {
                RecoveryLog.DiscordEventReceived(_logger, message.Severity.ToString(), message.Source, true);
                return Task.CompletedTask;
            }

            RecoveryLog.DiscordEventReceived(
                _logger,
                message.Severity.ToString(),
                message.Source,
                false,
                message.Exception);

            return Task.CompletedTask;
        }

        RecoveryLog.DiscordEventReceived(
            _logger,
            message.Severity.ToString(),
            message.Source,
            false);

        return Task.CompletedTask;
    }
}
