namespace Grid.Diagnostics.Tests.Unit;

using System;

using Xunit;
using Microsoft.Extensions.Logging;

using Grid.Testing;
using Grid.Diagnostics;

/// <summary>
/// Tests server diagnostic discovery helpers.
/// </summary>
public sealed class ServerInfoTests
{
    private sealed class MockServerInfoProvider : IServerInfoProvider
    {
        private readonly string _KernelVersion;
        private readonly float _TotalMemory;
        private readonly float _AvailableMemory;
        private readonly int _PhysicalCoreCount;

        public MockServerInfoProvider(
            string kernelVersion,
            float totalMemory,
            float availableMemory,
            int physicalCoreCount)
        {
            _KernelVersion = kernelVersion;
            _TotalMemory = totalMemory;
            _AvailableMemory = availableMemory;
            _PhysicalCoreCount = physicalCoreCount;
        }

        public string GetKernelVersion(ILogger logger)
            => _KernelVersion;

        public float GetTotalPhysicalMemoryInGigabytes(ILogger logger)
            => _TotalMemory;

        public float GetAvailablePhysicalMemoryInGigabytes(ILogger logger)
            => _AvailableMemory;

        public int GetPhysicalCoreCount(ILogger logger)
            => _PhysicalCoreCount;
    }

    /// <summary>
    /// Verifies server information contains logical core and machine resource values.
    /// </summary>
    [Fact]
    public void GetInstanceUsesLinuxMockProviderValues()
    {
        var provider = new MockServerInfoProvider(
            "linux-6.8",
            32,
            24,
            12);

        var info = ServerInfo.GetInstance(provider);

        Assert.True(info.LogicalCoreCount >= 1);
        Assert.Equal(12, info.PhysicalCoreCount);
        Assert.Equal(32, info.TotalPhysicalMemoryInGigabytes);
        Assert.Equal("linux-6.8", info.KernelVersion);
    }

    /// <summary>
    /// Verifies Windows mock provider values are preserved.
    /// </summary>
    [Fact]
    public void GetInstanceUsesWindowsMockProviderValues()
    {
        var provider = new MockServerInfoProvider(
            "windows-10.0",
            64,
            48,
            16);

        var info = ServerInfo.GetInstance(provider);

        Assert.Equal(16, info.PhysicalCoreCount);
        Assert.Equal(64, info.TotalPhysicalMemoryInGigabytes);
        Assert.Equal("windows-10.0", info.KernelVersion);
    }

    /// <summary>
    /// Verifies Linux meminfo values are parsed with invariant semantics.
    /// </summary>
    [Fact]
    public void LinuxMemInfoParserReadsKnownValues()
    {
        var lines = new[]
        {
            "MemTotal:       1048576 kB",
            "MemAvailable:    524288 kB"
        };

        Assert.Equal(1, LinuxServerInfoProvider.ParseMemInfoValue("MemTotal", lines));
        Assert.Equal(0.5f, LinuxServerInfoProvider.ParseMemInfoValue("MemAvailable", lines));
    }

    /// <summary>
    /// Verifies the server-info contract can hold diagnostic values.
    /// </summary>
    [Fact]
    public void IServerInfoPropertiesPreserveValues()
    {
        IServerInfo info = new ServerInfo
        {
            LogicalCoreCount = 8,
            PhysicalCoreCount = 4,
            TotalPhysicalMemoryInGigabytes = 16,
            AssemblyVersion = "1.2.3",
            KernelVersion = "test-kernel"
        };

        Assert.Equal(8, info.LogicalCoreCount);
        Assert.Equal(4, info.PhysicalCoreCount);
        Assert.Equal(16, info.TotalPhysicalMemoryInGigabytes);
        Assert.Equal("1.2.3", info.AssemblyVersion);
        Assert.Equal("test-kernel", info.KernelVersion);
    }

}
