namespace Grid.ProcessManagement.Core;

using System;
using System.Diagnostics.CodeAnalysis;

[SuppressMessage("Style", "GRID004:Place types in the appropriate folder", Justification = "This is a simple utility class for exponential backoff calculations.")]
internal static class ExponentialBackoff
{
    private const uint CeilingForMaxAttempts = 10;
    public static TimeSpan Multiply(this TimeSpan multiplicand, double multiplier)
        => TimeSpan.FromTicks((long)(multiplicand.Ticks * multiplier));

    public static TimeSpan CalculateBackoff(uint attempt, uint maxAttempts, TimeSpan baseDelay, TimeSpan maxDelay, Jitter jitter = Jitter.None) 
        => CalculateBackoff(attempt, maxAttempts, baseDelay, maxDelay, jitter, () => Random.Shared.NextDouble());

    private static TimeSpan CalculateBackoff(uint attempt, uint maxAttempts, TimeSpan baseDelay, TimeSpan maxDelay, Jitter jitter, Func<double> nextRandomDouble)
    {
        if (maxAttempts > CeilingForMaxAttempts) 
            throw new ArgumentOutOfRangeException($"{maxAttempts} must be less than or equal to {CeilingForMaxAttempts}");

        if (attempt > maxAttempts) attempt = maxAttempts;

        var multiplier = Math.Pow(2, (double)attempt - 1);
        var tickCount = (double)baseDelay.Ticks * multiplier;
        var delay = tickCount <= 0 || tickCount >= maxDelay.Ticks
            ? maxDelay
            : TimeSpan.FromTicks((long)tickCount);

        var random = nextRandomDouble();
        return jitter switch
        {
            Jitter.Full => delay.Multiply(random),
            Jitter.Equal => delay.Multiply(0.5 + random * 0.5),
            _ => delay
        };
    }
}
