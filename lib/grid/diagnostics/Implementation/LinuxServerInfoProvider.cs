namespace Grid.Diagnostics;

using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;

/// <summary>
/// Provides Linux server diagnostic values.
/// </summary>
internal sealed class LinuxServerInfoProvider : IServerInfoProvider
{
    private const float _KiloBytesInGigabyte = 1048576;

    /// <inheritdoc />
    public string GetKernelVersion(ILogger logger)
    {
        try
        {
            return File.ReadAllText("/proc/version").Split(' ')[2];
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to read kernel version.");

            return null;
        }
    }

    /// <inheritdoc />
    public float GetTotalPhysicalMemoryInGigabytes(ILogger logger)
        => ExtractMemInfoValue("MemTotal", logger);

    /// <inheritdoc />
    public float GetAvailablePhysicalMemoryInGigabytes(ILogger logger)
        => ExtractMemInfoValue("MemAvailable", logger);

    /// <inheritdoc />
    public int GetPhysicalCoreCount(ILogger logger)
    {
        try
        {
            var cpuInfo = File.ReadAllLines("/proc/cpuinfo");
            var currentLine = cpuInfo.FirstOrDefault(line => line.StartsWith("cpu cores"));
            if (currentLine == null)
            {
                logger?.LogError("Unable to find cpu cores line(s) in /proc/cpuinfo");
                return 0;
            }

            var info = (from s in currentLine.Split(':')
                        select s.Trim()).ToArray();

            if (info.Length != 2)
            {
                logger?.LogError("Unable to parse 'cpu cores' line: {line}", currentLine);
                return 0;
            }

            if (!int.TryParse(info[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int num))
            {
                logger?.LogError("Unable to parse 'cpu cores' value: {value}", info[1]);
                return 0;
            }

            return (from line in cpuInfo
                    where line.StartsWith("physical id")
                    select line).Distinct().Count() * num;
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to read Linux physical core count.");
            return 0;
        }
    }

    internal static float ParseMemInfoValue(string metric, IEnumerable<string> lines)
    {
        var currentLine = lines.FirstOrDefault(line => line.StartsWith(metric)) ?? string.Empty;
        var value = new string(currentLine.Where(char.IsDigit).ToArray());

        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var memInfo)
            ? memInfo / _KiloBytesInGigabyte
            : 0;
    }

    private float ExtractMemInfoValue(string metric, ILogger logger)
    {
        try
        {
            return ParseMemInfoValue(metric, File.ReadAllLines("/proc/meminfo"));
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to read physical memory.");

            return 0;
        }
    }
}
