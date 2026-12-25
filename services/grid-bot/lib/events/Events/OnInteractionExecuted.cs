
namespace Grid.Bot.Events;

using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

using Discord;
using Discord.WebSocket;
using Discord.Interactions;

#if !DEBUG
using Microsoft.Extensions.Options;
#endif

using Microsoft.Extensions.Logging;

using Utility;
using Observability;

#pragma warning disable CS1572 // XML comment has a param tag, but there is no parameter by that name
#pragma warning disable CS1734 // XML comment has a paramref tag, but there is no parameter by that name

/// <summary>
/// Invoked when slash commands are executed.
/// </summary>
/// <remarks>
/// Construct a new instance of <see cref="OnInteractionExecuted"/>.
/// </remarks>
/// <param name="logger">The <see cref="ILogger{TCategoryName}"/>.</param>
/// <param name="backtraceUtility">The <see cref="BacktraceUtility"/>.</param>
/// <param name="discordRolesOptions">The <see cref="DiscordRolesOptions"/>.</param>
/// <exception cref="ArgumentNullException">
/// - <paramref name="logger"/> cannot be null.
/// - <paramref name="backtraceUtility"/> cannot be null.
/// - <paramref name="discordRolesOptions"/> cannot be null.
/// </exception>
public class OnInteractionExecuted(
#pragma warning restore CS1734 // XML comment has a paramref tag, but there is no parameter by that name
#pragma warning restore CS1572 // XML comment has a param tag, but there is no parameter by that name
    ILogger<OnInteractionExecuted> logger,
    IBacktraceUtility backtraceUtility
#if !DEBUG
    ,IOptionsMonitor<DiscordRolesOptions> discordRolesOptions
#endif
)
{
    private const string UnhandledExceptionOccurredFromCommand = "An error occured with the command:";

#if !DEBUG
    private readonly IOptionsMonitor<DiscordRolesOptions> _discordRolesOptions = discordRolesOptions ?? throw new ArgumentNullException(nameof(discordRolesOptions));
#endif

    private readonly ILogger<OnInteractionExecuted> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly IBacktraceUtility _backtraceUtility = backtraceUtility ?? throw new ArgumentNullException(nameof(backtraceUtility));


#if !DEBUG
    private DiscordRolesOptions _discordRolesSettings => _discordRolesOptions.CurrentValue;
#endif

    /// <summary>
    /// Invoke the handler.
    /// </summary>
    /// <param name="command">The <see cref="ICommandInfo"/>.</param>
    /// <param name="context">The <see cref="IInteractionContext"/>.</param>
    /// <param name="result">The <see cref="IResult"/>.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    public async Task Invoke(ICommandInfo command, IInteractionContext context, IResult result)
    {
        if (context.Interaction is not SocketInteraction interaction)
            return;

        var commandName = command.Name;
        var outcome = OutcomeClassifier.FromInteractionResult(result);
        var resultName = result.Error?.ToString() ?? "success";
        var durationMs = InteractionExecutionTracker.ElapsedMilliseconds(interaction);
        LogCompletion(
            _logger,
            result.IsSuccess ? LogLevel.Information : LogLevel.Warning,
            commandName,
            resultName,
            outcome,
            interaction.User.Id,
            interaction.Channel.Id,
            context.Guild?.Id);
        OnInteraction.LogCompletion(
            _logger,
            commandName,
            interaction.Type.ToString(),
            outcome,
            interaction.User.Id,
            interaction.Channel.Id,
            context.Guild?.Id,
            durationMs);

        InteractionExecutionTracker.Complete(interaction, outcome);

        if (!result.IsSuccess)
        {
            if (result.Error == InteractionCommandError.UnknownCommand) return;

            if (result is not ExecuteResult executeResult)
            {
                await interaction.FollowupAsync(result.ErrorReason);

                return;
            }

            var ex = executeResult.Exception;

            if (ex is InteractionException interactionException)
                ex = interactionException.InnerException;

            // Check if it is a Missing Permissions exception from Discord.
            if (ex is Discord.Net.HttpException httpException)
            {
                _logger.LogWarning(
                    httpException,
                    "Got a discord HTTP exception when executing command {command_name}",
                    commandName);

                return;
            }

            if (ex is not ApplicationException)
                _backtraceUtility.UploadException(ex);

            var exceptionId = Guid.NewGuid();

            switch (ex)
            {
                case ApplicationException _:
                    _logger.LogWarning(ex, "Application threw an exception while executing command {command_name}", commandName);

                    await interaction.FollowupAsync(
                        text: ex.Message
                    );

                    return;
            }

            _logger.LogError(
                ex,
                "[EID-{exception_id}] An unexpected error occurred",
                exceptionId);

#if DEBUG
            var detail = ex.ToString();
            if (detail.Length > EmbedBuilder.MaxDescriptionLength)
            {
                await interaction.FollowupWithFileAsync(
                    fileStream: new MemoryStream(Encoding.UTF8.GetBytes(detail)),
                    fileName: $"{exceptionId}.txt",
                    text: UnhandledExceptionOccurredFromCommand
                );

                return;
            }

            await interaction.FollowupAsync(
                UnhandledExceptionOccurredFromCommand,
                embed: new EmbedBuilder().WithDescription($"```\n{ex}\n```").Build()
            );

            return;
#else

            await interaction.FollowupAsync(
                $"An unexpected Exception has occurred. Exception ID: {exceptionId}, send this ID to " +
                $"<@!{_discordRolesSettings.BotOwnerId}>"
            );
#endif
        }
    }

    internal static void LogCompletion(
        ILogger logger,
        LogLevel level,
        string commandName,
        string result,
        string outcome,
        ulong userId,
        ulong channelId,
        ulong? guildId)
        => logger.Log(
            level,
            LogEventCatalog.InteractionExecuted,
            "Interaction command executed {command_name} {command_type} {result} {outcome} {discord_user_id} {discord_channel_id} {discord_guild_id}",
            commandName,
            "interaction",
            result,
            outcome,
            userId,
            channelId,
            guildId);
}
