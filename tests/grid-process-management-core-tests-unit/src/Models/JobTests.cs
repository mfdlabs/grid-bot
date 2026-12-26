namespace Grid.ProcessManagement.Core.Tests.Unit.Models;

using Xunit;

using Grid.ProcessManagement.Core;

/// <summary>
/// Tests core Grid job models.
/// </summary>
public sealed class JobTests
{
    /// <summary>
    /// Verifies basic job identity and value semantics.
    /// </summary>
    [Fact]
    public void JobIdentityAndStringRepresentationsArePreserved()
    {
        var first = new Job("job-1");
        var same = new Job("job-1");
        var different = new Job("job-2");

        Assert.True(first.Equals(same));
        Assert.False(first.Equals(different));
        Assert.Equal(first.GetHashCode(), same.GetHashCode());
        Assert.Equal("Job ID = job-1", first.ToString());
    }

    /// <summary>
    /// Verifies game-job place metadata.
    /// </summary>
    [Fact]
    public void GameJobPreservesPlaceId()
    {
        var job = new GameJob("game-job", 1234);

        Assert.Equal("game-job", job.Id);
        Assert.Equal(1234, job.PlaceId);
        Assert.Equal("Job ID = game-job, PlaceID = 1234", job.ToString());
    }

    /// <summary>
    /// Verifies resource-job metadata and string representation.
    /// </summary>
    [Fact]
    public void GridServerResourceJobPreservesResourceLimits()
    {
        var job = new GridServerResourceJob("container", "game", 100000, 1.5, 4, 512);

        Assert.Equal("game", job.Id);
        Assert.Equal("container", job.ContainerId);
        Assert.Equal("game", job.GameId);
        Assert.Equal(100000, job.SchedulerCpuPeriod);
        Assert.Equal(1.5, job.MaximumCores);
        Assert.Equal(4, job.MaximumThreads);
        Assert.Equal(512, job.MaximumMemoryInMegabytes);
    }

    /// <summary>
    /// Verifies resource values and formatting.
    /// </summary>
    [Fact]
    public void GridServerResourcePreservesValues()
    {
        var resource = new GridServerResource(2.5, 8, 1024);

        Assert.Equal(2.5, resource.Cores);
        Assert.Equal(8, resource.Threads);
        Assert.Equal(1024, resource.MemoryMB);
        Assert.Equal("Cores: 2.5, Threads: 8, MemoryMB: 1024", resource.ToString());
    }
}
