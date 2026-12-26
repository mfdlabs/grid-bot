namespace Grid.Bot.Telemetry;

public static partial class GridBotTelemetry
{
    /// <summary>
    /// The names of the spans.
    /// </summary>
    public static class Spans
    {
        /// <summary>
        /// A text command, from dispatch to completion.
        /// </summary>
        public const string Command = "command.execute";

        /// <summary>
        /// An interaction, from dispatch to completion.
        /// </summary>
        public const string Interaction = "interaction.execute";

        /// <summary>
        /// A script execution request.
        /// </summary>
        public const string Script = "script.execute";

        /// <summary>
        /// Logging a script.
        /// </summary>
        public const string ScriptLog = "script.log";

        /// <summary>
        /// A render request.
        /// </summary>
        public const string Render = "render.execute";

        /// <summary>
        /// Acquiring a Grid job, including waiting for a ready instance.
        /// </summary>
        public const string GridJobAcquire = "grid.job.acquire";

        /// <summary>
        /// Executing a job on the Grid server over SOAP.
        /// </summary>
        public const string GridSoapExecute = "grid.soap.execute";

        /// <summary>
        /// Sending a response to Discord.
        /// </summary>
        public const string DiscordRespond = "discord.respond";

        /// <summary>
        /// Refreshing the client settings.
        /// </summary>
        public const string ClientSettingsRefresh = "client_settings.refresh";
    }
}
