namespace Grid.Bot.Utility;

/// <summary>
/// Represents the reason for removal.
/// </summary>
public enum RemovalReason
{
    /// <summary>
    /// The element expired.
    /// </summary>
    Expired,

    /// <summary>
    /// The element was explicitly removed.
    /// </summary>
    ExplicitlyRemoved
}
