namespace Grid.Bot.Events;

using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Discord;
using Discord.WebSocket;
using Discord.Interactions;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Prometheus;
using Grid.Bot.Metrics;

using Utility;
using Extensions;

/// <summary>
/// Event handler for interactions.
/// </summary>
/// <remarks>
/// Construct a new instance of <see cref="OnInteraction"/>.
/// </remarks>
/// <param name="maintenanceOptions">The <see cref="MaintenanceOptions"/>.</param>
/// <param name="client">The <see cref="DiscordShardedClient"/>.</param>
/// <param name="interactionService">The <see cref="InteractionService"/>.</param>
/// <param name="services">The <see cref="IServiceProvider"/>.</param>
/// <param name="adminUtility">The <see cref="IAdminUtility"/>.</param>
/// <param name="loggerFactory">The <see cref="IPerUserContextLoggerFactory"/>.</param>
/// <param name="commandsOptions">The <see cref="CommandsOptions"/>.</param>
/// <param name="logger">The <see cref="ILogger{TCategoryName}"/>.</param>
/// <exception cref="ArgumentNullException">
/// - <paramref name="maintenanceOptions"/> cannot be null.
/// - <paramref name="client"/> cannot be null.
/// - <paramref name="interactionService"/> cannot be null.
/// - <paramref name="services"/> cannot be null.
/// - <paramref name="adminUtility"/> cannot be null.
/// - <paramref name="loggerFactory"/> cannot be null.
/// - <paramref name="commandsOptions"/> cannot be null.
/// - <paramref name="logger"/> cannot be null.
/// </exception>
public class OnInteraction(
    IOptionsMonitor<MaintenanceOptions> maintenanceOptions,
    DiscordShardedClient client,
    InteractionService interactionService,
    IServiceProvider services,
    IAdminUtility adminUtility,
    IPerUserContextLoggerFactory loggerFactory,
    IOptionsMonitor<CommandsOptions> commandsOptions,
    ILogger<OnInteraction> logger
)
{
    private readonly IOptionsMonitor<MaintenanceOptions> _maintenanceOptions = maintenanceOptions ?? throw new ArgumentNullException(nameof(maintenanceOptions));

    private MaintenanceOptions _maintenanceSettings => _maintenanceOptions.CurrentValue;

    private readonly DiscordShardedClient _client = client ?? throw new ArgumentNullException(nameof(client));
    private readonly InteractionService _interactionService = interactionService ?? throw new ArgumentNullException(nameof(interactionService));
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));
    private readonly IAdminUtility _adminUtility = adminUtility ?? throw new ArgumentNullException(nameof(adminUtility));
    private readonly IPerUserContextLoggerFactory _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    private readonly IOptionsMonitor<CommandsOptions> _commandsOptions = commandsOptions ?? throw new ArgumentNullException(nameof(commandsOptions));
    private readonly ILogger<OnInteraction> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    internal const int InteractionRejectedEventId = 1105;
    internal const int InteractionStartedEventId = 1106;
    internal const int InteractionTimedOutEventId = 1107;
    internal const int InteractionFailedEventId = 1108;
    internal const int InteractionCompletedEventId = 1109;

    /// <summary>
    /// Creates each registered command's metric series at zero, so the first execution of a command is counted by increase().
    /// </summary>
    /// <remarks>Call this once the commands have been added to the <see cref="InteractionService"/>.</remarks>
    public void Initialize()
    {
        var type = InteractionType.ApplicationCommand.ToString();
        var names = new HashSet<string>();

        // An interaction reports the name of the top level command, which is the outermost group for a subcommand.
        foreach (var command in _interactionService.SlashCommands)
        {
            var name = command.Name;

            for (var module = command.Module; module is not null; module = module.Parent)
                if (module.IsSlashGroup)
                    name = module.SlashGroupName;

            names.Add(name);
        }

        foreach (var command in _interactionService.ContextCommands)
            names.Add(command.Name);

        foreach (var name in names)
            foreach (var outcome in MetricOutcomes.All)
                GridBotMetrics.Interactions.Executions.WithLabels(type, name, outcome);
    }
    /// <summary>
    /// Invoke the event handler.
    /// </summary>
    /// <param name="interaction">The <see cref="SocketInteraction"/>.</param>
    public async Task Invoke(SocketInteraction interaction)
    {
        if (interaction.User.IsBot) return;

        var stopwatch = Stopwatch.StartNew();
        var commandName = interaction.Id.ToString();
        var metricCommandName = "unknown"; // Only registered command names are safe to use as a label.

        switch (interaction)
        {
            case SocketSlashCommand slashCommand:
                commandName = metricCommandName = slashCommand.CommandName;
                break;
            case SocketUserCommand userCommand:
                commandName = metricCommandName = userCommand.CommandName;
                break;
            case SocketMessageCommand messageCommand:
                commandName = metricCommandName = messageCommand.CommandName;
                break;
        }

        await interaction.DeferAsync();

        using var loggerScope = _logger.BeginScope(_loggerFactory.CreateContext(interaction));
        var interactionType = interaction.Type.ToString();

        var userIsAdmin = _adminUtility.UserIsAdmin(interaction.User);
        var userIsPrivilaged = _adminUtility.UserIsPrivilaged(interaction.User);
        var userIsBlacklisted = _adminUtility.UserIsBlacklisted(interaction.User);

        if (_maintenanceSettings.MaintenanceEnabled)
        {
            if (!userIsAdmin && !userIsPrivilaged)
            {
                GridBotMetrics.Requests.Rejected.WithLabels(MetricLabelValues.Source.Interaction, MetricLabelValues.RejectionReason.Maintenance).Inc();
                GridBotMetrics.Interactions.Executions.WithLabels(interaction.Type.ToString(), metricCommandName, MetricOutcomes.Rejected).Inc();

                _logger.LogWarning("Maintenance enabled user tried to use the bot");
                LogRejected(_logger, commandName, interactionType, MetricLabelValues.RejectionReason.Maintenance, interaction.User.Id, interaction.Channel.Id, interaction.GuildId, stopwatch.ElapsedMilliseconds);

                var failureMessage = _maintenanceSettings.MaintenanceStatus;

                var builder = new EmbedBuilder()
                    .WithTitle("Maintenance Enabled")
                    .WithColor(Color.Red)
                    .WithCurrentTimestamp();

                var embeds = new List<Embed>();

                if (!string.IsNullOrEmpty(failureMessage))
                {
                    builder.WithDescription(failureMessage);

                    embeds.Add(builder.Build());
                }

                await interaction.FollowupAsync("Maintenance is currently enabled, please try again later.", embeds: embeds.ToArray());

                return;
            }

            GridBotMetrics.Requests.MaintenanceBypasses.WithLabels(MetricLabelValues.Source.Interaction).Inc();
        }

        if (userIsBlacklisted)
        {
            GridBotMetrics.Requests.Rejected.WithLabels(MetricLabelValues.Source.Interaction, MetricLabelValues.RejectionReason.Blacklisted).Inc();
            GridBotMetrics.Interactions.Executions.WithLabels(interaction.Type.ToString(), metricCommandName, MetricOutcomes.Rejected).Inc();

            _logger.LogWarning("Blacklisted user tried to use the bot");
            LogRejected(_logger, commandName, interactionType, MetricLabelValues.RejectionReason.Blacklisted, interaction.User.Id, interaction.Channel.Id, interaction.GuildId, stopwatch.ElapsedMilliseconds);

            await interaction.FollowupAsync(
                "You are blacklisted from using the bot, please contact the bot owner for more information."
            );

            return;
        }

        _logger.LogDebug("Executing command {command_name}", commandName);
        LogStarted(_logger, commandName, interactionType, interaction.User.Id, interaction.Channel.Id, interaction.GuildId, stopwatch.ElapsedMilliseconds);

        Task.Run(async () =>
        {
            InteractionExecutionTracker.Start(interaction, interaction.Type.ToString(), metricCommandName);

            try
            {
                var context = new ShardedInteractionContext(
                    _client,
                    interaction
                );

                var execution = _interactionService.ExecuteCommandAsync(
                    context,
                    _services
                );

                var timeout = _commandsOptions.CurrentValue.CommandExecutionTimeout;

                // The command cannot be cancelled, so it is abandoned once the ceiling is hit.
                var result = await execution.WaitAsync(timeout > TimeSpan.Zero ? timeout : Timeout.InfiniteTimeSpan).ConfigureAwait(false);

                // Successful results complete when the interaction-executed event fires.
                if (!result.IsSuccess)
                    InteractionExecutionTracker.Complete(interaction, OutcomeClassifier.FromInteractionResult(result));
            }
            catch (TimeoutException timeoutException)
            {
                InteractionExecutionTracker.Complete(interaction, MetricOutcomes.Timeout);
                LogTimeout(_logger, commandName, interactionType, interaction.User.Id, interaction.Channel.Id, interaction.GuildId, stopwatch.ElapsedMilliseconds, timeoutException);

                _logger.LogWarning(
                    "Command {command_name} exceeded the execution timeout of {timeout} and was abandoned",
                    commandName,
                    _commandsOptions.CurrentValue.CommandExecutionTimeout);

                try
                {
                    await interaction.FollowupAsync("The command took too long to complete and has been timed out.");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to notify the user of the command timeout");
                }
            }
            catch (Exception exception)
            {
                InteractionExecutionTracker.Complete(interaction, MetricOutcomes.Exception);
                LogFailure(_logger, commandName, interactionType, MetricOutcomes.Exception, interaction.User.Id, interaction.Channel.Id, interaction.GuildId, stopwatch.ElapsedMilliseconds, exception);

                throw;
            }
        });
    }

    internal static void LogRejected(ILogger logger, string commandName, string interactionType, string rejectionReason, ulong userId, ulong channelId, ulong? guildId, long durationMs)
        => logger.LogWarning(
            new EventId(InteractionRejectedEventId, "InteractionRejected"),
            "Interaction rejected {command_name} {interaction_type} {outcome} {rejection_reason} {discord_user_id} {discord_channel_id} {discord_guild_id} {duration_ms}",
            commandName, interactionType, MetricOutcomes.Rejected, rejectionReason, userId, channelId, guildId, durationMs);

    internal static void LogStarted(ILogger logger, string commandName, string interactionType, ulong userId, ulong channelId, ulong? guildId, long durationMs)
        => logger.LogInformation(
            new EventId(InteractionStartedEventId, "InteractionStarted"),
            "Interaction started {command_name} {interaction_type} {outcome} {discord_user_id} {discord_channel_id} {discord_guild_id} {duration_ms}",
            commandName, interactionType, "started", userId, channelId, guildId, durationMs);

    internal static void LogTimeout(ILogger logger, string commandName, string interactionType, ulong userId, ulong channelId, ulong? guildId, long durationMs, Exception exception = null)
        => logger.Log(
            LogLevel.Warning,
            new EventId(InteractionTimedOutEventId, "InteractionTimedOut"),
            exception,
            "Interaction timed out {command_name} {interaction_type} {outcome} {discord_user_id} {discord_channel_id} {discord_guild_id} {duration_ms}",
            commandName, interactionType, MetricOutcomes.Timeout, userId, channelId, guildId, durationMs);

    internal static void LogFailure(ILogger logger, string commandName, string interactionType, string outcome, ulong userId, ulong channelId, ulong? guildId, long durationMs, Exception exception = null)
        => logger.Log(
            LogLevel.Error,
            new EventId(InteractionFailedEventId, "InteractionFailed"),
            exception,
            "Interaction failed {command_name} {interaction_type} {outcome} {discord_user_id} {discord_channel_id} {discord_guild_id} {duration_ms}",
            commandName, interactionType, outcome, userId, channelId, guildId, durationMs);

    internal static void LogCompletion(ILogger logger, string commandName, string interactionType, string outcome, ulong userId, ulong channelId, ulong? guildId, long durationMs)
        => logger.LogInformation(
            new EventId(InteractionCompletedEventId, "InteractionCompleted"),
            "Interaction completed {command_name} {interaction_type} {outcome} {discord_user_id} {discord_channel_id} {discord_guild_id} {duration_ms}",
            commandName, interactionType, outcome, userId, channelId, guildId, durationMs);
}
