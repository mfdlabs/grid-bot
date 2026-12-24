using Grpc.Core;

namespace Grid.Bot.Grpc;

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

using Prometheus;
using Grid.Bot.Metrics;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

using Discord;
using Discord.WebSocket;

using Google.Protobuf.WellKnownTypes;

using V1;

/// <summary>
/// The Grid Bot gRPC server implementation.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="GridBotGrpcServer"/> class.
/// </remarks>
/// <param name="client">The <see cref="DiscordShardedClient"/> instance.</param>
/// <param name="maintenanceOptions">The <see cref="MaintenanceOptions"/> instance.</param>
/// <param name="discordOptions">The <see cref="DiscordOptions"/> instance.</param>
/// <param name="settingsWriter">The <see cref="ISettingsWriter"/> instance.</param>
/// <param name="logger">The structured logger.</param>
/// <exception cref="ArgumentNullException">
/// - <paramref name="client"/> cannot be null.
/// - <paramref name="maintenanceOptions"/> cannot be null.
/// - <paramref name="discordOptions"/> cannot be null.
/// - <paramref name="settingsWriter"/> cannot be null.
/// - <paramref name="logger"/> cannot be null.
/// </exception>
public class GridBotGrpcServer(
    DiscordShardedClient client, 
    IOptionsMonitor<MaintenanceOptions> maintenanceOptions,
    IOptionsMonitor<DiscordOptions> discordOptions,
    ISettingsWriter settingsWriter,
    ILogger<GridBotGrpcServer> logger
) : GridBotAPI.GridBotAPIBase
{
    private readonly DiscordShardedClient _client = client ?? throw new ArgumentNullException(nameof(client));
    private readonly IOptionsMonitor<MaintenanceOptions> _maintenanceOptions = maintenanceOptions ?? throw new ArgumentNullException(nameof(maintenanceOptions));
    private readonly ISettingsWriter _settingsWriter = settingsWriter ?? throw new ArgumentNullException(nameof(settingsWriter));
    private readonly IOptionsMonitor<DiscordOptions> _discordOptions = discordOptions ?? throw new ArgumentNullException(nameof(discordOptions));
    private readonly ILogger<GridBotGrpcServer> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    internal const int CheckHealthStartedEventId = 1505;
    internal const int CheckHealthCompletedEventId = 1506;
    internal const int CheckHealthFailedEventId = 1507;
    internal const int SetStatusStartedEventId = 1508;
    internal const int SetStatusCompletedEventId = 1509;
    internal const int SetStatusFailedEventId = 1510;

    private MaintenanceOptions _maintenanceSettings => _maintenanceOptions.CurrentValue;

    private DiscordOptions _discordSettings => _discordOptions.CurrentValue;

    private static readonly Counter.Child _grpcServerRequestCounter = GridBotMetrics.Grpc.Requests.WithLabels(MetricLabelValues.GrpcMethod.CheckHealth);
    private static readonly Counter.Child _grpcServerSetStatusRequestCounter = GridBotMetrics.Grpc.Requests.WithLabels(MetricLabelValues.GrpcMethod.SetStatus);


    private static string GetStatusText(string updateText)
        => string.IsNullOrEmpty(updateText) ? "Maintenance is enabled" : $"Maintenance is enabled: {updateText}";

    /// <inheritdoc cref="GridBotAPI.GridBotAPIBase.CheckHealth(Empty, ServerCallContext)"/>
    public override Task<CheckHealthResponse> CheckHealth(Empty request, ServerCallContext context)
    {
        _grpcServerRequestCounter.Inc();
        LogRequestStarted(_logger, CheckHealthStartedEventId, "CheckHealth", context?.Peer);

        var response = new CheckHealthResponse();

        if (_client.LoginState == LoginState.LoggedOut || _client.LoginState == LoginState.LoggingOut || _client.LoginState == LoginState.LoggingIn)
        {
            LogRequestCompleted(_logger, CheckHealthCompletedEventId, "CheckHealth", context?.Peer, "unavailable");
            return Task.FromResult(response);
        }

        try
        {
            response.Status = _client.Status.ToString();
            response.Latency = _client.Latency;
            response.Shards.AddRange(_client.Shards.Select(x => x.ShardId.ToString()).ToList());
            LogRequestCompleted(_logger, CheckHealthCompletedEventId, "CheckHealth", context?.Peer, "success");
        }
        catch (Exception ex)
        {
            response.Status = "error";
            response.Latency = 0;
            LogRequestFailed(_logger, CheckHealthFailedEventId, "CheckHealth", context?.Peer, ex);
        }

        return Task.FromResult(response);
    }

    /// <inheritdoc cref="GridBotAPI.GridBotAPIBase.SetStatus(SetStatusRequest, ServerCallContext)"/>
    public override async Task<Empty> SetStatus(SetStatusRequest request, ServerCallContext context)
    {
        _grpcServerSetStatusRequestCounter.Inc();
        LogRequestStarted(_logger, SetStatusStartedEventId, "SetStatus", context?.Peer);

        try
        {
            var values = new Dictionary<string, string>
            {
                [nameof(MaintenanceOptions.MaintenanceEnabled)] = request.MaintenanceEnabled ? "true" : "false"
            };

            if (!string.IsNullOrEmpty(request.MaintenanceMessage) && !_maintenanceSettings.MaintenanceStatus.Equals(request.MaintenanceMessage, StringComparison.InvariantCulture))
                values[nameof(MaintenanceOptions.MaintenanceStatus)] = request.MaintenanceMessage;

            await _settingsWriter.SetAsync(MaintenanceOptions.SectionName, values);

            if (_maintenanceSettings.MaintenanceEnabled)
            {
                _client.SetStatusAsync(UserStatus.DoNotDisturb);
                _client.SetGameAsync(GetStatusText(_maintenanceSettings.MaintenanceStatus));
            }
            else
            {
                _client.SetStatusAsync(_discordSettings.BotStatus);
                if (!string.IsNullOrEmpty(_discordSettings.BotStatusMessage))
                    _client.SetGameAsync(_discordSettings.BotStatusMessage);
            }

            LogRequestCompleted(_logger, SetStatusCompletedEventId, "SetStatus", context?.Peer, "success");
            return new Empty();
        }
        catch (Exception ex)
        {
            LogRequestFailed(_logger, SetStatusFailedEventId, "SetStatus", context?.Peer, ex);
            throw;
        }
    }

    internal static void LogRequestStarted(
        ILogger<GridBotGrpcServer> logger,
        int eventId,
        string method,
        string peer)
        => logger.LogInformation(
            new EventId(eventId, $"{method}Started"),
            "gRPC request started for {grpc_method}; peer: {peer}; outcome: {outcome}",
            method,
            peer ?? "unknown",
            "started");

    internal static void LogRequestCompleted(
        ILogger<GridBotGrpcServer> logger,
        int eventId,
        string method,
        string peer,
        string outcome)
        => logger.LogInformation(
            new EventId(eventId, $"{method}Completed"),
            "gRPC request completed for {grpc_method}; peer: {peer}; outcome: {outcome}",
            method,
            peer ?? "unknown",
            outcome);

    internal static void LogRequestFailed(
        ILogger<GridBotGrpcServer> logger,
        int eventId,
        string method,
        string peer,
        Exception exception)
        => logger.LogError(
            new EventId(eventId, $"{method}Failed"),
            exception,
            "gRPC request failed for {grpc_method}; peer: {peer}; outcome: {outcome}",
            method,
            peer ?? "unknown",
            "failure");
}