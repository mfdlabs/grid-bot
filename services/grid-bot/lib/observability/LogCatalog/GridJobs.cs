namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    /// <summary>A Grid job was queued. Attributes: job_type, request_id.</summary>
    public static readonly EventId GridJobQueued = new(1400, nameof(GridJobQueued));

    /// <summary>A Grid job was acquired. Attributes: job_type, duration_ms.</summary>
    public static readonly EventId GridJobAcquired = new(1401, nameof(GridJobAcquired));

    /// <summary>A Grid job completed. Attributes: job_type, outcome, duration_ms.</summary>
    public static readonly EventId GridJobCompleted = new(1402, nameof(GridJobCompleted));

    /// <summary>A Grid job failed. Attributes: job_type, exception_type, duration_ms.</summary>
    public static readonly EventId GridJobFailed = new(1403, nameof(GridJobFailed));
    /// <summary>A Grid job was closed. Attributes: job_id, remove_from_active_jobs, outcome, duration_ms.</summary>
    public static readonly EventId GridJobClosed = new(1404, nameof(GridJobClosed));
}
