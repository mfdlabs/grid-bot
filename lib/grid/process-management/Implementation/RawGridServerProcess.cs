namespace Grid.ProcessManagement;

using System;
using System.IO;
using System.Net;
using System.Diagnostics;

using Microsoft.Extensions.Logging;

/// <inheritdoc cref="IRawGridServerProcess"/>
[DebuggerDisplay($"{{{nameof(ToString)}(), nq}}")]
internal class RawGridServerProcess : IRawGridServerProcess, IDisposable
{
    private Process _process;
    private IPEndPoint _endpoint;

    private ILogger _logger;
    private bool _disposed;

    /// <summary>
    /// Construct a new instance of <see cref="RawGridServerProcess"/>
    /// </summary>
    public RawGridServerProcess() { }

    /// <summary>
    /// Construct a new instance of <see cref="RawGridServerProcess"/>
    /// </summary>
    /// <param name="process">The <see cref="Process"/></param>
    /// <param name="port">The port.</param>
    /// <exception cref="ArgumentNullException"><paramref name="process"/> cannot be null.</exception>
    public RawGridServerProcess(Process process, int port)
    {
        _process = process ?? throw new ArgumentNullException(nameof(process));
        _endpoint = new IPEndPoint(IPAddress.Loopback, port);
    }

    /// <summary>
    /// Construct a new instance of <see cref="RawGridServerProcess"/>
    /// </summary>
    /// <param name="process">The <see cref="Process"/></param>
    /// <param name="endPoint">The <see cref="IPEndPoint"/></param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="process"/> cannot be null.
    /// - <paramref name="endPoint"/> cannot be null.
    /// </exception>
    public RawGridServerProcess(Process process, IPEndPoint endPoint)
    {
        _process = process ?? throw new ArgumentNullException(nameof(process));
        _endpoint = endPoint ?? throw new ArgumentNullException(nameof(endPoint));
    }

    /// <inheritdoc cref="IRawGridServerProcess.RawProcess"/>
    public Process RawProcess => _process;

    /// <inheritdoc cref="IRawGridServerProcess.HasExited"/>
    public bool HasExited => _disposed || _process.SafeGetHasExited();

    /// <inheritdoc cref="IRawGridServerProcess.EndPoint"/>
    public IPEndPoint EndPoint => _endpoint;

    /// <inheritdoc cref="IRawGridServerProcess.IsDisposed"/>
    public bool IsDisposed => _disposed;

    /// <inheritdoc cref="IRawGridServerProcess.SetLogger(ILogger)"/>
    public void SetLogger(ILogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc cref="IRawGridServerProcess.Kill"/>
    public void Kill()
    {
        var (didClose, errorCode) = _process.ForceKill();

        _logger?.Information(
            "Raw grid server process kill completed; process_id={0}, closed={1}, error_code={2}",
            _process.Id,
            didClose,
            errorCode);
    }

    /// <inheritdoc cref="Process.ToString"/>
    public override string ToString() => $"[{_process.ProcessName} ({_process.Id}) @ {_endpoint}]";

    /// <inheritdoc cref="IDisposable.Dispose"/>
    public void Dispose()
    {
        if (_disposed) return;

        GC.SuppressFinalize(this);

        _process?.Dispose();
        _process = null;

        _disposed = true;

        _logger?.Debug(
            "Raw grid server process disposed; endpoint={0}",
            _endpoint);
    }

    /// <inheritdoc cref="IRawGridServerProcess.Start(string, string, int, int, long, string)"/>
    public bool Start(
        string executableName,
        string workingDirectory = null,
        int port = 53640,
        int maxThreads = 0,
        long maxMemoryInBytes = 0,
        string args = null
    )
    {
        if (!HasExited)
        {
            _logger?.Debug(
                "Raw grid server process start skipped; endpoint={0}, outcome=already_running",
                _endpoint);
            return true;
        }

        if (TcpHealthCheck.GetProcessByHostnameAndPort(IPAddress.Loopback.ToString(), port, out var proc))
        {
            _endpoint = new IPEndPoint(IPAddress.Loopback, port);
            _process = proc;

            _logger?.Information(
                "Raw grid server process adopted; process_id={0}, port={1}, outcome=existing_process",
                proc.Id,
                port);
            return true;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = !string.IsNullOrEmpty(workingDirectory)
                ? Path.Combine(workingDirectory, executableName)
                : executableName,
            UseShellExecute = true,
            CreateNoWindow = false
        };

        if (!string.IsNullOrEmpty(workingDirectory))
            startInfo.WorkingDirectory = workingDirectory;
        else
            startInfo.WorkingDirectory = Directory.GetCurrentDirectory();

        if (!string.IsNullOrEmpty(args))
            startInfo.Arguments = args;
        else
            startInfo.Arguments = $"{port} -Console -Verbose";

        if (maxThreads > 0)
            startInfo.Environment.Add("MAXIMUM_THREADS", maxThreads.ToString());

        int maxMemory = (int)(maxMemoryInBytes / 1048576);
        if (maxMemory > 0)
            startInfo.Environment.Add("MAXIMUM_MEMORY", maxMemory.ToString());

        _endpoint = new IPEndPoint(IPAddress.Loopback, port);

        try
        {
            _process = Process.Start(startInfo);

            var started = !_process.HasExited;
            _logger?.Information(
                "Raw grid server process start completed; process_id={0}, port={1}, outcome={2}",
                _process.Id,
                port,
                started ? "started" : "exited");
            return started;
        }
        catch (Exception ex)
        {
            _logger?.Error(
                ex,
                $"Raw grid server process start failed; port={port}, outcome=exception");
            throw;
        }
    }
}
