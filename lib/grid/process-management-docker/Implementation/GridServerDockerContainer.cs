#if !GRID_SERVER_FOR_WINE

using Docker.DotNet.Models;

namespace Grid.ProcessManagement.Docker;

using System;
using System.Net;
using System.Runtime;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;

using Grid;
using Core;
using Grid.Commands;

/// <summary>
/// Represents the Docker implementation of <see cref="GridServerInstanceBase"/>
/// </summary>
public sealed class GridServerDockerContainer : GridServerInstanceBase
{
    private const string _GridServerLogPath = "/var/log/RCCService";
    private const string _GridServerCachePath = "/opt/roblox/cache/RCCService";
    private const string _GridServerTempPath = "/opt/roblox/tmp/RCCService";
    private const string _GridServerCoreDumpPath = "/var/tmp";
    private const string _DefaultGridServerContainerPortRange = "49152 65535";

    private const int _MillisecondToSecond = 1000;

    private readonly GridServerDockerAuthority _DockerAuthority;
    private readonly IGridServerDockerSettings _GridServerSettings;
    private readonly string _GridServerImageName;
    private readonly string _ApplicationSettingsPath;

    private bool _Disposed;

    /// <summary>
    /// The port label.
    /// </summary>
    public const string PortLabel = "port";

    /// <summary>
    /// The Grid Server version label.
    /// </summary>
    public const string GridServerVersionLabel = "rcc_version";

    /// <summary>
    /// The Grid Server application name label.
    /// </summary>
    public const string GridServerApplicationNameLabel = "rcc_application_name";

    /// <summary>
    /// The Grid Server bucket name label.
    /// </summary>
    public const string GridServerBucketNameLabel = "rcc_bucket_name";

    /// <summary>
    /// The image name label.
    /// </summary>
    public const string ImageNameLabel = "image_name";

    /// <summary>
    /// The Grid Server appdata directory.
    /// </summary>
    public const string GridServerAppDataPath = "/opt/roblox/appdata/RCCService";


    /// <inheritdoc cref="GridServerInstanceBase.HasExited"/>
    public override bool HasExited => _DockerAuthority.HasContainerExited(ContainerName).Result;

    /// <inheritdoc cref="GridServerInstanceBase.Id"/>
    public override string Id => ContainerID;

    /// <inheritdoc cref="GridServerInstanceBase.Name"/>
    public override string Name => ContainerName;

    /// <summary>
    /// The name of the container.
    /// </summary>
    internal string ContainerName { get; set; }

    /// <summary>
    /// The ID of the container.
    /// </summary>
    internal string ContainerID { get; set; }

    /// <summary>
    /// Construct a new instance of <see cref="GridServerDockerContainer"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    /// <param name="port">The port</param>
    /// <param name="version">The version.</param>
    /// <param name="gridServerSettings">The <see cref="IGridServerDockerSettings"/></param>
    /// <param name="applicationName">The Grid Server application name.</param>
    /// <param name="bucketName">The Grid Server bucket name.</param>
    /// <param name="dockerAuthority">The <see cref="GridServerDockerAuthority"/></param>
    /// <param name="gridServerImageName">The Grid Server Service image name.</param>
    /// <exception cref="ArgumentException"><paramref name="port"/> must be > 0</exception>
    internal GridServerDockerContainer(
        ILogger logger,
        int port,
        string version,
        IGridServerDockerSettings gridServerSettings,
        string applicationName,
        string bucketName,
        GridServerDockerAuthority dockerAuthority,
        string gridServerImageName
    )
        : base(logger, version, port, gridServerSettings, applicationName, bucketName)
    {
        if (port < 1) throw new ArgumentException("Port must be > 0", PortLabel);

        _GridServerSettings = gridServerSettings;
        _DockerAuthority = dockerAuthority;
        _GridServerImageName = gridServerImageName;

        if (!string.IsNullOrEmpty(gridServerSettings.GridServerApplicationSettingsFileName))
            _ApplicationSettingsPath = $"{GridServerAppDataPath}/{gridServerSettings.GridServerApplicationSettingsFileName}";

        ContainerName = string.Format("grid-Server-{0}-gr", Guid.NewGuid());

        Logger.LogInformation(
            "Constructing GridServerDockerContainer, container_name={container_name}, port={port}, version={version}",
            ContainerName,
            Port,
            Version
        );
    }

    /// <inheritdoc cref="GridServerInstanceBase.Start"/>
    public override bool Start() => StartAsync().Result;

    private async Task<bool> StartAsync()
    {
        var stopwatch = Stopwatch.StartNew();
        Logger.LogInformation(
            "Grid server container start started; container={container_name}, port={port}, version={version}",
            ContainerName,
            Port,
            Version);

        try
        {
            if (!await _DockerAuthority.CheckImageAsync(_GridServerImageName, Version).ConfigureAwait(false))
            {
                Logger.LogInformation(
                    "Grid server container image pull started; image={image_name}, version={version}",
                    _GridServerImageName,
                    Version);

                await _DockerAuthority.CreateImageAsync(_GridServerImageName, Version).ConfigureAwait(false);
            }

            ContainerID = await _DockerAuthority.CreateContainerAsync(GetCreateContainerParameters()).ConfigureAwait(false);

            Logger.LogInformation(
                "Grid server container created; container={container_name}, id_present={id_present}",
                ContainerName,
                !string.IsNullOrEmpty(ContainerID));

            if (string.IsNullOrEmpty(ContainerID))
            {
                Logger.LogError(
                    "Grid server container start failed; container={container_name}, version={version}, outcome=missing_id",
                    ContainerName,
                    Version);

                return false;
            }

            var started = await _DockerAuthority.StartContainerAsync(ContainerName).ConfigureAwait(false) && WaitForContainerStart();
            Logger.LogInformation(
                "Grid server container start completed; container={container_name}, duration_ms={duration_ms}, outcome={outcome}",
                ContainerName,
                stopwatch.ElapsedMilliseconds,
                started ? "started" : "not_started");

            return started;
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Grid server container start failed; container={container_name}, duration_ms={duration_ms}, outcome=exception",
                ContainerName,
                stopwatch.ElapsedMilliseconds);
            throw;
        }
    }

    private bool WaitForContainerStart()
    {
        var sw = Stopwatch.StartNew();

        try
        {
            WaitForServiceToBecomeAvailable(false, sw);
            InitializeHighAvailability();

            return true;
        }
        catch (Exception ex)
        {
            var format = string.Format(
                "Error waiting for Grid Server Service Service to become available. Container Name: {0}, Version: {1}. Exception: {2}",
                ContainerName,
                Version,
                ex
            );

            Logger.LogError(ex,
                "Error waiting for Grid Server Service Service to become available. Container Name: {container_name}, Version: {version}",
                ContainerName,
                Version);

            throw new Exception(format);
        }
    }

    private void InitializeHighAvailability()
    {
        using var soap = GetSoapInterface(60 * _MillisecondToSecond);

        var command = new ExecuteScriptCommand(
            new("highavailability", new Dictionary<string, object>())
        );
        var job = new Client.Job
        {
            id = Guid.NewGuid().ToString(),
            expirationInSeconds = 10000
        };

        soap.BatchJobEx(job, command);
    }

    private List<Mount> GetContainerMounts()
    {
        var additionalMounts = new List<Mount>();
        foreach (var mount in _GridServerSettings.GridServerAdditionalVolumeMappings)
            additionalMounts.Add(BuildMountFromString(mount));

        var mounts = new List<Mount>()
        {
            new()
            {
                Type = "bind",
                Source = GetSource(_GridServerSettings.GridServerSharedDirectoryLogs),
                ReadOnly = false,
                Target = _GridServerLogPath
            },
            new()
            {
                Type = "bind",
                Source = GetSource(_GridServerSettings.GridServerSharedDirectoryCache),
                ReadOnly = false,
                Target = _GridServerCachePath
            },
            new()
            {
                Type = "bind",
                Source = GetSource(_GridServerSettings.GridServerSharedDirectoryTemp),
                ReadOnly = false,
                Target = _GridServerTempPath
            },
            new()
            {
                Type = "bind",
                Source = GetSource(_GridServerSettings.GridServerSharedDirectoryAppData),
                ReadOnly = false,
                Target = GridServerAppDataPath
            },
            new()
            {
                Type = "bind",
                Source = _GridServerCoreDumpPath,
                ReadOnly = false,
                Target = _GridServerCoreDumpPath
            }
        };

        mounts.AddRange(additionalMounts);

        return mounts;

        string GetSource(string settingsValue) => string.IsNullOrEmpty(_GridServerSettings.MountPathOverride)
            ? settingsValue
            : _GridServerSettings.MountPathOverride;

        Mount BuildMountFromString(string mountString)
        {
            var parts = mountString.Split(':');
            if (parts.Length != 2)
                throw new Exception($"Invalid mount string: {mountString}. Expected format: source:target");

            var isReadOnly = parts.Length >= 3 && parts[2].Equals("ro", StringComparison.OrdinalIgnoreCase);
            
            return new Mount
            {
                Type = "bind",
                Source = parts[0],
                Target = parts[1],
                ReadOnly = isReadOnly
            };
        }
    }

    private List<string> GetEnvironmentVariables()
    {
        var environmentVariables = new List<string>
        {
            $"RCC_PORT={Port}",
            $"RCC_HTTP_ACCESS_KEY={_GridServerSettings.HttpAccessKey}"
        };

        if (_GridServerSettings.GridServerMaxThreads > 0)
            environmentVariables.Add($"MAXIMUM_THREADS={_GridServerSettings.GridServerMaxThreads}");

        int maxMemory = (int)(_GridServerSettings.GridServerMaxMemoryInBytes / 1048576);
        if (maxMemory > 0)
            environmentVariables.Add($"MAXIMUM_MEMORY={maxMemory}");

        if (!string.IsNullOrWhiteSpace(_GridServerSettings.GridServerSettingsKey))
            environmentVariables.Add($"RCC_SETTINGS_KEY={_GridServerSettings.GridServerSettingsKey}");

        if (_GridServerSettings.IsPassUdpPortRangeToGridServerEnabled && _GridServerSettings.GridServerContainerStartingPort != null)
            environmentVariables.Add($"UDP_PORT_LOW={_GridServerSettings.GridServerContainerStartingPort.Value}");

        if (_GridServerSettings.IsPassUdpPortRangeToGridServerEnabled && _GridServerSettings.GridServerContainerEndingPort != null)
            environmentVariables.Add($"UDP_PORT_HIGH={_GridServerSettings.GridServerContainerEndingPort.Value}");

        if (_GridServerSettings.GridServerEnvironmentVariables != null)
            foreach (var environmentVariable in _GridServerSettings.GridServerEnvironmentVariables)
                environmentVariables.Add($"{environmentVariable.Key}={environmentVariable.Value}");

        return environmentVariables;
    }

    private CreateContainerParameters GetCreateContainerParameters()
    {
        if (string.IsNullOrEmpty(_GridServerSettings.HttpAccessKey))
            throw new Exception("Unable to start a new Grid Server container, HttpAccessKey is set to null or is empty");

        if (string.IsNullOrEmpty(_GridServerSettings.BaseUrl))
            throw new Exception("Unable to start a new Grid Server container, BaseUrl is set to null or is empty");

        var containerParameters = new List<string>()
        {
            "--port", Port.ToString(),
            "--baseUrl", _GridServerSettings.BaseUrl
        };

        if (!string.IsNullOrEmpty(_GridServerSettings.GridServerApplicationName))
            containerParameters.AddRange(new[] { "--applicationName", _GridServerSettings.GridServerApplicationName });

        if (!string.IsNullOrEmpty(_ApplicationSettingsPath))
        {
            Logger.LogInformation("GetCreateContainerParameters. Adding --settingsFile command line option: {application_settings_path}", _ApplicationSettingsPath);

            containerParameters.AddRange(new[] { "--settingsFile", _ApplicationSettingsPath });
        }

        var sysctls = new Dictionary<string, string>();
        if (_GridServerSettings.IsGridServerUdpLimitedPortRangeEnabled)
            if (_GridServerSettings.GridServerContainerStartingPort != null && _GridServerSettings.GridServerContainerEndingPort != null)
                if (_GridServerSettings.IsPassUdpPortRangeToGridServerEnabled)
                {
                    containerParameters.AddRange(new[] { "--udpPortLow", _GridServerSettings.GridServerContainerStartingPort.Value.ToString() });
                    containerParameters.AddRange(new[] { "--udpPortHigh", _GridServerSettings.GridServerContainerEndingPort.Value.ToString() });

                    sysctls.Add("net.ipv4.ip_local_port_range", _DefaultGridServerContainerPortRange);
                }
                else
                    sysctls.Add("net.ipv4.ip_local_port_range", $"{_GridServerSettings.GridServerContainerStartingPort} {_GridServerSettings.GridServerContainerEndingPort}");
            else
            {
                if (_GridServerSettings.GridServerContainerStartingPort != null || _GridServerSettings.GridServerContainerEndingPort != null)
                    throw new Exception(
                        string.Format(
                            "ServerVIP data for server {0} is invalid. StartingPort:{1}, EndingPort:{2}",
                            Dns.GetHostName(),
                            _GridServerSettings.GridServerContainerStartingPort,
                            _GridServerSettings.GridServerContainerEndingPort
                        )
                    );

                sysctls.Add("net.ipv4.ip_local_port_range", _DefaultGridServerContainerPortRange);
            }

        var parameters = new CreateContainerParameters
        {
            Image = $"{_GridServerImageName}:{Version}",
            Name = ContainerName,
            Cmd = containerParameters,
            Env = GetEnvironmentVariables()
        };

        var labels = new Dictionary<string, string>
        {
            [PortLabel] = Port.ToString(),
            [GridServerVersionLabel] = Version,
            [ImageNameLabel] = _GridServerImageName,
            [GridServerApplicationNameLabel] = ApplicationName,
            [GridServerBucketNameLabel] = BucketName
        };

        parameters.Labels = labels;
        parameters.HostConfig = new HostConfig
        {
            CapAdd = new List<string> { "SYS_PTRACE" },
            Mounts = GetContainerMounts(),
            Memory = _GridServerSettings.GridServerMaxMemoryInBytes,
            Ulimits = new List<Ulimit>
            {
                new()
                {
                    Name = "core",
                    Hard = 9999999999,
                    Soft = 9999999999
                },
                new()
                {
                    Name = "nofile",
                    Hard = 8192,
                    Soft = 4096
                }
            },
            NetworkMode = "host"
        };

        if (_GridServerSettings.ReservedCoresPerGridServerInstance != null)
        {
            parameters.HostConfig.CPUPeriod = 100000;
            parameters.HostConfig.CPUQuota = _DockerAuthority.CalculateCpuQuota(_GridServerSettings.ReservedCoresPerGridServerInstance.Value, 100000);
        }

        if (!string.IsNullOrEmpty(_GridServerSettings.GridServerPrimaryDnsServer))
        {
            var dnsConfiguration = new List<string> { _GridServerSettings.GridServerPrimaryDnsServer };

            if (!string.IsNullOrEmpty(_GridServerSettings.GridServerSecondaryDnsServer))
                dnsConfiguration.Add(_GridServerSettings.GridServerSecondaryDnsServer);

            parameters.HostConfig.DNS = dnsConfiguration;
        }

        return parameters;
    }

    /// <inheritdoc cref="IDisposable.Dispose"/>
    public override void Dispose()
    {
        if (_Disposed) return;

        var stopwatch = Stopwatch.StartNew();
        Logger.LogInformation(
            "Grid server container disposal started; container={container_name}, id_present={id_present}",
            ContainerName,
            !string.IsNullOrEmpty(ContainerID));

        try
        {
            _DockerAuthority.StopContainerWithRetriesAsync(ContainerID).Wait();
            _DockerAuthority.RemoveContainerWithRetriesAsync(ContainerID).Wait();

            _Disposed = true;

            Logger.LogInformation(
                "Grid server container disposal completed; container={container_name}, duration_ms={duration_ms}, outcome=disposed",
                ContainerName,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Grid server container disposal failed; container={container_name}, duration_ms={duration_ms}, outcome=exception",
                ContainerName,
                stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
}

#endif
