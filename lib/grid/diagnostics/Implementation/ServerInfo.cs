namespace Grid.Diagnostics;

using System;
using System.Reflection;

using Microsoft.Extensions.Logging;

/// <summary>
/// Model for server info.
/// </summary>
public class ServerInfo : IServerInfo
{
    private static readonly IServerInfoProvider _Provider = CreateProvider();

    /// <summary>
    /// The logical core count for the host machine.
    /// </summary>
    public int LogicalCoreCount { get; set; }

    /// <summary>
    /// The physical core count for the host machine.
    /// </summary>
    public int PhysicalCoreCount { get; set; }

    /// <summary>
    /// The physical memory in GiB.
    /// </summary>
    public float TotalPhysicalMemoryInGigabytes { get; set; }

    /// <summary>
    /// The assembly version.
    /// </summary>
    public string AssemblyVersion { get; set; }

    /// <summary>
    /// The kernel version.
    /// </summary>
    public string KernelVersion { get; set; }

    /// <summary>
    /// Gets a static instance of <see cref="ServerInfo"/>.
    /// </summary>
    /// <returns>The <see cref="ServerInfo"/>.</returns>
    public static ServerInfo GetInstance()
        => GetInstance(_Provider);

    /// <summary>
    /// Gets the kernel version depending on the operating system.
    /// </summary>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The kernel version.</returns>
    public static string GetKernelVersion(ILogger logger = null)
        => _Provider.GetKernelVersion(logger);

    /// <summary>
    /// Gets the total physical memory in GB depending on the operating system.
    /// </summary>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The total physical memory.</returns>
    public static float GetTotalPhysicalMemoryInGigabytes(ILogger logger = null)
        => _Provider.GetTotalPhysicalMemoryInGigabytes(logger);

    /// <summary>
    /// Gets the available physical memory in GB depending on the operating system.
    /// </summary>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The available physical memory.</returns>
    public static float GetAvailablePhysicalMemoryInGigabytes(ILogger logger = null)
        => _Provider.GetAvailablePhysicalMemoryInGigabytes(logger);

    /// <summary>
    /// Gets the physical core count depending on the operating system.
    /// </summary>
    /// <param name="logger">An <see cref="ILogger"/> to pass in.</param>
    /// <returns>The physical core count of the server.</returns>
    public static int GetPhysicalCoreCount(ILogger logger = null)
        => _Provider.GetPhysicalCoreCount(logger);

    /// <summary>
    /// Gets a server-info instance using the specified provider.
    /// </summary>
    /// <param name="provider">The server-info provider.</param>
    /// <param name="logger">An optional logger.</param>
    /// <returns>The server-info instance.</returns>
    internal static ServerInfo GetInstance(IServerInfoProvider provider, ILogger logger = null)
    {
        return new ServerInfo
        {
            AssemblyVersion = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(),
            LogicalCoreCount = Environment.ProcessorCount,
            PhysicalCoreCount = provider.GetPhysicalCoreCount(logger),
            TotalPhysicalMemoryInGigabytes = provider.GetTotalPhysicalMemoryInGigabytes(logger),
            KernelVersion = provider.GetKernelVersion(logger)
        };
    }

    private static IServerInfoProvider CreateProvider()
    {
        if (OperatingSystem.IsWindows())
            return new WindowsServerInfoProvider();

        return new LinuxServerInfoProvider();
    }
}
