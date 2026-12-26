namespace Grid.Bot.Events;

using System;
using System.Collections.Generic;

using Discord.WebSocket;

using Extensions;

/// <summary>
/// Implementation of <see cref="IPerUserContextLoggerFactory"/>.
/// </summary>
/// <param name="discordClient">The <see cref="DiscordShardedClient"/>.</param>
/// <exception cref="ArgumentNullException"><paramref name="discordClient"/> cannot be null.</exception>
/// <seealso cref="IPerUserContextLoggerFactory"/>
public class PerUserContextLoggerFactory(DiscordShardedClient discordClient) : IPerUserContextLoggerFactory
{
    private readonly DiscordShardedClient _discordClient = discordClient ?? throw new ArgumentNullException(nameof(discordClient));

    /// <inheritdoc cref="IPerUserContextLoggerFactory.CreateContext(SocketInteraction)"/>
    public IReadOnlyDictionary<string, object> CreateContext(SocketInteraction interaction)
    {
        var guild = interaction.GetGuildAsync(_discordClient).GetAwaiter().GetResult();

        return new Dictionary<string, object>
        {
            ["discord_user_id"] = interaction.User.Id,
            ["discord_username"] = interaction.User.Username,
            ["discord_user"] = interaction.User.ToString(),
            ["discord_channel_id"] = interaction.Channel?.Id ?? 0,
            ["discord_channel"] = interaction.GetChannelAsString(),
            ["discord_guild_id"] = guild?.Id ?? 0,
            ["discord_guild"] = guild?.ToString() ?? "direct_message"
        };
    }

    /// <inheritdoc cref="IPerUserContextLoggerFactory.CreateContext(SocketMessage)"/>
    public IReadOnlyDictionary<string, object> CreateContext(SocketMessage message)
    {
        var guild = (message.Channel as SocketGuildChannel)?.Guild;

        return new Dictionary<string, object>
        {
            ["discord_user_id"] = message.Author.Id,
            ["discord_username"] = message.Author.Username,
            ["discord_user"] = message.Author.ToString(),
            ["discord_channel_id"] = message.Channel.Id,
            ["discord_channel"] = message.Channel.ToString(),
            ["discord_guild_id"] = guild?.Id ?? 0,
            ["discord_guild"] = guild?.ToString() ?? "direct_message"
        };
    }
}
