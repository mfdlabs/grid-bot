namespace Grid.ProcessManagement.Core.Tests.Unit.Implementation;

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Xunit;

using Client;
using Grid.Testing;
using Grid.PortManagement;
using ClientSettings.Client;
using Grid.ProcessManagement.Core;

using CoreJob = Grid.ProcessManagement.Core.Job;

/// <summary>
/// Tests core job-manager lifecycle behavior.
/// </summary>
public sealed class JobManagerBaseTests
{
    private sealed class MockJobManager : JobManagerBase
    {
        public int ExitedCallbackCount { get; private set; }

        public MockJobManager(
            Microsoft.Extensions.Logging.ILogger logger,
            IJobManagerSettings settings,
            IPortAllocator portAllocator,
            IClientSettingsClient clientSettingsClient,
            ResourceAllocationTracker tracker)
            : base(logger, settings, portAllocator, clientSettingsClient, tracker)
        {
        }

        public MockJobManager(
            Microsoft.Extensions.Logging.ILogger logger,
            IJobManagerSettings settings,
            IPortAllocator portAllocator,
            IClientSettingsClient clientSettingsClient,
            ISettingsFileWriter settingsFileWriter,
            ResourceAllocationTracker tracker)
            : base(logger, settings, portAllocator, clientSettingsClient, settingsFileWriter, tracker)
        {
        }

        public void SetIdentity(string version, string applicationName, string bucketName)
        {
            GridServerVersion = version;
            ApplicationName = applicationName;
            BucketName = bucketName;
        }

        public void CheckReady() => CheckForGridServerReady();
        public bool UpdateApplicationSettings(string applicationName, string bucketName)
            => UpdateGridServerApplicationSettings(applicationName, bucketName);

        public override int GetInstanceCount() => 0;
        public override string GetGridServerInstanceId(string jobId) => jobId;
        public override bool UpdateGridServerInstance(GridServerResourceJob job) => true;
        protected override string GetLatestGridServerVersion() => "1.0";
        protected override bool OnGridServerVersionChange(string newGridServerVersion, bool isStartup) => true;
        protected override IGridServerInstance CreateNewGridServerInstance(int port)
            => new MockGridServerInstance(port.ToString(), "1.0");
        protected override IReadOnlyCollection<GameJob> FindUnexpectedExitGameJobs()
            => Array.Empty<GameJob>();
        protected override ISet<string> GetRunningActiveJobNames()
            => new HashSet<string>();
        protected override IReadOnlyCollection<IUnmanagedGridServerInstance> GetRunningGridServerInstances()
            => Array.Empty<IUnmanagedGridServerInstance>();
        protected override IGridServerInstance RecoverGridServerInstance(IUnmanagedGridServerInstance unmanagedInstance)
            => new MockGridServerInstance(unmanagedInstance.Id, "1.0");
        protected override void OnGetJobInstanceHasExited() => ExitedCallbackCount++;
    }

    private sealed class MockGridServerInstance : IGridServerInstance
    {
        public string Id { get; }
        public string Name => "mock";
        public bool HasExited { get; set; }
        public bool Exited
        {
            get => HasExited;
            set => HasExited = value;
        }
        public DateTime ExpirationTime { get; set; }
        public int UseCount { get; set; }
        public double MaximumCores { get; set; }
        public long MaximumThreads { get; set; }
        public long MaximumMemoryInMegabytes { get; set; }
        public int Port { get; set; } = 45000;
        public string Version { get; }
        public string ApplicationName => "app";
        public string BucketName => "bucket";

        public MockGridServerInstance(string id, string version)
        {
            Id = id;
            Version = version;
        }

        public GridServerServiceSoap GetSoapInterface(int timeoutInMilliseconds) => null;
        public bool Start() => true;
        public void Dispose()
        {
        }
        public void WaitForServiceToBecomeAvailable(bool forceTry, System.Diagnostics.Stopwatch stopwatch)
        {
        }
        public void UpdateResourceLimits(double maximumCores, long maximumThreads, long maximumMemoryInMegabytes)
        {
            MaximumCores = maximumCores;
            MaximumThreads = maximumThreads;
            MaximumMemoryInMegabytes = maximumMemoryInMegabytes;
        }
    }

    private sealed class MockJobManagerSettings : IJobManagerSettings
    {
        public int MaxInstanceReuses => 3;
        public int? MaxGridServerInstances => 10;
        public int PopulateReadyGridServerInstanceThreads => 1;
        public int ReadyInstancesToKeepInReserve => 1;
        public int GridServerStartAttempts => 3;
        public TimeSpan GridServerWaitForTcpSleepInterval => TimeSpan.Zero;
        public string GridServerSettingsApplicationName => "app";
        public string GridServerSettingsBucketName => "bucket";
        public string GridServerApplicationSettingsFilePath => "settings.json";
        public TimeSpan GridServerApplicationSettingsValidWindow => TimeSpan.FromMinutes(5);
        public int GridServerMaxThreads => 8;
        public bool IsGridServerCpuAllocationCheckEnabled => false;
        public bool IsGridServerThreadsAllocationCheckEnabled => false;
        public bool IsGridServerMemoryAllocationCheckEnabled => false;
        public double GridServerCpuOverAllocationRatio => 1;
        public double GridServerThreadsOverAllocationRatio => 1;
        public double GridServerMemoryOverAllocationRatio => 1;
    }

    private sealed class MockPortAllocator : IPortAllocator
    {
        public int FindNextAvailablePort() => 45000;
        public void RemovePortFromCacheIfExists(int port)
        {
        }
    }

    private sealed class MockClientSettingsClient : IClientSettingsClient
    {
        public ClientApplicationSettingsResponse GetRccOnlyClientApplicationSettings(string applicationName, string bucketName)
            => new()
            {
                ApplicationSettings = new Dictionary<string, object>
                {
                    ["Test"] = "Value"
                }
            };
        public Task<ClientApplicationSettingsResponse> GetRccOnlyClientApplicationSettingsAsync(string applicationName, string bucketName)
            => Task.FromResult(GetRccOnlyClientApplicationSettings(applicationName, bucketName));
        public Task<ClientApplicationSettingsResponse> GetRccOnlyClientApplicationSettingsAsync(
            string applicationName,
            string bucketName,
            CancellationToken cancellationToken)
            => Task.FromResult(GetRccOnlyClientApplicationSettings(applicationName, bucketName));
    }

    private sealed class MockSettingsFileWriter : ISettingsFileWriter
    {
        public bool WriteSettingsFile(string filePath, ClientApplicationSettingsResponse rccApplicationSettings)
            => rccApplicationSettings?.ApplicationSettings?.Count > 0;
    }

    /// <summary>
    /// Verifies constructor dependencies are required.
    /// </summary>
    [Fact]
    public void ConstructorRejectsNullDependencies()
    {
        var settings = new MockJobManagerSettings();
        var port = new MockPortAllocator();
        var client = new MockClientSettingsClient();
        var tracker = new ResourceAllocationTracker();

        Assert.Throws<ArgumentNullException>(() =>
            new MockJobManager(null, settings, port, client, tracker));
        Assert.Throws<ArgumentNullException>(() =>
            new MockJobManager(new CapturingLogger(), null, port, client, tracker));
        Assert.Throws<ArgumentNullException>(() =>
            new MockJobManager(new CapturingLogger(), settings, null, client, tracker));
        Assert.Throws<ArgumentNullException>(() =>
            new MockJobManager(new CapturingLogger(), settings, port, null, tracker));
        Assert.Throws<ArgumentNullException>(() =>
            new MockJobManager(new CapturingLogger(), settings, port, client, null, null));
    }

    /// <summary>
    /// Verifies active-job counts and identity helpers.
    /// </summary>
    [Fact]
    public void ActiveJobHelpersReturnCurrentState()
    {
        var manager = CreateManager();
        var job = new CoreJob("job-1");
        var instance = new MockGridServerInstance("instance-1", "grid-1");

        manager.AddOrUpdateActiveJob(job, instance);

        Assert.Equal(1, manager.GetActiveJobsCount());
        Assert.Equal(0, manager.GetReadyInstanceCount());
        Assert.Empty(manager.GetAllRunningJobIds());
    }

    /// <summary>
    /// Verifies lease renewal extends an active instance expiration.
    /// </summary>
    [Fact]
    public void RenewLeaseExtendsActiveInstanceExpiration()
    {
        var manager = CreateManager();
        var job = new CoreJob("job-1");
        var instance = new MockGridServerInstance("instance-1", "1.0");
        instance.ExpirationTime = DateTime.UtcNow;
        manager.AddOrUpdateActiveJob(job, instance);

        manager.RenewLease(job, 60);

        Assert.True(instance.ExpirationTime > DateTime.UtcNow.AddSeconds(59));
    }

    /// <summary>
    /// Verifies exited and missing jobs are rejected.
    /// </summary>
    [Fact]
    public void GetJobRejectsMissingAndExitedJobs()
    {
        var manager = CreateManager();

        Assert.Throws<Exception>(() => manager.GetJob(new CoreJob("missing")));

        var exitedJob = new CoreJob("exited");
        manager.AddOrUpdateActiveJob(exitedJob, new MockGridServerInstance("instance", "1.0") { Exited = true });

        Assert.Throws<Exception>(() => manager.GetJob(exitedJob));
        Assert.Equal(0, manager.GetActiveJobsCount());
        Assert.Equal(1, manager.ExitedCallbackCount);
    }

    /// <summary>
    /// Verifies no-ready-instance jobs return a rejection reason.
    /// </summary>
    [Fact]
    public void NewJobReturnsNoReadyInstanceWithoutReadyPool()
    {
        var manager = CreateManager();
        Assert.True(manager.UpdateApplicationSettings("app", "bucket"));

        var result = manager.NewJob(new CoreJob("job"), 30);

        Assert.Null(result.soapInterface);
        Assert.Null(result.instance);
        Assert.Equal(JobRejectionReason.NoReadyInstance, result.rejectionReason);
    }

    /// <summary>
    /// Verifies dispatch excludes exited instances.
    /// </summary>
    [Fact]
    public void DispatchRequestExcludesExitedInstances()
    {
        var manager = CreateManager();
        manager.AddOrUpdateActiveJob(new CoreJob("active"), new MockGridServerInstance("active", "1.0"));
        manager.AddOrUpdateActiveJob(new CoreJob("exited"), new MockGridServerInstance("exited", "1.0") { Exited = true });
        var dispatched = 0;

        manager.DispatchRequestToAllActiveJobs(_ => dispatched++);

        Assert.Equal(1, dispatched);
    }

    /// <summary>
    /// Verifies recycle close puts a matching instance in the ready pool.
    /// </summary>
    [Fact]
    public void CloseJobRecyclesMatchingVersion()
    {
        var manager = CreateManager();
        manager.SetIdentity("1.0", "app", "bucket");
        var job = new CoreJob("job");
        var instance = new MockGridServerInstance("instance", "1.0");
        manager.AddOrUpdateActiveJob(job, instance);

        manager.CloseJob(job, true);

        Assert.Equal(0, manager.GetActiveJobsCount());
        Assert.Equal(1, manager.GetReadyInstanceCount());
        Assert.Equal(1, instance.UseCount);
    }

    /// <summary>
    /// Verifies missing readiness identity is rejected.
    /// </summary>
    [Fact]
    public void CheckForGridServerReadyRejectsMissingIdentity()
    {
        Assert.Throws<Exception>(() => CreateManager().CheckReady());
    }

    private static MockJobManager CreateManager()
        => new(
            new CapturingLogger(),
            new MockJobManagerSettings(),
            new MockPortAllocator(),
            new MockClientSettingsClient(),
            new MockSettingsFileWriter(),
            new ResourceAllocationTracker());
}
