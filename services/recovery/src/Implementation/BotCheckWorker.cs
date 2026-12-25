namespace Grid.Bot;

using System;
using System.Threading.Tasks;

using Grpc.Core;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using V1;

/// <summary>
/// Worker for the bot check.
/// </summary>
/// <remarks>
/// Construct a new instance of <see cref="BotCheckWorker"/>.
/// </remarks>
/// <param name="client">The <see cref="GridBotAPI.GridBotAPIClient"/>.</param>
/// <param name="botManager">The <see cref="IBotManager"/>.</param>
/// <param name="logger">The <see cref="ILogger"/>.</param>
/// <param name="options">The <see cref="RecoveryOptions"/>.</param>
/// <param name="discordWebhookAlertManager">The <see cref="IDiscordWebhookAlertManager"/>.</param>
/// <exception cref="ArgumentNullException">
/// - <paramref name="client"/> cannot be null.
/// - <paramref name="botManager"/> cannot be null.
/// - <paramref name="logger"/> cannot be null.
/// - <paramref name="options"/> cannot be null.
/// - <paramref name="discordWebhookAlertManager"/> cannot be null.
/// </exception>
public class BotCheckWorker(
    GridBotAPI.GridBotAPIClient client,
    IBotManager botManager,
    ILogger<BotCheckWorker> logger,
    IOptions<RecoveryOptions> options,
    IDiscordWebhookAlertManager discordWebhookAlertManager
)
{
    private readonly GridBotAPI.GridBotAPIClient _client = client ?? throw new ArgumentNullException(nameof(client));
    private readonly IBotManager _botManager = botManager ?? throw new ArgumentNullException(nameof(botManager));
    private readonly ILogger<BotCheckWorker> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly RecoveryOptions _settings = options?.Value ?? throw new ArgumentNullException(nameof(options));
    private readonly IDiscordWebhookAlertManager _discordWebhookAlertManager = discordWebhookAlertManager ?? throw new ArgumentNullException(nameof(discordWebhookAlertManager));

    private int _continousFailures = 0;
    private CheckHealthResponse _lastHealthCheckResponse = null;
    private bool _botRunning = false;

    /// <summary>
    /// Start the worker.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public Task StartAsync()
    {
        return Task.Factory.StartNew(async () =>
        {
            while (true)
            {
                try
                {
                    if (await CallToHealthCheck())
                        await Reset();
                    else
                    {
                        _continousFailures++;

                        _logger.LogWarning(
                            "Bot check failed {failure_count} times.",
                            _continousFailures
                        );

                        var shards = _lastHealthCheckResponse != null
                            ? string.Join(", ", _lastHealthCheckResponse.Shards)
                            : "unknown";

                        await _discordWebhookAlertManager.SendAlertAsync(
                            "Bot Check Failure",
                            $"Bot check failed {_continousFailures} times. Last health check response: Latency = {_lastHealthCheckResponse?.Latency.ToString() ?? "unknown"}, Status = {_lastHealthCheckResponse?.Status.ToString()  ?? "unknown"}, Shards = {shards}"
                        );

                        if (_continousFailures >= _settings.MaxContinuousFailures && !_botRunning)
                        {
                            _logger.LogWarning(
                                "Continuous health-check failures reached the limit of {failure_limit}; starting bot.",
                                _settings.MaxContinuousFailures
                            );

                            await _discordWebhookAlertManager.SendAlertAsync(
                                "Bot Check Failure",
                                $"The continuous failures have reached the limit of {_settings.MaxContinuousFailures}, starting bot."
                            );

                            await _botManager.StartAsync();

                            _botRunning = true;
                        }
                    }

                    await Task.Delay(_settings.BotCheckWorkerDelay);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Bot check worker iteration failed.");

                    await Task.Delay(_settings.BotCheckWorkerDelay);
                }
            }
        }, TaskCreationOptions.LongRunning);
    }

    private async Task Reset()
    {
        _continousFailures = 0;

        if (_botRunning)
        {
            _logger.LogWarning("Bot check succeeded; stopping bot.");

            await _discordWebhookAlertManager.SendAlertAsync(
                "Bot Check Success",
                "Bot check succeeded, stopping bot."
            );

            await _botManager.StopAsync();

            _botRunning = false;
        }
    }

    private async Task<bool> CallToHealthCheck()
    {
        var callOptions = new CallOptions(deadline: DateTime.UtcNow.AddSeconds(3));

        try
        {
            // Okay means it doesn't throw an exception.
            _lastHealthCheckResponse = await _client.CheckHealthAsync(new(), callOptions);

            _logger.LogDebug(
                "Bot check health completed; latency={latency}, status={status}, shard_count={shard_count}",
                _lastHealthCheckResponse.Latency,
                _lastHealthCheckResponse.Status,
                _lastHealthCheckResponse.Shards.Count
            );

            return true;
        }
        catch (RpcException ex)
        {
            _logger.LogDebug(ex, "Bot health check failed.");

            return false;
        }
    }
}
