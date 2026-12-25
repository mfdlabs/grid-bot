namespace Grid.ProcessManagement;

using Microsoft.Extensions.Logging;

using Core;

/// <summary>
/// Represents the <see cref="IUnmanagedGridServerInstance"/> implementation for Grid Server Docker containers.
/// </summary>
public sealed class UnmanagedGridServerProcess : IUnmanagedGridServerInstance
{
    private readonly ILogger _Logger;

    /// <inheritdoc cref="IUnmanagedGridServerInstance.Id"/>
    public string Id => Process.RawProcess.Id.ToString();

    /// <summary>
    /// The container.
    /// </summary>
    public IRawGridServerProcess Process { get; }

    /// <summary>
    /// Contruct a new instance of <see cref="UnmanagedGridServerProcess"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    /// <param name="process">The <see cref="IRawGridServerProcess"/></param>
    public UnmanagedGridServerProcess(ILogger logger, IRawGridServerProcess process)
    {
        _Logger = logger;

        Process = process;
    }

    /// <inheritdoc cref="IUnmanagedGridServerInstance.Kill"/>
    public void Kill()
    {
        _Logger?.LogInformation(
            "Killing unmanaged grid server process; process_id={process_id}",
            Process.RawProcess.Id);
        _Logger?.LogDebug(
            "Attempting to kill unmanaged grid server process; process_id={process_id}",
            Process.RawProcess.Id);

        Process.Kill();
    }
}
