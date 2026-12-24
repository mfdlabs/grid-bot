namespace Grid.PortManagement;

using System;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Net.NetworkInformation;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

/// <inheritdoc cref="IPortAllocator"/>
public class PortAllocator : IPortAllocator
{
    private const int InclusiveStartPort = 45000;
    private const int ExclusiveEndPort = 47000;
    private const int MaximumAttemptsToFindPort = 1000;

    private static readonly TimeSpan _portReusedForbiddenDuration = TimeSpan.FromSeconds(30);

    private readonly ILogger<PortAllocator> _logger;

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly object _sync = new();

    /// <summary>
    /// Construct a new instance of <see cref="PortAllocator"/>
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="logger"/> cannot be null.
    /// </exception>
    public PortAllocator(ILogger<PortAllocator> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc cref="IPortAllocator.RemovePortFromCacheIfExists(int)"/>
    public void RemovePortFromCacheIfExists(int port) => _cache.Remove(port.ToString());

    /// <inheritdoc cref="IPortAllocator.FindNextAvailablePort"/>
    public int FindNextAvailablePort()
    {
        var sw = Stopwatch.StartNew();
        var attempts = 0;

        lock (_sync)
        {
            for (int i = 0; i < MaximumAttemptsToFindPort; i++)
            {
                attempts = i + 1;
                var port = Random.Shared.Next(InclusiveStartPort, ExclusiveEndPort);

                if (IsPortInUse(port))
                {
                    _logger.LogDebug(
                        "Port allocation candidate rejected; port={port}, attempt={attempt}, outcome={outcome}",
                        port,
                        attempts,
                        "in_use");
                    
                    continue;
                }

                if (_cache.Get(port.ToString()) == null)
                {
                    _cache.Set(port.ToString(), string.Empty, DateTime.Now.Add(_portReusedForbiddenDuration));

                    sw.Stop();
                    _logger.LogInformation(
                        "Port allocation completed; port={port}, attempts={attempts}, duration_ms={duration_ms}, outcome={outcome}",
                        port,
                        attempts,
                        sw.ElapsedMilliseconds,
                        "allocated"
                    );

                    return port;
                }

                _logger.LogDebug(
                    "Port allocation candidate rejected; port={port}, attempt={attempt}, recent_port_count={recent_port_count}, outcome={outcome}",
                    port,
                    attempts,
                    _cache.Count,
                    "recently_used");
            }
        }

        sw.Stop();

        _logger.LogError(
            "Port allocation failed; attempts={attempts}, duration_ms={duration_ms}, outcome=exhausted",
            attempts,
            sw.ElapsedMilliseconds);
        throw new TimeoutException(string.Format("Failed to find an open port. Time taken = {0} ms", sw.ElapsedMilliseconds));
    }

    private static bool IsPortInUse(int port)
        => (from listener in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners() select listener.Port).Contains(port);
}
