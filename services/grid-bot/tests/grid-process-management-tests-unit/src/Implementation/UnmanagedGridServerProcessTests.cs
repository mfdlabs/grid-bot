namespace Grid.ProcessManagement.Tests.Unit.Implementation;

using System.Diagnostics;
using System.Net;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

public sealed class UnmanagedGridServerProcessTests
{
    [Fact]
    public void IdUsesWrappedProcessId()
    {
        using var process = Process.GetCurrentProcess();
        var rawProcess = new TestRawProcess(process);
        var instance = new UnmanagedGridServerProcess(NullLogger.Instance, rawProcess);

        Assert.Equal(process.Id.ToString(), instance.Id);
    }

    [Fact]
    public void KillDelegatesToWrappedProcess()
    {
        using var process = Process.GetCurrentProcess();
        var rawProcess = new TestRawProcess(process);
        var instance = new UnmanagedGridServerProcess(NullLogger.Instance, rawProcess);

        instance.Kill();

        Assert.True(rawProcess.KillCalled);
    }

    private sealed class TestRawProcess : IRawGridServerProcess
    {
        private readonly Process _process;

        public TestRawProcess(Process process) => _process = process;

        public bool KillCalled { get; private set; }
        public Process RawProcess => _process;
        public bool HasExited => _process.HasExited;
        public IPEndPoint EndPoint => new(IPAddress.Loopback, 45000);
        public bool IsDisposed => false;
        public void Kill() => KillCalled = true;
        public void SetLogger(Microsoft.Extensions.Logging.ILogger logger) { }
        public bool Start(string executableName, string workingDirectory = null, int port = 53640, int maxThreads = 0, long maxMemory = 0, string args = null) => false;
        public void Dispose() { }
    }
}
