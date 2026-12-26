namespace Grid.ProcessManagement.Core.Tests.Unit.Implementation;

using System;

using Xunit;

using Grid.ProcessManagement.Core;

/// <summary>
/// Tests exponential-backoff calculations.
/// </summary>
public sealed class ExponentialBackoffTests
{
    /// <summary>
    /// Verifies the base delay doubles with each attempt.
    /// </summary>
    [Fact]
    public void CalculateBackoffUsesExponentialDelay()
    {
        var baseDelay = TimeSpan.FromSeconds(1);
        var maxDelay = TimeSpan.FromSeconds(30);

        Assert.Equal(TimeSpan.FromMilliseconds(500), ExponentialBackoff.CalculateBackoff(0, 3, baseDelay, maxDelay));
        Assert.Equal(TimeSpan.FromSeconds(1), ExponentialBackoff.CalculateBackoff(1, 3, baseDelay, maxDelay));
        Assert.Equal(TimeSpan.FromSeconds(2), ExponentialBackoff.CalculateBackoff(2, 3, baseDelay, maxDelay));
        Assert.Equal(TimeSpan.FromSeconds(8), ExponentialBackoff.CalculateBackoff(3, 3, TimeSpan.FromSeconds(2), maxDelay));
    }

    /// <summary>
    /// Verifies delay calculations are capped.
    /// </summary>
    [Fact]
    public void CalculateBackoffIsCappedAndClampsAttempt()
    {
        var baseDelay = TimeSpan.FromSeconds(1);
        var maxDelay = TimeSpan.FromSeconds(5);

        Assert.Equal(TimeSpan.FromSeconds(4), ExponentialBackoff.CalculateBackoff(10, 3, baseDelay, maxDelay));
        Assert.Equal(maxDelay, ExponentialBackoff.CalculateBackoff(3, 3, TimeSpan.FromMinutes(1), maxDelay));
    }

    /// <summary>
    /// Verifies excessive maximum attempts are rejected.
    /// </summary>
    [Fact]
    public void CalculateBackoffRejectsTooManyAttempts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ExponentialBackoff.CalculateBackoff(1, 11, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30)));
    }

    /// <summary>
    /// Verifies full and equal jitter remain within the expected range.
    /// </summary>
    /// <param name="jitterValue">The jitter enum value to test.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void CalculateBackoffAppliesJitter(int jitterValue)
    {
        var jitter = (Jitter)jitterValue;
        var delay = ExponentialBackoff.CalculateBackoff(
            2,
            3,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(30),
            jitter);

        Assert.InRange(delay, TimeSpan.Zero, TimeSpan.FromSeconds(2));
        if (jitter == Jitter.Equal)
            Assert.True(delay >= TimeSpan.FromSeconds(1));
    }
}
