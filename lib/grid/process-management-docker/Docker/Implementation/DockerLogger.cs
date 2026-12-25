using Docker.DotNet.Models;

namespace Grid.ProcessManagement.Docker;

using System;

using Microsoft.Extensions.Logging;

/// <summary>
/// Represents an <see cref="ILogger"/> wrapper.
/// </summary>
public class DockerLogger : IProgress<JSONMessage>
{
    private readonly ILogger _Logger;

    /// <summary>
    /// Construct a new instance of <see cref="DockerLogger"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    public DockerLogger(ILogger logger)
    {
        _Logger = logger;
    }

    /// <inheritdoc cref="IProgress{T}.Report(T)"/>
    public void Report(JSONMessage value)
    {
        _Logger.LogDebug(
            "Docker progress event; status={status}, progress_message_length={progress_message_length}",
            value.Status,
            value.ProgressMessage?.Length ?? 0);
    }
}
