namespace Grid.ProcessManagement.Core.Tests.Unit.Implementation;

using Xunit;

using Grid.ProcessManagement.Core;

/// <summary>
/// Tests resource allocation tracking behavior.
/// </summary>
public sealed class ResourceAllocationTrackerTests
{
    /// <summary>
    /// Verifies allocations are accepted until limits are reached.
    /// </summary>
    [Fact]
    public void IsResourceAvailableChecksCpuThreadsAndMemory()
    {
        var tracker = new ResourceAllocationTracker(
            4,
            8,
            1024,
            () => true,
            () => true,
            () => true,
            () => 1,
            () => 1,
            () => 1);

        tracker.UpdateResourceAllocation(new GridServerResource(3.5, 7, 900));

        var cpu = tracker.IsResourceAvailable(new GridServerResource(1, 0, 0));
        var threads = tracker.IsResourceAvailable(new GridServerResource(0, 2, 0));
        var memory = tracker.IsResourceAvailable(new GridServerResource(0, 0, 200));

        Assert.Equal(JobRejectionReason.CpuAllocationExceeded, cpu.rejectionReason);
        Assert.Equal(JobRejectionReason.ThreadsAllocationExceeded, threads.rejectionReason);
        Assert.Equal(JobRejectionReason.MemoryAllocationExceeded, memory.rejectionReason);
        Assert.True(tracker.IsResourceAvailable(new GridServerResource(0.4, 0, 0)).success);
    }

    /// <summary>
    /// Verifies disabled allocation checks do not reject resources.
    /// </summary>
    [Fact]
    public void DisabledAllocationChecksAlwaysAcceptResources()
    {
        var tracker = new ResourceAllocationTracker();
        var resource = new GridServerResource(100, 100, 100);

        var result = tracker.IsResourceAvailable(resource);

        Assert.True(result.success);
        Assert.Null(result.rejectionReason);
    }

    /// <summary>
    /// Verifies reset clears all allocated resources.
    /// </summary>
    [Fact]
    public void ResetResourceAllocationClearsAllocatedValues()
    {
        var tracker = new ResourceAllocationTracker();
        tracker.UpdateResourceAllocation(new GridServerResource(2, 4, 512));

        tracker.ResetResourceAllocation();

        Assert.Equal(0, tracker.AllocatedPhysicalCores);
        Assert.Equal(0, tracker.AllocatedThreads);
        Assert.Equal(0, tracker.AllocatedMemoryInMegabytes);
    }

    /// <summary>
    /// Verifies JSON status includes allocation values.
    /// </summary>
    [Fact]
    public void ToJsonStringIncludesAllocationStatus()
    {
        var tracker = new ResourceAllocationTracker(4, 8, 1024,
            () => true, () => true, () => true, () => 1.5, () => 1.5, () => 1.5);

        tracker.UpdateResourceAllocation(new GridServerResource(2, 4, 512));
        var json = tracker.ToJsonString();

        Assert.Contains("\"AllocatedPhysicalCores\": 2.0", json);
        Assert.Contains("\"AllocatedThreads\": 4", json);
        Assert.Contains("\"AllocatedMemoryInMegabytes\": 512", json);
        Assert.Contains("\"CpuOverAllocationRatio\": 1.5", json);
    }
}
