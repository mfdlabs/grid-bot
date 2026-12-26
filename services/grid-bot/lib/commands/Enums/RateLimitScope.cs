namespace Grid.Bot.Commands;

/// <summary>
/// The scope of a rate limit that rejected a call.
/// </summary>
public enum RateLimitScope
{
    /// <summary>
    /// The call was allowed.
    /// </summary>
    None,

    /// <summary>
    /// The global limit rejected the call.
    /// </summary>
    Global,

    /// <summary>
    /// The per-user limit rejected the call.
    /// </summary>
    PerUser,
}
