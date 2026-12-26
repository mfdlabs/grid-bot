namespace Grid.Bot;

using System.Threading.Tasks;

/// <summary>
/// Manager for the bot.
/// </summary>
public interface IBotManager
{
    /// <summary>
    /// Start the bot.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    Task StartAsync();

    /// <summary>
    /// Stop the bot.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
    Task StopAsync();
}
