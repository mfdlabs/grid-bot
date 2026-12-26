namespace Grid.ProcessManagement.Core.Tests.Unit.Implementation;

using System;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;

using Xunit;

using Grid.Testing;
using Grid.ProcessManagement.Core;

/// <summary>
/// Tests Grid Server instance base behavior.
/// </summary>
public sealed class GridServerInstanceBaseTests
{
    private sealed class MockGridServerInstance : GridServerInstanceBase
    {
        public bool Exited { get; set; }
        public override string Id => "mock-instance";
        public override string Name => "mock";
        public override bool HasExited => Exited;

        public MockGridServerInstance(
            Microsoft.Extensions.Logging.ILogger logger,
            string version,
            int port,
            IJobManagerSettings settings,
            string applicationName,
            string bucketName)
            : base(logger, version, port, settings, applicationName, bucketName)
        {
        }

        public override bool Start() => true;
        public override void Dispose()
        {
        }
    }

    private sealed class MockJobManagerSettings : IJobManagerSettings
    {
        public int MaxInstanceReuses => 3;
        public int? MaxGridServerInstances => 10;
        public int PopulateReadyGridServerInstanceThreads => 1;
        public int ReadyInstancesToKeepInReserve => 1;
        public int GridServerStartAttempts { get; set; } = 3;
        public TimeSpan GridServerWaitForTcpSleepInterval { get; set; } = TimeSpan.FromMilliseconds(10);
        public string GridServerSettingsApplicationName => "app";
        public string GridServerSettingsBucketName => "bucket";
        public string GridServerApplicationSettingsFilePath => "settings.json";
        public TimeSpan GridServerApplicationSettingsValidWindow => TimeSpan.FromMinutes(5);
        public int GridServerMaxThreads => 8;
        public bool IsGridServerCpuAllocationCheckEnabled => true;
        public bool IsGridServerThreadsAllocationCheckEnabled => true;
        public bool IsGridServerMemoryAllocationCheckEnabled => true;
        public double GridServerCpuOverAllocationRatio => 1;
        public double GridServerThreadsOverAllocationRatio => 1;
        public double GridServerMemoryOverAllocationRatio => 1;
    }

    /// <summary>
    /// Verifies instance metadata and resource limits are preserved.
    /// </summary>
    [Fact]
    public void ConstructorAndUpdateResourceLimitsPreserveValues()
    {
        var settings = new MockJobManagerSettings();
        var instance = new MockGridServerInstance(
            new CapturingLogger(),
            "1.2.3",
            45100,
            settings,
            "app",
            "bucket");

        Assert.Equal("1.2.3", instance.Version);
        Assert.Equal(45100, instance.Port);
        Assert.Equal("app", instance.ApplicationName);
        Assert.Equal("bucket", instance.BucketName);

        instance.UpdateResourceLimits(2.5, 8, 1024);

        Assert.Equal(2.5, instance.MaximumCores);
        Assert.Equal(8, instance.MaximumThreads);
        Assert.Equal(1024, instance.MaximumMemoryInMegabytes);
    }

    /// <summary>
    /// Verifies the SOAP endpoint uses the instance port.
    /// </summary>
    [Fact]
    public void GetSoapInterfaceReturnsClientForInstancePort()
    {
        var instance = CreateInstance(45101);

        using var soap = instance.GetSoapInterface(1000);

        Assert.NotNull(soap);
    }

    /// <summary>
    /// Verifies readiness succeeds once the TCP endpoint accepts connections.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async System.Threading.Tasks.Task WaitForServiceToBecomeAvailableReturnsWhenPortAcceptsConnections()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var instance = CreateInstance(port);
        var accept = listener.AcceptTcpClientAsync();

        instance.WaitForServiceToBecomeAvailable(true, Stopwatch.StartNew());

        Assert.NotNull(await accept);
    }

    /// <summary>
    /// Verifies readiness rejects an exited instance before connecting.
    /// </summary>
    [Fact]
    public void WaitForServiceToBecomeAvailableRejectsExitedInstance()
    {
        var instance = CreateInstance(45102);
        instance.Exited = true;

        Assert.Throws<Exception>(() =>
            instance.WaitForServiceToBecomeAvailable(false, Stopwatch.StartNew()));
    }

    private static MockGridServerInstance CreateInstance(int port)
        => new(
            new CapturingLogger(),
            "1.2.3",
            port,
            new MockJobManagerSettings(),
            "app",
            "bucket");
}
