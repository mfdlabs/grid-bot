namespace Grid.Bot.Commands.Tests.Unit.Implementation;

using System;

using Xunit;

using Microsoft.Extensions.Logging;

using Grid.Testing;
using Grid.Bot.Commands;

/// <summary>
/// Tests structured job lifecycle logging.
/// </summary>
public sealed class JobManagerLoggingTests
{
    /// <summary>
    /// Verifies that job acquisition logs its lifecycle fields.
    /// </summary>
    [Fact]
    public void LogAcquire_LogsStructuredFields()
    {
        var logger = new CapturingLogger();

        JobManager.LogAcquire(
            logger,
            "job-123",
            "rejected",
            "NoReadyInstance",
            waitForReadyInstance: true,
            addToActiveJobs: false,
            TimeSpan.FromMilliseconds(12));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.GridJobAcquired.Id, entry.EventId.Id);
        Assert.Equal("GridJobAcquired", entry.EventId.Name);
        Assert.Equal("job-123", entry.Fields["grid_job_id"]);
        Assert.Equal("rejected", entry.Fields["outcome"]);
        Assert.Equal("NoReadyInstance", entry.Fields["rejection_reason"]);
        Assert.Equal(true, entry.Fields["wait_for_ready_instance"]);
        Assert.Equal(false, entry.Fields["add_to_active_jobs"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
    }

    /// <summary>
    /// Verifies that job close logging preserves exceptions.
    /// </summary>
    [Fact]
    public void LogClose_LogsException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("failed");

        JobManager.LogClose(logger, "job-123", "exception", true, TimeSpan.FromMilliseconds(8), exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.GridJobClosed.Id, entry.EventId.Id);
        Assert.Equal("exception", entry.Fields["outcome"]);
        Assert.Equal(true, entry.Fields["remove_from_active_jobs"]);
        Assert.Equal(8L, entry.Fields["duration_ms"]);
        Assert.Same(exception, entry.Exception);
    }

}
