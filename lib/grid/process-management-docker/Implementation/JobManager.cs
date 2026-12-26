using Docker.DotNet;
using Docker.DotNet.Models;

namespace Grid.ProcessManagement.Docker;

using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

using Core;
using Diagnostics;
using PortManagement;
using ClientSettings.Client;

/// <summary>
/// Represents the Docker implementation for <see cref="JobManagerBase"/>
/// </summary>
[SuppressMessage("Style", "GRID006:Match the filename to the type", Justification = "Provides clarity with usage not by file name.")]
public class DockerJobManager : JobManagerBase
{
    private readonly Uri _DockerSocketUri = new("unix:/var/run/docker.sock");
    private readonly Uri _DockerHttpUri = new("http://host.docker.internal:2375");
    private readonly ContainersListParameters _ActiveContainerFilter;
    private readonly IGridServerDockerSettings _GridServerSettings;
    private readonly DockerClient _DockerClient;
    private readonly GridServerDockerAuthority _DockerAuthority;

    /// <summary>
    /// Constructs a new instance of <see cref="DockerJobManager"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    /// <param name="portAllocator">The <see cref="IPortAllocator"/></param>
    /// <param name="gridServerSettings">The <see cref="IGridServerDockerSettings"/></param>
    /// <param name="clientSettingsClient">The <see cref="IClientSettingsClient"/></param>
    /// <param name="serverInfo">The <see cref="IServerInfo"/></param>
    /// <param name="resourceAllocationTracker">The <see cref="ResourceAllocationTracker"/></param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="gridServerSettings"/> cannot be null.
    /// </exception>
    public DockerJobManager(
        ILogger logger,
        IPortAllocator portAllocator,
        IGridServerDockerSettings gridServerSettings,
        IClientSettingsClient clientSettingsClient,
        IServerInfo serverInfo = null,
        ResourceAllocationTracker resourceAllocationTracker = null
    )
        : base(logger, gridServerSettings, portAllocator, clientSettingsClient, resourceAllocationTracker)
    {
        _GridServerSettings = gridServerSettings ?? throw new ArgumentNullException(nameof(gridServerSettings));

        _ActiveContainerFilter = new ContainersListParameters
        {
            Filters = new Dictionary<string, IDictionary<string, bool>>
            {
                ["name"] = new Dictionary<string, bool> { ["/grid-server-.*-gr"] = true },
                ["status"] = new Dictionary<string, bool> { ["running"] = true },
                ["label"] = new Dictionary<string, bool> { [$"{GridServerDockerContainer.ImageNameLabel}={_GridServerSettings.GridServerImageName}"] = true }
            }
        };

        _DockerClient = CreateDockerClient();
        _DockerAuthority = new GridServerDockerAuthority(Logger, _DockerClient, _GridServerSettings, serverInfo ?? ServerInfo.GetInstance());
    }

    /// <inheritdoc cref="JobManagerBase.GetInstanceCount"/>
    public override int GetInstanceCount() => _DockerClient.Containers.ListContainersAsync(_ActiveContainerFilter).Result.Count;

    /// <inheritdoc cref="JobManagerBase.GetGridServerInstanceId(string)"/>
    public override string GetGridServerInstanceId(string jobId)
    {
        ActiveJobs.TryGetValue(new Job(jobId), out var container);
        if (container == null)
            return null;

        return container.Id;
    }

    /// <inheritdoc cref="JobManagerBase.UpdateGridServerInstance(GridServerResourceJob)"/>
    public override bool UpdateGridServerInstance(GridServerResourceJob job)
    {
        try
        {
            _DockerAuthority.UpdateContainerAsync(job);
            if (ActiveJobs.TryGetValue(new Job(job.GameId), out var container))
                container.UpdateResourceLimits(job.MaximumCores, job.MaximumThreads, job.MaximumMemoryInMegabytes);

            return true;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Error in UpdateGridServerInstance");

            return false;
        }
    }

    /// <inheritdoc cref="JobManagerBase.GetRunningActiveJobNames"/>
    protected override ISet<string> GetRunningActiveJobNames()
        => new HashSet<string>(
                (from container in ListRunningContainers()
                 select container.Names[0].Trim('/')).ToList()
           );

    /// <inheritdoc cref="JobManagerBase.GetLatestGridServerVersion"/>
    protected override string GetLatestGridServerVersion() => _GridServerSettings.GridServerImageTag;

    /// <inheritdoc cref="JobManagerBase.OnGridServerVersionChange(string, bool)"/>
    protected override bool OnGridServerVersionChange(string newGridServerVersion, bool isStartup)
    {
        if (!isStartup)
        {
            var delay = Random.Shared.Next((int)_GridServerSettings.MaxDelayBeforeFetchingNewGridServerContainer.TotalMilliseconds);
            Logger.LogInformation("OnGridServerVersionChange. Sleeping before fetching new Grid Server container. Sleep Duration (ms): {delay_ms}.", delay);

            Thread.Sleep(delay);
        }

        Logger.LogInformation("OnGridServerVersionChange. Fetching new Grid Server container.");

        return _DockerAuthority.CreateImageWithRetries(_GridServerSettings.GridServerImageName, newGridServerVersion);
    }

    /// <inheritdoc cref="JobManagerBase.CreateNewGridServerInstance(int)"/>
    protected override IGridServerInstance CreateNewGridServerInstance(int port)
        => new GridServerDockerContainer(Logger, port, GridServerVersion, _GridServerSettings, ApplicationName, BucketName, _DockerAuthority, _GridServerSettings.GridServerImageName);

    /// <inheritdoc cref="JobManagerBase.FindUnexpectedExitGameJobs"/>
    protected override IReadOnlyCollection<GameJob> FindUnexpectedExitGameJobs()
    {
        var containers = ListRunningContainers();
        Logger.LogInformation("FindUnexpectedExitGameJobs. Got {container_count} running containers.", containers.Count);

        var activeJobs = ActiveJobs.Cast<KeyValuePair<Job, GridServerDockerContainer>>().ToArray();
        var jobs = new Dictionary<string, GameJob>();

        foreach (var activeJobKey in activeJobs)
            if (activeJobKey.Key is GameJob job)
                jobs[activeJobKey.Value.ContainerID] = job;

        foreach (var response in containers)
            jobs.Remove(response.ID);

        return jobs.Values;
    }

    /// <inheritdoc cref="JobManagerBase.GetRunningGridServerInstances"/>
    protected override IReadOnlyCollection<IUnmanagedGridServerInstance> GetRunningGridServerInstances()
        => (from container in ListRunningContainers()
            select new UnmanagedGridServerDockerContainer(Logger, _DockerClient, _GridServerSettings, container)).ToArray();

    /// <inheritdoc cref="JobManagerBase.RecoverGridServerInstance(IUnmanagedGridServerInstance)"/>
    protected override IGridServerInstance RecoverGridServerInstance(IUnmanagedGridServerInstance instance)
    {
        if (instance is not UnmanagedGridServerDockerContainer dockerContainer)
            return null;

        if (!dockerContainer.Container.Labels.ContainsKey(GridServerDockerContainer.PortLabel) ||
            !dockerContainer.Container.Labels.ContainsKey(GridServerDockerContainer.GridServerVersionLabel) ||
            dockerContainer.Container.Names.Count < 1)
            return null;

        var containerName = dockerContainer.Container.Names[0].Trim('/');
        var version = dockerContainer.Container.Labels[GridServerDockerContainer.GridServerVersionLabel];
        var tcpPort = Convert.ToInt32(dockerContainer.Container.Labels[GridServerDockerContainer.PortLabel]);
        dockerContainer.Container.Labels.TryGetValue(GridServerDockerContainer.GridServerApplicationNameLabel, out string applicationName);
        dockerContainer.Container.Labels.TryGetValue(GridServerDockerContainer.GridServerBucketNameLabel, out string bucketName);

        var config = _DockerClient.Containers.InspectContainerAsync(instance.Id).Result.HostConfig;
        long maximumMemoryInMegabytes = config.Memory / 1024 / 1024;
        long cpuperiod = config.CPUPeriod;
        long cpuquota = config.CPUQuota;
        double maximumCores = _DockerAuthority.CalculatePhysicalCores(cpuperiod, cpuquota);

        Logger.LogInformation(
            "Found a running GridServer container. Container ID = {container_id} with name {container_name} on TCP port: {tcp_port} with Grid Server Version: {grid_server_version}, applicationName: {application_name}, bucketName: {bucket_name}, maximumCores: {maximum_cores}, maximumMemoryInMegabytes: {maximum_memory_in_megabytes}",
            dockerContainer.Container.ID,
            containerName,
            tcpPort,
            version,
            applicationName,
            bucketName,
            maximumCores,
            maximumMemoryInMegabytes
        );

        return new GridServerDockerContainer(
            Logger,
            tcpPort,
            version,
            _GridServerSettings,
            applicationName,
            bucketName,
            _DockerAuthority,
            containerName
        )
        {
            ContainerID = dockerContainer.Container.ID,
            ContainerName = containerName.Trim('/'),
            MaximumCores = maximumCores,
            MaximumMemoryInMegabytes = maximumMemoryInMegabytes
        };
    }

    /// <inheritdoc cref="JobManagerBase.OnGetJobInstanceHasExited"/>
    protected override void OnGetJobInstanceHasExited()
    {
    }

    private IReadOnlyCollection<ContainerListResponse> ListRunningContainers()
    {
        try
        {
            return _DockerClient.Containers.ListContainersAsync(_ActiveContainerFilter)
                .Result
                .ToList()
                .AsReadOnly();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Docker container listing failed; outcome=empty_result");

            return Array.Empty<ContainerListResponse>();
        }
    }

    private DockerClient CreateDockerClient()
    {
        try
        {
            Logger.LogInformation("Docker connection attempt started; endpoint={endpoint}, transport=socket", _DockerSocketUri);

            var client = new DockerClientConfiguration(_DockerSocketUri).CreateClient();
            var versionResponse = client.System.GetVersionAsync().GetAwaiter().GetResult();

            Logger.LogInformation(
                "Docker connection completed; transport=socket, version={version}, outcome=connected",
                versionResponse.Version);

            return client;
        }
        catch (Exception exc)
        {
            Logger.LogWarning(
                "Docker socket connection failed; endpoint={endpoint}, fallback_endpoint={fallback_endpoint}, error_type={error_type}",
                _DockerSocketUri,
                _DockerHttpUri,
                exc.GetType().Name);

            try
            {
                Logger.LogInformation("Docker connection attempt started; endpoint={endpoint}, transport=http", _DockerHttpUri);

                var client = new DockerClientConfiguration(_DockerHttpUri).CreateClient();
                var versionResponse = client.System.GetVersionAsync().GetAwaiter().GetResult();

                Logger.LogInformation(
                    "Docker connection completed; transport=http, version={version}, outcome=connected",
                    versionResponse.Version);

                return client;
            }
            catch (Exception ex)
            {
                Logger.LogError(
                    ex,
                    "Docker connection failed; socket_endpoint={socket_endpoint}, http_endpoint={http_endpoint}, outcome=unavailable",
                    _DockerSocketUri,
                    _DockerHttpUri);
                throw new Exception($"Unable to connect to Docker socket at {_DockerHttpUri}: {ex}");
            }
        }
    }
}
