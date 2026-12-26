namespace Grid.Diagnostics;

using Microsoft.Extensions.Logging;

/// <summary>
/// Provides OS-specific server diagnostic values.
/// </summary>
internal interface IServerInfoProvider
{
    /// <summary>
    /// Gets the kernel version.
    /// </summary>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The kernel version.</returns>
    string GetKernelVersion(ILogger logger);

    /// <summary>
    /// Gets the total physical memory in GiB.
    /// </summary>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The total physical memory.</returns>
    float GetTotalPhysicalMemoryInGigabytes(ILogger logger);

    /// <summary>
    /// Gets the available physical memory in GiB.
    /// </summary>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The available physical memory.</returns>
    float GetAvailablePhysicalMemoryInGigabytes(ILogger logger);

    /// <summary>
    /// Gets the physical core count.
    /// </summary>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The physical core count.</returns>
    int GetPhysicalCoreCount(ILogger logger);
}
