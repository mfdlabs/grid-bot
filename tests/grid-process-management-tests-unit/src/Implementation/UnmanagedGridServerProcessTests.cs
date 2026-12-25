namespace Grid.ProcessManagement.Tests.Unit.Implementation;

using System.Net;
using System.Diagnostics;

using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>
/// Tests for the <see cref="UnmanagedGridServerProcess"/> class.
/// </summary>
public sealed class UnmanagedGridServerProcessTests
{
    private sealed class TestRawProcess : IRawGridServerProcess
    {
        private readonly Process _process;

        public bool KillCalled { get; private set; }
        public Process RawProcess => _process;
        public bool HasExited => _process.HasExited;
        public IPEndPoint EndPoint => new(IPAddress.Loopback, 45000);
        public bool IsDisposed => false;

        public TestRawProcess(Process process) => _process = process;

        public void Kill() => KillCalled = true;
        public void SetLogger(Microsoft.Extensions.Logging.ILogger logger) { }
        public bool Start(string executableName, string workingDirectory = null, int port = 53640, int maxThreads = 0, long maxMemory = 0, string args = null) => false;
        public void Dispose() { }
    }

    /// <summary>
    /// Verifies the <see cref="UnmanagedGridServerProcess.Id"/> property uses the wrapped process ID.
    /// </summary>
    [Fact]
    public void IdUsesWrappedProcessId()
    {
        using var process = Process.GetCurrentProcess();
        var rawProcess = new TestRawProcess(process);
        var instance = new UnmanagedGridServerProcess(NullLogger.Instance, rawProcess);

        Assert.Equal(process.Id.ToString(), instance.Id);
    }

    /// <summary>
    /// Verifies the <see cref="UnmanagedGridServerProcess.Kill"/> method delegates to the wrapped process.
    /// </summary>
    [Fact]
    public void KillDelegatesToWrappedProcess()
    {
        using var process = Process.GetCurrentProcess();
        var rawProcess = new TestRawProcess(process);
        var instance = new UnmanagedGridServerProcess(NullLogger.Instance, rawProcess);

        instance.Kill();

        Assert.True(rawProcess.KillCalled);
    }
}
