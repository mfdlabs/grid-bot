namespace Grid.Bot.Commands.Tests.Unit.Modules.Unified;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Xunit;

using Grid.Bot.UnifiedCommands.Public;
using Grid.Bot.Utility;

using Logging;

/// <summary>
/// Tests script execution correlation metadata.
/// </summary>
public sealed class ExecuteScriptScopeTests
{
    /// <summary>
    /// Verifies scope metadata contains only the execution identifier and optional hash.
    /// </summary>
    [Fact]
    public void CreateScriptScope_ContainsCorrelationMetadata()
    {
        var fields = ExecuteScript.CreateScriptScope("execution-123", "hash-456");

        Assert.Equal(
            new Dictionary<string, object>
            {
                ["script_execution_id"] = "execution-123",
                ["script_hash"] = "hash-456"
            },
            fields.ToDictionary(pair => pair.Key, pair => pair.Value)
        );
        Assert.DoesNotContain("return", string.Join(';', fields.Select(field => field.Value)));
    }

    /// <summary>
    /// Verifies the normalized script hash is stable and does not expose script contents.
    /// </summary>
    [Fact]
    public void GetScriptHash_IsStable()
    {
        const string script = "return 1";

        var first = ExecuteScript.GetScriptHash(script);
        var second = ExecuteScript.GetScriptHash(script);

        Assert.Equal(first, second);
        Assert.Equal(64, first.Length);
        Assert.DoesNotContain(script, first);
    }

    /// <summary>
    /// Verifies Microsoft logging scope metadata flows through asynchronous work.
    /// </summary>
    [Fact]
    public async Task MicrosoftLoggerScope_FlowsAcrossAsyncWork()
    {
        var concurrentLoggingEnabled = Logger.ConcurrentLoggingEnabled;
        Logger.ConcurrentLoggingEnabled = false;

        using var customLogger = new Logger($"script_scope_{Guid.NewGuid():N}", () => LogLevel.Verbose, false, false);
        using var provider = new MicrosoftLoggerProvider(customLogger);
        var logger = provider.CreateLogger("Grid.Bot.Commands.Tests");
        var written = new List<string>();

        void OnLogWritten(LogLevel level, string name, string message) => written.Add(message);
        Logger.LogWritten += OnLogWritten;

        try
        {
            using (logger.BeginScope(ExecuteScript.CreateScriptScope("execution-123", "hash-456")))
            {
                await Task.Run(() => logger.Log(
                    Microsoft.Extensions.Logging.LogLevel.Information,
                    new Microsoft.Extensions.Logging.EventId(1, "Script"),
                    "downstream",
                    null,
                    (state, _) => state));
            }

            var message = Assert.Single(written);
            Assert.Contains("script_execution_id=execution-123", message);
            Assert.Contains("script_hash=hash-456", message);
            Assert.DoesNotContain("return", message);
        }
        finally
        {
            Logger.LogWritten -= OnLogWritten;
            Logger.ConcurrentLoggingEnabled = concurrentLoggingEnabled;
        }
    }
}
