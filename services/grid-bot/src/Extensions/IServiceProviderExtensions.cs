namespace Grid.Bot.Extensions;

using System;
using System.Threading.Tasks;

using Discord;
using Discord.Commands;
using Discord.WebSocket;
using Discord.Interactions;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

using Prometheus;

using Events;
using Utility;

/// <summary>
/// Extension methods for <see cref="IServiceProvider"/>.
/// </summary>
public static class IServiceProviderExtensions
{
    /// <summary>
    /// Collects all log files and uploads them to Backtrace.
    /// </summary>
    /// <param name="services">The <see cref="IServiceProvider"/>.</param>
    public static void UploadAllLogFilesToBacktrace(this IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Grid.Bot.ServiceProvider");
        var backtraceOptions = services.GetRequiredService<IOptionsMonitor<BacktraceOptions>>();
        var backtraceUtility = services.GetService<IBacktraceUtility>();

        if (backtraceUtility == null) return;

        try
        {
            if (Random.Shared.Next() % 100 < backtraceOptions.CurrentValue.UploadLogFilesToBacktraceEnabledPercent)
                backtraceUtility.UploadAllLogFiles();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Log file upload to Backtrace failed");
        }
    }

    /// <summary>
    /// Adds all needed event handlers for Discord and attempts to start the client.
    /// </summary>
    /// <param name="services">The <see cref="IServiceProvider"/>.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public static async Task UseDiscordAsync(this IServiceProvider services)
    {
        var client = services.GetRequiredService<DiscordShardedClient>();
        var interactions = services.GetRequiredService<InteractionService>();
        var commands = services.GetRequiredService<CommandService>();

        var onLogMessage = services.GetRequiredService<OnLogMessage>();
        var onShardReady = services.GetRequiredService<OnShardReady>();

        client.Log += onLogMessage.Invoke;
        interactions.Log += onLogMessage.Invoke;
        commands.Log += onLogMessage.Invoke;

        client.ShardReady += onShardReady.Invoke;
        client.ShardLatencyUpdated += GatewayMetricsHandlers.OnShardLatencyUpdated;
        client.ShardDisconnected += GatewayMetricsHandlers.OnShardDisconnected;

        var discordSettings = services.GetRequiredService<IOptionsMonitor<DiscordOptions>>().CurrentValue;

        if (string.IsNullOrEmpty(discordSettings.BotToken))
        {
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Grid.Bot.ServiceProvider");
            logger.LogWarning("Discord bot token is not set; cannot start Discord client");

            return;
        }

        await client.LoginAsync(TokenType.Bot, discordSettings.BotToken).ConfigureAwait(false);
        await client.StartAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Starts the metrics server based on global settings.
    /// </summary>
    /// <param name="services">The <see cref="IServiceProvider"/>.</param>
    public static void UseMetricsServer(this IServiceProvider services)
    {
        var globalOptions = services.GetRequiredService<IOptionsMonitor<GlobalOptions>>().CurrentValue;

        // Extract host and port from bind address
        var bindAddress = globalOptions.MetricsBindAddress;
        var host = bindAddress.Split(':')[1].TrimStart('/');
        var port = int.Parse(bindAddress.Split(':')[2].TrimEnd('/'));

        new KestrelMetricServer(
            hostname: host,
            port: port
        ).Start();
    }
}