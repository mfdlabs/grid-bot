namespace Grid.PortManagement.Tests.Unit.Implementation;

using System;

using Xunit;
using Microsoft.Extensions.Logging;

using Grid.Testing;

/// <summary>
/// Tests for the <see cref="PortAllocator"/> class.
/// </summary>
public sealed class PortAllocatorTests
{
    /// <summary>
    /// Verifies construction requires an M.E.L. logger.
    /// </summary>
    [Fact]
    public void ConstructorRejectsNullLogger()
    {
        Assert.Throws<ArgumentNullException>(() => new PortAllocator(null));
    }

    /// <summary>
    /// Verifies allocation returns a valid port and emits structured fields.
    /// </summary>
    [Fact]
    public void FindNextAvailablePortReturnsPortInConfiguredRangeAndLogsStructuredOutcome()
    {
        var logger = new CapturingCategoryLogger<PortAllocator>();
        var allocator = new PortAllocator(logger);

        var port = allocator.FindNextAvailablePort();

        Assert.InRange(port, 45000, 46999);
        var log = Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Information);
        Assert.Contains("port", log.Fields.Keys);
        Assert.Contains("attempts", log.Fields.Keys);
        Assert.Contains("duration_ms", log.Fields.Keys);
        Assert.Contains("outcome", log.Fields.Keys);
    }

}
