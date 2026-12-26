namespace Grid.Bot.Extensions;

using System.Threading.Tasks;

using Discord;
using Discord.WebSocket;

/// <summary>
/// Extension methods for <see cref="SocketInteraction" />
/// </summary>
public static class SocketInteractionExtensions
{
    /// <summary>
    /// Gets the <see cref="ISocketMessageChannel" /> from the <see cref="SocketInteraction" />, taking private threads into consideration.
    /// </summary>
    /// <param name="interaction">The current <see cref="SocketInteraction" /></param>
    /// <returns>An <see cref="ISocketMessageChannel" /></returns>
    public static IMessageChannel GetChannel(this SocketInteraction interaction) 
        => interaction.Channel ?? interaction.InteractionChannel;

    /// <summary>
    /// Gets the channel from the <see cref="SocketInteraction" />, taking private threads into consideration.
    /// </summary>
    /// <param name="interaction">The current <see cref="SocketInteraction"/></param>
    /// <returns>A string version of either <see cref="ISocketMessageChannel"/> or <see cref="IMessageChannel"/></returns>
    public static string GetChannelAsString(this SocketInteraction interaction) 
        => interaction.GetChannel().ToString();

    /// <summary>
    /// Gets an <see cref="IGuild"/> for a specific <see cref="SocketInteraction"/>, taking private threads into consideration.
    /// </summary>
    /// <param name="interaction">The current <see cref="SocketInteraction"/></param>
    /// <param name="client">The current <see cref="IDiscordClient"/></param>
    /// <returns>An <see cref="IGuild"/> if found, otherwise <c>null</c>.</returns>
    public static async Task<IGuild> GetGuildAsync(this SocketInteraction interaction, IDiscordClient client)
    {
        if (interaction.GuildId == null) return null;

        if (interaction.Channel is SocketGuildChannel guildChannel)
            return guildChannel.Guild;

        return await client.GetGuildAsync(interaction.GuildId.Value).ConfigureAwait(false);
    }
}