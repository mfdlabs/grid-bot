namespace Grid.Bot.Commands;

using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Logging;

using Client;

using Grid.Bot.Metrics;
using Grid.Bot.Telemetry;

using JobManagement;
using ProcessManagement.Core;

#if DEBUG

/// <summary>
/// Job manager implementation that does nothing, used for debugging.
/// </summary>
[SuppressMessage("Style", "GRID005:Use one type per file", Justification = "This is a debug-only side-by-side implementation")]
public class NoopJobManager : IJobManager
{
    private static readonly NoopJobManager _singleton = new();

    /// <summary>
    /// Gets the singleton instance.
    /// </summary>
    public static NoopJobManager Singleton => _singleton;

    /// <inheritdoc cref="IJobManager.GetInstanceCount"/>
    public int GetInstanceCount() => default;

    /// <inheritdoc cref="IJobManager.GetReadyInstanceCount"/>
    public int GetReadyInstanceCount() => default;

    /// <inheritdoc cref="IJobManager.GetActiveJobsCount"/>
    public int GetActiveJobsCount() => default;

    /// <inheritdoc cref="IJobManager.GetAllRunningJobIds"/>
    public IReadOnlyCollection<string> GetAllRunningJobIds() => default;

    /// <inheritdoc cref="IJobManager.AddOrUpdateActiveJob"/>
    public void AddOrUpdateActiveJob(IJob job, IGridServerInstance instance) {}

    /// <inheritdoc cref="IJobManager.IsResourceAvailable"/>
    public (bool isAvailable, JobRejectionReason? rejectionReason) IsResourceAvailable(GridServerResource resourceNeeded) => (false, JobRejectionReason.NoReadyInstance);

    /// <inheritdoc cref="IJobManager.GetAllocatedResource"/>
    public GridServerResource GetAllocatedResource() => null;

    /// <inheritdoc cref="IJobManager.RenewLease(IJob, double)"/>
    public void RenewLease(IJob job, double leaseTimeInSeconds) {}

    /// <inheritdoc cref="IJobManager.NewJob(IJob, double, bool, bool)"/>
    public (GridServerServiceSoap soapInterface, IGridServerInstance instance, JobRejectionReason? rejectionReason) NewJob(
        IJob job,
        double expirationInSeconds,
        bool waitForReadyInstance = false,
        bool addToActiveJobs = true
    ) => (null, null, JobRejectionReason.NoReadyInstance);

    /// <inheritdoc cref="IJobManager.GetJob(IJob)"/>
    public GridServerServiceSoap GetJob(IJob job) => null;

    /// <inheritdoc cref="IJobManager.CloseJob(IJob, bool)"/>
    public void CloseJob(IJob job, bool removeFromActiveJobs = true) {}

    /// <inheritdoc cref="IJobManager.GetVersion"/>
    public string GetVersion() => "noop";

    /// <inheritdoc cref="IJobManager.GetUnexpectedExitGameJobs"/>
    public IReadOnlyCollection<GameJob> GetUnexpectedExitGameJobs() => [];

    /// <inheritdoc cref="IJobManager.DispatchRequestToAllActiveJobs(Action{GridServerServiceSoap})"/>
    public void DispatchRequestToAllActiveJobs(Action<GridServerServiceSoap> action) {}

    /// <inheritdoc cref="IJobManager.GetGridServerInstanceId(string)"/>
    public string GetGridServerInstanceId(string jobId) => jobId;

    /// <inheritdoc cref="IJobManager.UpdateGridServerInstance(GridServerResourceJob)"/>
    public bool UpdateGridServerInstance(GridServerResourceJob job) => false;
}

#endif

/// <summary>
/// A class that manages the jobs for the bot.
/// </summary>
public class JobManager : IJobManager
{
    private readonly IJobManagerGridServer _jobManager;
    private readonly ILogger<JobManager> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobManager"/> class.
    /// </summary>
    /// <param name="jobManager">The <see cref="IJobManagerGridServer"/></param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="jobManager"/> or <paramref name="logger"/> cannot be null.
    /// </exception>
    public JobManager(IJobManagerGridServer jobManager, ILogger<JobManager> logger)
    {
        _jobManager = jobManager ?? throw new ArgumentNullException(nameof(jobManager));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Create each rejection reason's series at zero, so the first rejection is counted by increase().
        foreach (var reason in Enum.GetValues<JobRejectionReason>())
            GridBotMetrics.GridJobs.Rejections.WithLabels(reason.ToString());

        // The instance gauges are read from the job manager when Prometheus scrapes, rather than tracked on every change.
        Prometheus.Metrics.DefaultRegistry.AddBeforeCollectCallback(UpdateGauges);
    }

    private void UpdateGauges()
    {
        try
        {
            GridBotMetrics.GridJobs.Active.Set(_jobManager.GetActiveJobsCount());
            GridBotMetrics.GridJobs.Instances.Set(_jobManager.GetInstanceCount());
            GridBotMetrics.GridJobs.ReadyInstances.Set(_jobManager.GetReadyInstanceCount());
        }
        catch
        {
            // A failure reading the job manager must not fail the whole scrape.
        }
    }

    /// <inheritdoc cref="IJobManager.GetInstanceCount"/>
    public int GetInstanceCount() => _jobManager.GetInstanceCount();

    /// <inheritdoc cref="IJobManager.GetReadyInstanceCount"/>
    public int GetReadyInstanceCount() => _jobManager.GetReadyInstanceCount();

    /// <inheritdoc cref="IJobManager.GetActiveJobsCount"/>
    public int GetActiveJobsCount() => _jobManager.GetActiveJobsCount();

    /// <inheritdoc cref="IJobManager.GetAllRunningJobIds"/>
    public IReadOnlyCollection<string> GetAllRunningJobIds() => _jobManager.GetAllRunningJobIds();

    /// <inheritdoc cref="IJobManager.AddOrUpdateActiveJob"/>
    public void AddOrUpdateActiveJob(IJob job, IGridServerInstance instance) => _jobManager.AddOrUpdateActiveJob(job, instance);

    /// <inheritdoc cref="IJobManager.IsResourceAvailable"/>
    public (bool isAvailable, JobRejectionReason? rejectionReason) IsResourceAvailable(GridServerResource resourceNeeded) => _jobManager.IsResourceAvailable(resourceNeeded);

    /// <inheritdoc cref="IJobManager.GetAllocatedResource"/>
    public GridServerResource GetAllocatedResource() => _jobManager.GetAllocatedResource();

    /// <inheritdoc cref="IJobManager.RenewLease(IJob, double)"/>
    public void RenewLease(IJob job, double leaseTimeInSeconds) => _jobManager.RenewLease(job, leaseTimeInSeconds);

    /// <inheritdoc cref="IJobManager.NewJob(IJob, double, bool, bool)"/>
    public (GridServerServiceSoap soapInterface, IGridServerInstance instance, JobRejectionReason? rejectionReason) NewJob(
        IJob job,
        double expirationInSeconds,
        bool waitForReadyInstance = false,
        bool addToActiveJobs = true
    )
    {
        var stopwatch = Stopwatch.StartNew();
        var outcome = MetricOutcomes.Exception;
        JobRejectionReason? rejectionReason = null;
        Exception exception = null;

        using var activity = GridBotTelemetry.Source.StartActivity(GridBotTelemetry.Spans.GridJobAcquire);
        activity?.SetTag(GridBotTelemetry.Tags.GridJobId, job.Id);

        try
        {
            var result = _jobManager.NewJob(job, expirationInSeconds, waitForReadyInstance, addToActiveJobs);
            rejectionReason = result.rejectionReason;

            if (rejectionReason is { } reason)
            {
                outcome = MetricOutcomes.Rejected;

                activity?.SetTag(GridBotTelemetry.Tags.GridJobRejectionReason, reason.ToString());

                GridBotMetrics.GridJobs.Rejections.WithLabels(reason.ToString()).Inc();
            }
            else
            {
                outcome = MetricOutcomes.Success;
            }

            return result;
        }
        catch (Exception caughtException)
        {
            outcome = MetricOutcomes.Exception;
            exception = caughtException;
            throw;
        }
        finally
        {
            activity.SetOutcome(outcome);

            var duration = stopwatch.Elapsed;
            GridBotMetrics.GridJobs.AcquireDuration.WithLabels(outcome).Observe(duration.TotalSeconds);
            LogAcquire(
                _logger,
                job.Id,
                outcome,
                rejectionReason?.ToString(),
                waitForReadyInstance,
                addToActiveJobs,
                duration,
                exception);
        }
    }

    /// <inheritdoc cref="IJobManager.GetJob(IJob)"/>
    public GridServerServiceSoap GetJob(IJob job) => _jobManager.GetJob(job);

    /// <inheritdoc cref="IJobManager.CloseJob(IJob, bool)"/>
    public void CloseJob(IJob job, bool removeFromActiveJobs = true)
    {
        var stopwatch = Stopwatch.StartNew();
        GridBotMetrics.GridJobs.Closed.WithLabels(removeFromActiveJobs ? "true" : "false").Inc();

        try
        {
            _jobManager.CloseJob(job, removeFromActiveJobs);
            LogClose(_logger, job?.Id, MetricOutcomes.Success, removeFromActiveJobs, stopwatch.Elapsed);
        }
        catch (Exception exception)
        {
            LogClose(_logger, job?.Id, MetricOutcomes.Exception, removeFromActiveJobs, stopwatch.Elapsed, exception);
            throw;
        }
    }

    internal static void LogAcquire(
        ILogger logger,
        string jobId,
        string outcome,
        string rejectionReason,
        bool waitForReadyInstance,
        bool addToActiveJobs,
        TimeSpan duration,
        Exception exception = null)
    {
        var level = outcome == MetricOutcomes.Exception
            ? LogLevel.Error
            : outcome == MetricOutcomes.Rejected
                ? LogLevel.Warning
                : LogLevel.Information;

        logger.Log(
            level,
            Grid.Bot.Observability.LogEventCatalog.GridJobAcquired,
            exception,
            "Grid job acquired {grid_job_id} {outcome} {rejection_reason} {wait_for_ready_instance} {add_to_active_jobs} {duration_ms}",
            jobId,
            outcome,
            rejectionReason,
            waitForReadyInstance,
            addToActiveJobs,
            (long)duration.TotalMilliseconds);
    }

    internal static void LogClose(
        ILogger logger,
        string jobId,
        string outcome,
        bool removeFromActiveJobs,
        TimeSpan duration,
        Exception exception = null)
        => logger.Log(
            outcome == MetricOutcomes.Exception ? LogLevel.Error : LogLevel.Information,
            Grid.Bot.Observability.LogEventCatalog.GridJobClosed,
            exception,
            "Grid job closed {grid_job_id} {outcome} {remove_from_active_jobs} {duration_ms}",
            jobId,
            outcome,
            removeFromActiveJobs,
            (long)duration.TotalMilliseconds);

    /// <inheritdoc cref="IJobManager.GetVersion"/>
    public string GetVersion() => _jobManager.GetVersion();

    /// <inheritdoc cref="IJobManager.GetUnexpectedExitGameJobs"/>
    public IReadOnlyCollection<GameJob> GetUnexpectedExitGameJobs() => _jobManager.GetUnexpectedExitGameJobs();

    /// <inheritdoc cref="IJobManager.DispatchRequestToAllActiveJobs(Action{GridServerServiceSoap})"/>
    public void DispatchRequestToAllActiveJobs(Action<GridServerServiceSoap> action) => _jobManager.DispatchRequestToAllActiveJobs(action);

    /// <inheritdoc cref="IJobManager.GetGridServerInstanceId(string)"/>
    public string GetGridServerInstanceId(string jobId) => _jobManager.GetGridServerInstanceId(jobId);

    /// <inheritdoc cref="IJobManager.UpdateGridServerInstance(GridServerResourceJob)"/>
    public bool UpdateGridServerInstance(GridServerResourceJob job) => _jobManager.UpdateGridServerInstance(job);
}
