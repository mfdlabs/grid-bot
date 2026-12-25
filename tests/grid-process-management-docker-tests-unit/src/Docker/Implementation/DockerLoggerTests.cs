namespace Grid.ProcessManagement.Docker.Tests.Unit.Docker.Implementation;

using global::Docker.DotNet.Models;

using Xunit;
using Microsoft.Extensions.Logging;

using Grid.Testing;

/// <summary>
/// Tests for the <see cref="DockerLogger"/> class.
/// </summary>
public sealed class DockerLoggerTests
{
    /// <summary>
    /// Verifies Docker progress logs contain safe metadata without progress content.
    /// </summary>
    [Fact]
    public void ReportLogsSafeStructuredProgressMetadata()
    {
        var logger = new CapturingLogger();
        var dockerLogger = new DockerLogger(logger);

        dockerLogger.Report(new JSONMessage
        {
            Status = "Downloading",
            ProgressMessage = "secret content that must not be logged"
        });

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Contains("status", entry.Fields.Keys);
        Assert.Contains("progress_message_length", entry.Fields.Keys);
        Assert.DoesNotContain("secret content that must not be logged", entry.Message);
    }

}
