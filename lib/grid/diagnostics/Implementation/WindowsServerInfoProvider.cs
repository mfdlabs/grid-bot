namespace Grid.Diagnostics;

using System;
using System.Runtime.Versioning;
using System.Runtime.InteropServices;

using Microsoft.Extensions.Logging;

using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.SystemInformation;

/// <summary>
/// Provides Windows server diagnostic values.
/// </summary>
internal sealed class WindowsServerInfoProvider : IServerInfoProvider
{
    private const float _BytesInGigabyte = 1073741824;

    /// <inheritdoc />
    public string GetKernelVersion(ILogger logger)
    {
        try
        {
            return Environment.OSVersion.Version.ToString();
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to read kernel version.");

            return null;
        }
    }

    /// <inheritdoc />
    public float GetTotalPhysicalMemoryInGigabytes(ILogger logger)
        => OperatingSystem.IsWindowsVersionAtLeast(5, 1, 2600)
            ? ExtractMemInfoValue("MemTotal", logger)
            : 0;

    /// <inheritdoc />
    public float GetAvailablePhysicalMemoryInGigabytes(ILogger logger)
        => OperatingSystem.IsWindowsVersionAtLeast(5, 1, 2600)
            ? ExtractMemInfoValue("MemAvailable", logger)
            : 0;

    /// <inheritdoc />
    public int GetPhysicalCoreCount(ILogger logger)
        => OperatingSystem.IsWindowsVersionAtLeast(6, 1)
            ? GetPhysicalCoreCountWindows(logger)
            : 0;

    [SupportedOSPlatform("Windows5.1.2600")]
    private static unsafe float ExtractMemInfoValue(string metric, ILogger logger)
    {
        try
        {
            MEMORYSTATUSEX lpState = new();

            lpState.dwLength = (uint)Marshal.SizeOf(lpState);

            if (!PInvoke.GlobalMemoryStatusEx(&lpState))
                throw new InvalidOperationException($"Error calling to Kernel32::GlobalMemoryStatusEx: {(WIN32_ERROR)Marshal.GetLastWin32Error()}");

            var memInfo = metric switch
            {
                "MemTotal" => lpState.ullTotalPhys,
                "MemAvailable" => lpState.ullAvailPhys,
                _ => (ulong)0,
            };

            return memInfo / _BytesInGigabyte;
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to read physical memory.");

            return 0;
        }
    }

    [SupportedOSPlatform("Windows6.1")]
    private static unsafe int GetPhysicalCoreCountWindows(ILogger logger)
    {
        uint bufferLength = 0;
        PInvoke.GetLogicalProcessorInformationEx(LOGICAL_PROCESSOR_RELATIONSHIP.RelationAll, null, ref bufferLength);

        var buffer = (SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX*)Marshal.AllocHGlobal((int)bufferLength);

        try
        {
            if (!PInvoke.GetLogicalProcessorInformationEx(LOGICAL_PROCESSOR_RELATIONSHIP.RelationAll, buffer, ref bufferLength))
            {
                logger?.LogError("Error calling to Kernel32::GetSystemTimes: {error}", (WIN32_ERROR)Marshal.GetLastWin32Error());

                return 0;
            }

            int physicalCoreCount = 0;
            int logicalCoreCount = 0;

            byte* ptr = (byte*)buffer;
            byte* endPtr = ptr + bufferLength;

            while (ptr < endPtr)
            {
                var information = (SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX*)ptr;

                if (information->Relationship == LOGICAL_PROCESSOR_RELATIONSHIP.RelationProcessorCore)
                {
                    physicalCoreCount++;
                    for (int i = 0; i < information->Anonymous.Processor.GroupCount; i++)
                        logicalCoreCount += CountBitsSet(information->Anonymous.Processor.GroupMask[i].Mask);
                }

                ptr += information->Size;
            }

            return physicalCoreCount * logicalCoreCount;
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Failed to read Windows physical core count.");
            return 0;
        }
        finally
        {
            if (buffer != null)
                Marshal.FreeHGlobal((IntPtr)buffer);
        }
    }

    private static int CountBitsSet(ulong value)
    {
        int count = 0;

        while (value != 0)
        {
            count += (int)(value & 1);
            value &= value - 1;
        }

        return count;
    }
}
