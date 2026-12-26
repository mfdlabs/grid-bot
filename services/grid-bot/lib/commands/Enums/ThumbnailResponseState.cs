namespace Grid.Bot.Commands;

/// <summary>
/// Represents the possible states of a thumbnail response.
/// </summary>
public enum ThumbnailResponseState
{
    /// <summary>
    /// Indicates that an error occurred while processing the thumbnail response.
    /// </summary>
    Error = 0,

    /// <summary>
    /// Indicates that the thumbnail response has been completed successfully.
    /// </summary>
    Completed = 1,

    /// <summary>
    /// Indicates that the thumbnail response is currently under review.
    /// </summary>
    InReview = 2,

    /// <summary>
    /// Indicates that the thumbnail response is currently pending.
    /// </summary>
    Pending = 3,

    /// <summary>
    /// Indicates that the thumbnail response is currently blocked.
    /// </summary>
    Blocked = 4,

    /// <summary>
    /// Indicates that the thumbnail response is temporarily unavailable.
    /// </summary>
    TemporarilyUnavailable = 5,
}