namespace Grid.Bot.Telemetry;

using Grid.Bot.Metrics;

public static partial class GridBotTelemetry
{
    /// <summary>
    /// The names of the span attributes.
    /// </summary>
    /// <remarks>
    /// Unlike metric labels, span attributes may carry request-specific values such as identifiers.
    /// Never record message content or scripts.
    /// </remarks>
    public static class Tags
    {
        /// <summary>
        /// The outcome, a value from <see cref="MetricOutcomes"/>.
        /// </summary>
        public const string Outcome = "gridbot.outcome";

        /// <summary>
        /// The name of the command.
        /// </summary>
        public const string CommandName = "gridbot.command.name";

        /// <summary>
        /// The kind of command, <c>text</c> or <c>interaction</c>.
        /// </summary>
        public const string CommandType = "gridbot.command.type";

        /// <summary>
        /// The Discord interaction type.
        /// </summary>
        public const string InteractionType = "gridbot.interaction.type";

        /// <summary>
        /// The Discord user identifier.
        /// </summary>
        public const string DiscordUserId = "discord.user.id";

        /// <summary>
        /// The Discord guild identifier.
        /// </summary>
        public const string DiscordGuildId = "discord.guild.id";

        /// <summary>
        /// The Discord channel identifier.
        /// </summary>
        public const string DiscordChannelId = "discord.channel.id";

        /// <summary>
        /// The identifier of the Grid job.
        /// </summary>
        public const string GridJobId = "gridbot.grid.job.id";

        /// <summary>
        /// The reason a Grid job was rejected.
        /// </summary>
        public const string GridJobRejectionReason = "gridbot.grid.job.rejection_reason";

        /// <summary>
        /// Whether a response was sent to an interaction or a message.
        /// </summary>
        public const string RespondTarget = "gridbot.discord.respond.target";

        /// <summary>
        /// The identifier of a script execution.
        /// </summary>
        public const string ScriptExecutionId = "gridbot.script.execution_id";

        /// <summary>
        /// The SHA-256 hash of the normalized script.
        /// </summary>
        public const string ScriptHash = "gridbot.script.hash";
    }
}
