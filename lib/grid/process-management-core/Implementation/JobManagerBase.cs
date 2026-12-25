namespace Grid.ProcessManagement.Core;

using System;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

using Client;
using Diagnostics;
using PortManagement;
using ClientSettings.Client;

/// <summary>
/// Represents the base abstract class for all job managers.
/// </summary>
public abstract class JobManagerBase
{
    private const int _MillisecondsInSecond = 1000;
    private const int _DefaultIntervalToQueryForRunningJobs = 3000;
    private const int _DefaultGridServerJobTimeoutInMilliseconds = 300000;
    private const int _DefaultTimeToCheckForNewGridServerVersion = 10000;
    private const int _DefaultTimeToFetchGridServerApplicationSettings = 30000;
    private const int _DefaultManagePopulateGridServerIntervalMilliseconds = 10000;
    private const int _DefaultPopulateInstanceSleepInterval = 100;
    private const int _DefaultExpirationForRecoveredInstances = 300000;
    private const int _NegativeFive = -5;

    private static readonly TimeSpan _InitialGridServerApplicationSettingsFetchSleepIntervalBase = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan _InitialGridServerApplicationSettingsFetchSleepIntervalMax = TimeSpan.FromSeconds(15);

    private readonly TimeSpan _ClearExpiredJobsInterval = TimeSpan.FromSeconds(3);
    private readonly object _ResourceLock = new();
    private readonly object _PopulateGridServerLock = new();

    private readonly IJobManagerSettings _Settings;
    private readonly IClientSettingsClient _ClientSettingsClient;
    private readonly ISettingsFileWriter _SettingsFileWriter;

    private bool _IsRunning;
    private DateTime _LastSuccessfulGridServerApplicationSettingsFetchTime;

    private volatile int _PopulateThreadsWorking;
    private volatile bool _LastInstanceCreationFailed;

    /// <summary>
    /// The resource allocation tracker.
    /// </summary>
    protected readonly ResourceAllocationTracker ResourceAllocationTracker;

    /// <summary>
    /// The active jobs.
    /// </summary>
    protected readonly ConcurrentDictionary<IJob, IGridServerInstance> ActiveJobs = new();

    /// <summary>
    /// The Logger.
    /// </summary>
    protected readonly ILogger Logger;

    /// <summary>
    /// The port finder.
    /// </summary>
    protected readonly IPortAllocator PortAllocator;

    /// <summary>
    /// The Grid Server version.
    /// </summary>
    protected string GridServerVersion;

    /// <summary>
    /// The application settings name.
    /// </summary>
    protected string ApplicationName;

    /// <summary>
    /// The application bucket name.
    /// </summary>
    protected string BucketName;

    /// <summary>
    /// The ready instances.
    /// </summary>
    protected BlockingCollection<IGridServerInstance> ReadyInstances = new(new ConcurrentStack<IGridServerInstance>());


    /// <summary>
    /// Constructs a new instance of <see cref="JobManagerBase"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    /// <param name="settings">The <see cref="IJobManagerSettings"/></param>
    /// <param name="portAllocator">The <see cref="IPortAllocator"/></param>
    /// <param name="clientSettingsClient">The <see cref="IClientSettingsClient"/></param>
    /// <param name="resourceAllocationTracker">The <see cref="ResourceAllocationTracker"/></param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="logger"/> cannot be null.
    /// - <paramref name="settings"/> cannot be null.
    /// - <paramref name="portAllocator"/> cannot be null.
    /// - <paramref name="clientSettingsClient"/> cannot be null.
    /// </exception>
    protected JobManagerBase(
        ILogger logger,
        IJobManagerSettings settings,
        IPortAllocator portAllocator,
        IClientSettingsClient clientSettingsClient,
        ResourceAllocationTracker resourceAllocationTracker
    ) : this(
            logger,
            settings,
            portAllocator,
            clientSettingsClient,
            new SettingsFileWriter(logger),
            resourceAllocationTracker
        )
    {
    }

    /// <summary>
    /// Constructs a new instance of <see cref="JobManagerBase"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    /// <param name="settings">The <see cref="IJobManagerSettings"/></param>
    /// <param name="portAllocator">The <see cref="IPortAllocator"/></param>
    /// <param name="clientSettingsClient">The <see cref="IClientSettingsClient"/></param>
    /// <param name="settingsFileWriter">The <see cref="ISettingsFileWriter"/></param>
    /// <param name="resourceAllocationTracker">The <see cref="ResourceAllocationTracker"/></param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="logger"/> cannot be null.
    /// - <paramref name="settings"/> cannot be null.
    /// - <paramref name="portAllocator"/> cannot be null.
    /// - <paramref name="clientSettingsClient"/> cannot be null.
    /// - <paramref name="settingsFileWriter"/> cannot be null.
    /// </exception>
    protected JobManagerBase(
        ILogger logger,
        IJobManagerSettings settings,
        IPortAllocator portAllocator,
        IClientSettingsClient clientSettingsClient,
        ISettingsFileWriter settingsFileWriter,
        ResourceAllocationTracker resourceAllocationTracker
    )
    {
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        PortAllocator = portAllocator ?? throw new ArgumentNullException(nameof(portAllocator));
        _ClientSettingsClient = clientSettingsClient ?? throw new ArgumentNullException(nameof(clientSettingsClient));
        _SettingsFileWriter = settingsFileWriter ?? throw new ArgumentNullException(nameof(settingsFileWriter));

        ResourceAllocationTracker = resourceAllocationTracker 
            ?? new ResourceAllocationTracker(
                ServerInfo.GetPhysicalCoreCount(Logger),
                _Settings.GridServerMaxThreads,
                (long)(ServerInfo.GetAvailablePhysicalMemoryInGigabytes(Logger) * 1024),
                () => _Settings.IsGridServerCpuAllocationCheckEnabled,
                () => _Settings.IsGridServerThreadsAllocationCheckEnabled,
                () => _Settings.IsGridServerMemoryAllocationCheckEnabled,
                () => _Settings.GridServerCpuOverAllocationRatio,
                () => _Settings.GridServerThreadsOverAllocationRatio,
                () => _Settings.GridServerMemoryOverAllocationRatio
            );
    }

    /// <summary>
    /// Get the current amount of instances.
    /// </summary>
    /// <returns>The count of instances.</returns>
    public abstract int GetInstanceCount();

    /// <summary>
    /// Get the current amount of ready instances.
    /// </summary>
    /// <returns>The count of ready instances.</returns>
    public int GetReadyInstanceCount() => ReadyInstances.Count;

    /// <summary>
    /// Get the current amount of active jobs.
    /// </summary>
    /// <returns>The count of active jobs.</returns>
    public int GetActiveJobsCount() => ActiveJobs.Count;

    /// <summary>
    /// Get a list of all running job ids.
    /// </summary>
    /// <returns>A list of running job ids.</returns>
    public IReadOnlyCollection<string> GetAllRunningJobIds()
    {
        var runningJobNames = GetRunningActiveJobNames();

        return (from job in ActiveJobs.Keys where runningJobNames.Contains(ActiveJobs[job].Name) select job.Id).ToList();
    }

    /// <summary>
    /// Start the job manager.
    /// </summary>
    public void Start()
    {
        Logger.LogInformation("Starting JobManager using Grid.ProcessManagement.Core");

        _IsRunning = true;

        do
        {
            ReadGridServerLocation(true);
            ReadGridServerApplicationName();
        }
        while (string.IsNullOrWhiteSpace(GridServerVersion) || string.IsNullOrWhiteSpace(ApplicationName));

        RecoverRunningInstances();

        Task.Factory.StartNew(CheckGridServerVersion, TaskCreationOptions.LongRunning);
        Task.Factory.StartNew(CheckGridServerApplicationSettings, TaskCreationOptions.LongRunning);
        Task.Factory.StartNew(ManagePopulateReadyInstanceThreads, TaskCreationOptions.LongRunning);
        Task.Factory.StartNew(ClearExpiredJobs, TaskCreationOptions.LongRunning);
    }

    /// <summary>
    /// Stop the job manager.
    /// </summary>
    public void Stop()
    {
        Logger.LogInformation("Stopping JobManager using Grid.ProcessManagement.Core");

        _IsRunning = false;
    }

    /// <summary>
    /// Adds or updates an active job.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="instance">The instancee.</param>
    public void AddOrUpdateActiveJob(IJob job, IGridServerInstance instance) => ActiveJobs[job] = instance;

    /// <summary>
    /// Is a Grid Server resource available?
    /// </summary>
    /// <param name="resourceNeeded">The resource needed.</param>
    /// <returns>A tuple of if it is available and a JobRejection reason.</returns>
    public (bool isAvailable, JobRejectionReason? rejectionReason) IsResourceAvailable(GridServerResource resourceNeeded)
    {
        lock (_ResourceLock)
        {
            if (ResourceAllocationTracker.IsResourceAllocationCheckEnabled())
            {
                ResourceAllocationTracker.UpdateResourceAllocation(ComputeAllocatedResource());

                return ResourceAllocationTracker.IsResourceAvailable(resourceNeeded);
            }

            return (true, null);
        }
    }

    /// <summary>
    /// Get the allocated resource.
    /// </summary>
    /// <returns>The allocated Grid Server resource.</returns>
    public GridServerResource GetAllocatedResource()
    {
        lock (_ResourceLock)
        {
            if (ResourceAllocationTracker.IsResourceAllocationCheckEnabled())
            {
                var resource = ComputeAllocatedResource();
                ResourceAllocationTracker.UpdateResourceAllocation(resource);

                return resource;
            }

            return null;
        }
    }

    /// <summary>
    /// Renew a job lease.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="expirationInSeconds">The new expiration in seconds.</param>
    public void RenewLease(IJob job, double expirationInSeconds)
    {
        ActiveJobs.TryGetValue(job, out var instance);

        if (instance == null || instance.HasExited) return;

        var time = DateTime.UtcNow.AddSeconds(expirationInSeconds);
        if (instance.ExpirationTime < time)
            instance.ExpirationTime = time;
    }

    /// <summary>
    /// Create a new job on Grid Server.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="expirationInSeconds">The job's TTL.</param>
    /// <param name="waitForReadyInstance">Should wait for instance to become ready?</param>
    /// <param name="addToActiveJobs">Add this job to the active jobs list?</param>
    /// <returns>The SOAP interface, the instance and a job rejection reason.</returns>
    /// <exception cref="Exception">annot create a new job, since job already exists</exception>
    public (GridServerServiceSoap soapInterface, IGridServerInstance instance, JobRejectionReason? rejectionReason) NewJob(
        IJob job,
        double expirationInSeconds,
        bool waitForReadyInstance = false,
        bool addToActiveJobs = true
    )
    {
        Logger.LogInformation("NewJob. {job}, expirationInSeconds = {expiration_in_seconds}, total active jobs = {jobs}", job, expirationInSeconds, ActiveJobs.Count);

        if (ActiveJobs.ContainsKey(job)) throw new Exception(string.Format("Cannot create a new job, since {0} already exists", job));

        var (instance, rejectionReason) = GetReadyInstance(job.Id, expirationInSeconds, waitForReadyInstance);
        if (instance == null) return (null, default, rejectionReason);

        if (addToActiveJobs) ActiveJobs[job] = instance;

        return (instance.GetSoapInterface((int)(expirationInSeconds * _MillisecondsInSecond)), instance, null);
    }

    /// <summary>
    /// Get the SOAP interface for a job.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <returns>The SOAP interface associated with the job.</returns>
    /// <exception cref="Exception">
    /// - Job not found.
    /// - Job found but the instance has already exited.
    /// </exception>
    public GridServerServiceSoap GetJob(IJob job)
    {
        Logger.LogDebug("GetJob. {job}, total active jobs = {active_jobs}", job, ActiveJobs.Count);

        if (!ActiveJobs.TryGetValue(job, out var instance))
            throw new Exception(string.Format("Job not found. {0}", job));

        if (instance.HasExited)
        {
            Logger.LogWarning("GetJob. The instance for {job} has exited.", job);

            OnGetJobInstanceHasExited();
            ActiveJobs.TryRemove(job, out _);

            throw new Exception(string.Format("Job found but the instance has already exited. {0}", job));
        }

        Logger.LogDebug(
            "GetJob. Found active job with {job}, GridServerVersion = {version}",
            job,
            instance.Version
        );

        return instance.GetSoapInterface(_DefaultGridServerJobTimeoutInMilliseconds);
    }

    /// <summary>
    /// Close a job.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="attemptToRecycle">Attempt a GC.</param>
    public void CloseJob(IJob job, bool attemptToRecycle)
    {
        Logger.LogInformation("CloseJob. {job}", job);

        DoCloseJob(job, attemptToRecycle);
    }

    /// <summary>
    /// Get the current Grid Server version.
    /// </summary>
    /// <returns>The Grid Server version.</returns>
    public string GetVersion() => GridServerVersion;

    /// <summary>
    /// Get the current client settings application name.
    /// </summary>
    /// <returns>The client settings application name.</returns>
    public string GetApplicationName() => ApplicationName;

    /// <summary>
    /// Get the current client settings bucket name.
    /// </summary>
    /// <returns>The client settings bucket name.</returns>
    public string GetBucketName() => BucketName;

    /// <summary>
    /// Gets the unexpectedly closed game jobs.
    /// </summary>
    /// <returns>The unexpectedly closed game jobs.</returns>
    public IReadOnlyCollection<GameJob> GetUnexpectedExitGameJobs() => FindAndCloseExitedInstances();

    /// <summary>
    /// Dispatch a SOAP message to every running job.
    /// </summary>
    /// <param name="action">The SOAP message.</param>
    public void DispatchRequestToAllActiveJobs(Action<GridServerServiceSoap> action)
    {
        foreach (var soapinstance in from instance in ActiveJobs.Values
                                     where !instance.HasExited
                                     select instance)
        {
            using var soapInterface = soapinstance.GetSoapInterface(_DefaultGridServerJobTimeoutInMilliseconds);

            action(soapInterface);
        }
    }

    /// <summary>
    /// Gets the last successful client settings fetch time.
    /// </summary>
    /// <returns>The last successful client settings fetch time.</returns>
    public DateTime GetLastSuccessfulGridServerApplicationSettingsFetchTime() => _LastSuccessfulGridServerApplicationSettingsFetchTime;

    /// <summary>
    /// Get the instance id for an Grid Server by it's job id.
    /// </summary>
    /// <param name="jobId">The job id.</param>
    /// <returns>The Grid Server instance id.</returns>
    public abstract string GetGridServerInstanceId(string jobId);

    /// <summary>
    /// Update an Grid Server instance's resources.
    /// </summary>
    /// <param name="job">The resources job.</param>
    /// <returns>If the update was successful or not.</returns>
    public abstract bool UpdateGridServerInstance(GridServerResourceJob job);

    /// <summary>
    /// Gets the latest Grid Server version.
    /// </summary>
    /// <returns>The latest Grid Server version.</returns>
    protected abstract string GetLatestGridServerVersion();

    /// <summary>
    /// Invoked when the Grid Server version is changed.
    /// </summary>
    /// <param name="newGridServerVersion">The new version.</param>
    /// <param name="isStartup">If the change was at startup.</param>
    /// <returns>[true] if the version change was handled successfully, otherwise [false].</returns>
    protected abstract bool OnGridServerVersionChange(string newGridServerVersion, bool isStartup);

    /// <summary>
    /// Create a new Grid Server instance with the specified port.
    /// </summary>
    /// <param name="port">The port.</param>
    /// <returns>The new Grid Server instance.</returns>
    protected abstract IGridServerInstance CreateNewGridServerInstance(int port);

    /// <summary>
    /// Find all unexpectedly exited game jobs.
    /// </summary>
    /// <returns>A list of exited game jobs.</returns>
    protected abstract IReadOnlyCollection<GameJob> FindUnexpectedExitGameJobs();

    /// <summary>
    /// Get the names of running active jobs.
    /// </summary>
    /// <returns>The names of running active jobs.</returns>
    protected abstract ISet<string> GetRunningActiveJobNames();

    /// <summary>
    /// Get all running Grid Server instances.
    /// </summary>
    /// <returns>The running Grid Server instances.</returns>
    protected abstract IReadOnlyCollection<IUnmanagedGridServerInstance> GetRunningGridServerInstances();

    /// <summary>
    /// Recover a managed Grid Server instance by an unmanaged Grid Server instance.
    /// </summary>
    /// <param name="unmanagedInstance">The unmanaged Grid Server instance.</param>
    /// <returns>The managed Grid Server instance.</returns>
    protected abstract IGridServerInstance RecoverGridServerInstance(IUnmanagedGridServerInstance unmanagedInstance);

    /// <summary>
    /// Invoked when a job exits.
    /// </summary>
    protected abstract void OnGetJobInstanceHasExited();

    /// <summary>
    /// Checks if the job manager is ready or not.
    /// </summary>
    /// <exception cref="Exception">
    /// - Grid Server Version not set
    /// </exception>
    protected void CheckForGridServerReady()
    {
        if (string.IsNullOrWhiteSpace(GridServerVersion)) throw new Exception("Grid Server Version not set");
        if (string.IsNullOrWhiteSpace(ApplicationName)) throw new Exception("Grid Server ApplicationName not set");
    }

    private void DoCloseJob(IJob job, bool attemptToRecycle)
    {
        if (!ActiveJobs.TryRemove(job, out var instance))
            return;

        Logger.LogInformation("DoCloseJob. Removed {job} from active jobs.", job);

        if (attemptToRecycle && !instance.HasExited)
        {
            ++instance.UseCount;
            Logger.LogInformation("DoCloseJob. Attempting to recycle instance. UseCount: {use_count}, Version: {version}, Instance ID: {id}", instance.UseCount, instance.Version, instance.Id);

            if (instance.UseCount < _Settings.MaxInstanceReuses)
            {
                if (instance.Version == GridServerVersion)
                {
                    Logger.LogInformation("DoCloseJob. Recycling instance. UseCount: {use_count}, Version: {version}, Instance ID: {id}", instance.UseCount, instance.Version, instance.Id);

                    ReadyInstances.Add(instance);

                    return;
                }

                Logger.LogInformation(
                    "DoCloseJob. Did not recycle instance - version out of date. CurrentVersion: {current_version}. Current ApplicationName: {application_name}. UseCount: {use_count}, Instance Version: {version}, Instance ID: {id}",
                    GridServerVersion,
                    ApplicationName,
                    instance.UseCount,
                    instance.Version,
                    instance.Id
                );
            }
        }

        instance.Dispose();

        Logger.LogInformation("DoCloseJob. Killed instance. Ready instance count = {ready_instances}, total active jobs = {total_active}", ReadyInstances.Count, ActiveJobs.Count);
    }

    private void CheckGridServerVersion()
    {
        while (_IsRunning)
        {
            Thread.Sleep(_DefaultTimeToCheckForNewGridServerVersion);

            try
            {
                ReadGridServerLocation(false);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "CheckGridServerVersion. Error in ReadGridServerLocation.");
            }
        }
    }

    private void ReadGridServerLocation(bool isStartup)
    {
        var newValue = GetLatestGridServerVersion();
        if (GridServerVersion == newValue) return;

        Logger.LogInformation("ReadGridServerLocation. GridServer version changed or loaded for the first time. GridServer version = {version}", newValue);

        if (OnGridServerVersionChange(newValue, isStartup))
        {
            Logger.LogInformation("ReadGridServerLocation. Successfully changed GridServer version. GridServer version = {version}", newValue);

            GridServerVersion = newValue;
            KillOutOfDateReadyInstances();

            return;
        }

        Logger.LogWarning(
            "ReadGridServerLocation. Failed to change GridServer version. Failed GridServer Version = {version}. Current GridServer Version = {current_version}",
            newValue,
            GridServerVersion
        );
    }

    private void KillOutOfDateReadyInstances()
    {
        var readyInstances = new BlockingCollection<IGridServerInstance>(new ConcurrentStack<IGridServerInstance>());

        var currentReadyInstances = (IEnumerable<IGridServerInstance>)Interlocked.Exchange(ref ReadyInstances, readyInstances);

        foreach (var readyInstance in currentReadyInstances)
        {
            if (readyInstance.Version == GridServerVersion)
            {
                Logger.LogInformation("KillOldVersionsOfReadyInstances. Found a ready instance with the current version. Exiting loop.");

                ReadyInstances.Add(readyInstance);

                continue;
            }

            try
            {
                Logger.LogInformation(
                    "KillOldVersionsOfReadyInstances. Killed a ready instance with version: {version}",
                    readyInstance.Version
                );

                readyInstance.Dispose();

                continue;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "KillOldVersionsOfReadyInstances. Failed to kill a ready instance.");

                continue;
            }
        }
    }

    private bool UpdateGridServerApplicationSettingsWithRetries(string applicationName, string bucketName, byte maxAttempts)
    {
        Logger.LogInformation("UpdateGridServerApplicationSettingsWithRetries. Fetching Grid Server application settings with {max_attempts} retries.", maxAttempts);

        var didUpdate = UpdateGridServerApplicationSettings(applicationName, bucketName);
        for (byte index = 1; !didUpdate && index <= maxAttempts; didUpdate = UpdateGridServerApplicationSettings(applicationName, bucketName))
        {
            var sleepInterval = ExponentialBackoff.CalculateBackoff(
                index++,
                10,
                _InitialGridServerApplicationSettingsFetchSleepIntervalBase,
                _InitialGridServerApplicationSettingsFetchSleepIntervalMax,
                Jitter.Equal
            );

            Logger.LogWarning(
                "UpdateGridServerApplicationSettingsWithRetries. Failed to update Grid Server Application Settings. ApplicationName: {application_name}. BucketName: {bucket_name}. Sleeping for {sleep_seconds} seconds",
                applicationName,
                bucketName,
                sleepInterval.TotalSeconds
            );

            Thread.Sleep(sleepInterval);
        }

        return didUpdate;
    }

    private void CheckGridServerApplicationSettings()
    {
        while (_IsRunning)
        {
            Thread.Sleep(_DefaultTimeToFetchGridServerApplicationSettings);

            try
            {
                ReadGridServerApplicationName();
                UpdateGridServerApplicationSettings(ApplicationName, BucketName);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error in CheckRccApplicationSettings.");
            }
        }
    }

    private void ReadGridServerApplicationName()
    {
        var newApplicationName = _Settings.GridServerSettingsApplicationName;
        var newBucketName = _Settings.GridServerSettingsBucketName;

        if (ApplicationName != newApplicationName || BucketName != newBucketName)
        {
            if (ApplicationName != newApplicationName)
                Logger.LogInformation(
                    "ReadGridServerApplicationName. Grid Server ApplicationName changed or loaded for the first time. ApplicationName = {application_name}. Old Value = {old_application_name}.",
                    newApplicationName,
                    ApplicationName
                );

            if (BucketName != newBucketName)
                Logger.LogInformation(
                    "ReadGridServerApplicationName. Grid Server BucketName changed or loaded for the first time. BucketName = {bucket_name}. Old Value = {old_bucket_name}.",
                    newBucketName,
                    BucketName
                );

            if (UpdateGridServerApplicationSettingsWithRetries(newApplicationName, newBucketName, 10))
            {
                Logger.LogInformation(
                    "ReadGridServerApplicationName. Successfully changed Grid Server ApplicationName. ApplicationName = {application_name}, Old ApplicationName Value = {old_application_name}, BucketName = {bucket_name}, Old BucketName Value = {old_bucket_name}",
                    newApplicationName,
                    ApplicationName,
                    newBucketName,
                    BucketName
                );

                ApplicationName = newApplicationName;
                BucketName = newBucketName;

                KillOutOfDateReadyInstances();

                return;
            }

            Logger.LogWarning(
                "ReadGridServerApplicationName. Failed to change Grid Server ApplicationName. Failed ApplicationName = {failed_application_name}, Current ApplicationName = {current_application_name}, Failed BucketName = {failed_bucket_name}, Current BucketName = {current_bucket_name}",
                newApplicationName,
                ApplicationName,
                newBucketName,
                BucketName
            );
        }
    }

    /// <summary>
    /// Update the Grid Server app settings.
    /// </summary>
    /// <param name="applicationName">The application name.</param>
    /// <param name="bucketName">The bucket name.</param>
    /// <returns>If the update was successful or not.</returns>
    protected bool UpdateGridServerApplicationSettings(string applicationName, string bucketName)
    {
        try
        {
            return TryUpdateGridServerApplicationSettings(applicationName, bucketName);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "CheckGridServerApplicationSettings. Error in TryUpdateGridServerApplicationSettings.");
        }

        return false;
    }

    private bool TryUpdateGridServerApplicationSettings(string applicationName, string bucketName)
    {
        if (string.IsNullOrWhiteSpace(_Settings.GridServerApplicationSettingsFilePath))
        {
            Logger.LogError("TryUpdateGridServerApplicationSettings. GridServerApplicationSettingsFilePath cannot be null or blank.");

            return false;
        }

        Logger.LogInformation("TryUpdateGridServerApplicationSettings. Fetching Grid Server application settings from secured endpoint. ApplicationName: {application_name}. BucketName: {bucket_name}", applicationName, bucketName);

        var newGridServerApplicationSettings = _ClientSettingsClient.GetRccOnlyClientApplicationSettings(applicationName, bucketName);
        if (newGridServerApplicationSettings?.ApplicationSettings == null || newGridServerApplicationSettings.ApplicationSettings.Count == 0)
        {
            Logger.LogError("TryUpdateGridServerApplicationSettings. ClientApplicationSettingsResponse was null or empty.");

            return false;
        }

        Logger.LogInformation("TryUpdateGridServerApplicationSettings. Successfully fetched latest Grid Server application settings. Count: {count}", newGridServerApplicationSettings.ApplicationSettings.Count);
        if (!_SettingsFileWriter.WriteSettingsFile(_Settings.GridServerApplicationSettingsFilePath, newGridServerApplicationSettings))
        {
            Logger.LogError("TryUpdateGridServerApplicationSettings. Error writing settings file.");

            return false;
        }

        Logger.LogInformation("TryUpdateGridServerApplicationSettings. Successfully wrote latest GridServer application settings to file: {file_path}", _Settings.GridServerApplicationSettingsFilePath);

        _LastSuccessfulGridServerApplicationSettingsFetchTime = DateTime.UtcNow;

        return true;
    }

    private void ManagePopulateReadyInstanceThreads()
    {
        var ctsList = new Stack<CancellationTokenSource>(_Settings.PopulateReadyGridServerInstanceThreads);

        while (_IsRunning)
        {
            try
            {
                var desiredNumberOfThreads = _Settings.PopulateReadyGridServerInstanceThreads;

                if (ctsList.Count < desiredNumberOfThreads)
                {
                    var threadsToCreate = desiredNumberOfThreads - ctsList.Count;

                    Logger.LogTrace(
                        "ManagePopulateReadyInstanceThreads. Need to create {threads_to_create} threads. SettingValue = {setting_value}, threadCount = {thread_count}",
                        threadsToCreate,
                        desiredNumberOfThreads,
                        ctsList.Count
                    );

                    for (int i = 0; i < threadsToCreate; i++)
                    {
                        var cts = new CancellationTokenSource();
                        Task.Factory.StartNew(PopulateReadyInstances, cts.Token, TaskCreationOptions.LongRunning);

                        ctsList.Push(cts);
                    }
                }
                else if (ctsList.Count > desiredNumberOfThreads)
                {
                    var threadsToCancel = ctsList.Count - desiredNumberOfThreads;
                    Logger.LogTrace(
                        "ManagePopulateReadyInstanceThreads. Need to cancel {threads_to_cancel} threads. SettingValue = {setting_value}, threadCount = {thread_count}",
                        threadsToCancel,
                        desiredNumberOfThreads,
                        ctsList.Count
                    );

                    for (int j = 0; j < threadsToCancel; j++)
                        ctsList.Pop().Cancel();
                }
                else
                    Logger.LogTrace("ManagePopulateReadyInstanceThreads. SettingValue = {setting_value}, threadCount = {thread_count}", desiredNumberOfThreads, ctsList.Count);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error in ManagePopulateReadyInstanceThreads.");
            }

            Thread.Sleep(_DefaultManagePopulateGridServerIntervalMilliseconds);
        }
    }

    private bool ShouldPopulateReadyInstance()
    {
        if (ReadyInstances.Count + _PopulateThreadsWorking >= _Settings.ReadyInstancesToKeepInReserve)
            return false;

        if (_Settings.MaxGridServerInstances != null && ReadyInstances.Count + ActiveJobs.Count + _PopulateThreadsWorking >= _Settings.MaxGridServerInstances)
            return false;

        return true;
    }

    private void PopulateReadyInstances(object state)
    {
        var threadId = Guid.NewGuid();
        var cancellationToken = (CancellationToken)state;

        while (_IsRunning && !cancellationToken.IsCancellationRequested)
        {
            if (_LastInstanceCreationFailed || !ShouldPopulateReadyInstance())
                Thread.Sleep(_DefaultPopulateInstanceSleepInterval);

            if (!ShouldPopulateReadyInstance())
                Logger.LogTrace(
                    "PopulateReadyInstances. No new instance created because there are enough instances. Ready instances: {ready_instances}, PopulateThreadsWorking: {populate_threads_working}, Active Jobs: {active_jobs}, MaxInstances: {max_instances}, ReadyInstancesToKeepInReserve: {ready_instances_to_keep_in_reserve}.  ThreadId: {thread_id}.",
                    ReadyInstances.Count,
                    _PopulateThreadsWorking,
                    ActiveJobs.Count,
                    _Settings.MaxGridServerInstances,
                    _Settings.ReadyInstancesToKeepInReserve,
                    threadId
                );
            else
            {
                lock (_PopulateGridServerLock)
                {
                    if (ShouldPopulateReadyInstance())
                        ++_PopulateThreadsWorking;
                    else
                        continue;
                }

                var instance = default(IGridServerInstance);
                var sw = Stopwatch.StartNew();

                try
                {
                    Logger.LogInformation("PopulateReadyInstances. Creating new GridServer instance. ThreadId: {thread_id}.", threadId);

                    CheckForGridServerReady();

                    instance = CreateNewGridServerInstance(PortAllocator.FindNextAvailablePort());

                    if (!instance.Start())
                    {
                        sw.Stop();
                        Logger.LogError("PopulateReadyInstances. Failed to start GridServer instance on port {port}. ThreadId: {thread_id}.", instance.Port, threadId);

                        _LastInstanceCreationFailed = true;

                        continue;
                    }

                    sw.Stop();
                    Logger.LogInformation(
                        "PopulateReadyInstances. GridServer instance started and validated connectivity. Port: {port}. ThreadId: {thread_id}. Instance ID: {instance_id}. Version: {version}",
                        instance.Port,
                        threadId,
                        instance.Id,
                        instance.Version
                    );

                    _LastInstanceCreationFailed = false;
                    ReadyInstances.Add(instance);
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    Logger.LogError(ex, "PopulateReadyInstances. Error when trying to launch a instance. ThreadId: {thread_id}", threadId);

                    instance.Dispose();
                    _LastInstanceCreationFailed = true;
                }
                finally
                {
                    lock (_PopulateGridServerLock)
                        --_PopulateThreadsWorking;
                }
            }
        }
    }

    private bool IsGridServerApplicationSettingsFileValid()
    {
        var window = DateTime.UtcNow - _Settings.GridServerApplicationSettingsValidWindow;

        return _LastSuccessfulGridServerApplicationSettingsFetchTime >= window;
    }

    private (IGridServerInstance, JobRejectionReason?) GetReadyInstance(string jobId, double expirationInSeconds, bool waitForReadyInstance)
    {
        var sw = Stopwatch.StartNew();
         if (!IsGridServerApplicationSettingsFileValid())
            return (default, JobRejectionReason.GridServerSettingsFileInvalid);

        IGridServerInstance instance;
        while (true)
        {
            if (waitForReadyInstance)
                instance = ReadyInstances.Take();
            else if (!ReadyInstances.TryTake(out instance))
                break;

            if (instance != null && instance.Version != GridServerVersion)
            {
                Logger.LogInformation(
                    "GetReadyInstance. Killing out of date ready instance. CurrentGridServerVersion: {current_grid_server_version}. InstanceGridServerVersion: {instance_grid_server_version}.",
                    GridServerVersion,
                    instance.Version
                );

                Task.Run(() =>
                {
                    try
                    {
                        instance.Dispose();
                    }
                    catch (Exception arg)
                    {
                        Logger.LogError(arg, "GetReadyInstance. Error Disposing of instance.");
                    }
                });

                instance = default;
            }

            if (instance != null && !instance.HasExited)
            {
                sw.Stop();

                Logger.LogInformation(
                    "Ready instance found, name = {name}, version = {version}, job_id = {job_id}, time taken = {time_taken_ms} ms",
                    instance.Id,
                    instance.Version,
                    jobId,
                    sw.ElapsedMilliseconds
                );

                instance.ExpirationTime = DateTime.UtcNow.AddSeconds(expirationInSeconds);

                return (instance, null);
            }
        }

        Logger.LogWarning("GetReadyInstance. Unable to get a ready instance because none were available");

        return (default, JobRejectionReason.NoReadyInstance);
    }

    private void ClearExpiredJobs()
    {
        while (_IsRunning)
        {
            Thread.Sleep(_ClearExpiredJobsInterval);

            var cutoffTime = DateTime.UtcNow.AddSeconds(_NegativeFive);
            var activeJobs = ActiveJobs.ToArray();

            try
            {
                for (int i = 0; i < activeJobs.Length; i++)
                {
                    var activeJob = activeJobs[i];
                    if (activeJob.Value.HasExited)
                    {
                        Logger.LogWarning("ClearExpiredJobs. Closing expired job {job} because GridServer instance has already exited.", activeJob.Key);

                        DoCloseJob(activeJob.Key, false);

                        continue;
                    }

                    if (activeJob.Value.ExpirationTime >= cutoffTime) continue;
                    
                    Logger.LogWarning(
                        "ClearExpiredJobs. Closing expired job {job} because it has expired on {expiration_time} and cutoff time is {cutoff_time}",
                        activeJob.Key,
                        activeJob.Value.ExpirationTime,
                        cutoffTime
                    );

                    DoCloseJob(activeJob.Key, false);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error in ClearExpiredJobs.");
            }
        }
    }

    private IReadOnlyCollection<GameJob> FindAndCloseExitedInstances()
    {
        var unexpectedExitGameJobs = FindUnexpectedExitGameJobs();
        Logger.LogInformation("FindAndCloseExitedInstances. Found {active_game_jobs_count} active game jobs whose instances have exited.", unexpectedExitGameJobs.Count);

        foreach (var job in unexpectedExitGameJobs)
        {
            try
            {
                Logger.LogInformation("FindAndCloseExitedInstances. Closing {job}", job);

                DoCloseJob(job, false);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "FindAndCloseExitedInstances. Error Closing {job}", job);
            }
        }

        return unexpectedExitGameJobs;
    }

    private void RecoverRunningInstances()
    {
        var unmanangedInstances = GetRunningGridServerInstances();
        if (unmanangedInstances == null)
        {
            Logger.LogInformation("RecoverRunningInstances. No running GridServer instances found");
            return;
        }

        Logger.LogInformation("RecoverRunningInstances. {running_instance_count} running GridServer instances found", unmanangedInstances.Count);

        Parallel.ForEach(
            unmanangedInstances,
            unmanagedInstance =>
            {
                try
                {
                    var instance = RecoverGridServerInstance(unmanagedInstance);

                    if (instance != null)
                    {
                        instance.WaitForServiceToBecomeAvailable(true, Stopwatch.StartNew());

                        using var soapInterface = instance.GetSoapInterface(_DefaultIntervalToQueryForRunningJobs);
                        var allJobs = soapInterface.GetAllJobsEx();

                        if (allJobs.Length == 0)
                        {
                            Logger.LogInformation("RecoverRunningInstances. No jobs found running in GridServer instance. Instance ID = {instance_id}", instance.Id);

                            if (instance.Version != GridServerVersion)
                            {
                                Logger.LogInformation(
                                    "RecoverRunningInstances. Recovered a ready instance with no jobs and a version mismatch. Instance ID = {instance_id}, Port = {port}, Version = {version}, ApplicationName = {application_name}, BucketName = {bucket_name}, Expected Version = {expected_version}, Expected ApplicationName = {expected_application_name}, Expected BucketName = {expected_bucket_name}",
                                    instance.Id,
                                    instance.Port,
                                    instance.Version,
                                    instance.ApplicationName,
                                    instance.BucketName,
                                    GridServerVersion,
                                    ApplicationName,
                                    BucketName
                                );

                                throw new Exception(
                                    string.Format(
                                        "Version mismatch for jobless instance. Instance ID = {0}, Port = {1}, Version = {2}, ApplicationName = {3}, BucketName = {4}, Expected Version = {5}, Expected ApplicationName = {6}, Expected BucketName = {7}",
                                        instance.Id,
                                        instance.Port,
                                        instance.Version,
                                        instance.ApplicationName,
                                        instance.BucketName,
                                        GridServerVersion,
                                        ApplicationName,
                                        BucketName
                                    )
                                );
                            }

                            ReadyInstances.Add(instance);

                            Logger.LogInformation(
                                "RecoverRunningInstances. Recovered a ready instance. Instance ID = {instance_id}, Port = {port}, Version = {version}, ApplicationName = {application_name}, BucketName = {bucket_name}",
                                instance.Id,
                                instance.Port,
                                instance.Version,
                                instance.ApplicationName,
                                instance.BucketName
                            );

                            return;
                        }

                        var job = allJobs.FirstOrDefault();
                        if (job != null)
                        {
                            Logger.LogInformation(
                                "RecoverRunningInstances. Job found for GridServer instance. Instance ID = {instance_id}, Job Id = {job_id}, Job expiration = {job_expiration}",
                                instance.Id,
                                job.id,
                                job.expirationInSeconds
                            );

                            if (Guid.TryParse(job.id, out var _))
                            {
                                var newJob = new Job(job.id);
                                ActiveJobs[newJob] = instance;
                                RenewLease(newJob, _DefaultExpirationForRecoveredInstances);

                                Logger.LogInformation(
                                    "RecoverRunningInstances. Recovered a running job. Instance ID = {instance_id}, Port = {port}, Job ID = {job_id}",
                                    instance.Id,
                                    instance.Port,
                                    job.id
                                );
                                return;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError(ex, "RecoverRunningInstances. Error while attempting to recover a running GridServer instance.");
                }

                try
                {
                    Logger.LogInformation("RecoverRunningInstances. Unable to recover a running GridServer instance, so it will be killed.");

                    unmanagedInstance.Kill();
                }
                catch (Exception ex)
                {
                    Logger.LogError(ex, "Unable to stop and remove GridServer instance. Instance ID = {instance_id}", unmanagedInstance.Id);
                }
            }
        );
    }

    private GridServerResource ComputeAllocatedResource()
    {
        var sw = Stopwatch.StartNew();
        var runningJobNames = GetRunningActiveJobNames();
        var runningInstances = (from job in ActiveJobs.Values
                                where runningJobNames.Contains(job.Name)
                                select job).ToList();

        double cores = 0;
        long threads = 0;
        long memory = 0;
        foreach (var instance in runningInstances)
        {
            cores += instance.MaximumCores;
            threads += instance.MaximumThreads;
            memory += instance.MaximumMemoryInMegabytes;
        }

        var resourceAllocated = new GridServerResource(cores, threads, memory);

        sw.Stop();
        Logger.LogWarning(
            "ComputeAllocatedResource. Resource allocated: {resource_allocated}. Run time in ms: {run_time_ms} for {active_jobs_count} active rcc jobs",
            resourceAllocated,
            sw.Elapsed.TotalMilliseconds,
            runningInstances.Count
        );

        return resourceAllocated;
    }
}
