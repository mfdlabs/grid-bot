namespace Grid.Bot.Commands;

using System;

/// <summary>
/// Exception thrown when rbx-thumbnails returns a state that is not pending or completed.
/// </summary>
/// <remarks>
/// Construct a new instance of <see cref="ThumbnailResponseException"/>.
/// </remarks>
/// <param name="state">The <see cref="ThumbnailResponseState"/>.</param>
/// <param name="message">The message.</param>
/// <param name="innerException">The inner <see cref="Exception"/>.</param>
public class ThumbnailResponseException(ThumbnailResponseState state, string message, Exception innerException = null) : Exception(message, innerException)
{
    /// <summary>
    /// Gets the <see cref="ThumbnailResponseState"/>.
    /// </summary>
    public ThumbnailResponseState State { get; } = state;

    /// <inheritdoc cref="Exception.Message"/>
    public override string Message => $"The thumbnail response state was '{State}' and the message was '{base.Message}'";
}
