namespace Grid.Bot.Commands.Tests.Unit.Modules.Unified;

using System;

using Xunit;
using Microsoft.Extensions.Logging;

using Grid.Testing;
using Grid.Bot.UnifiedCommands.Public;

/// <summary>
/// Tests structured execute-script lifecycle logging.
/// </summary>
public sealed class ExecuteScriptLoggingTests
{
    /// <summary>
    /// Verifies rejection logging contains stable lifecycle fields.
    /// </summary>
    [Fact]
    public void LogRejected_LogsStructuredFields()
    {
        var logger = new CapturingLogger();

        ExecuteScript.LogRejected(
            logger,
            "interaction",
            "TestContext",
            "global_rate_limit",
            TimeSpan.FromMilliseconds(12),
            "hash");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ScriptRejected.Id, entry.EventId.Id);
        Assert.Equal("ScriptRejected", entry.EventId.Name);
        Assert.Equal("rejected", entry.Fields["outcome"]);
        Assert.Equal("interaction", entry.Fields["source"]);
        Assert.Equal("TestContext", entry.Fields["context_type"]);
        Assert.Equal("global_rate_limit", entry.Fields["rejection_reason"]);
        Assert.Equal("hash", entry.Fields["script_hash"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
    }

    /// <summary>
    /// Verifies failure logging preserves the exception and does not require script contents.
    /// </summary>
    [Fact]
    public void LogFailed_PreservesException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidOperationException("failed");

        ExecuteScript.LogFailed(
            logger,
            "command",
            "TestContext",
            "exception",
            TimeSpan.FromMilliseconds(8),
            exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ScriptFailed.Id, entry.EventId.Id);
        Assert.Equal("exception", entry.Fields["outcome"]);
        Assert.Equal(8L, entry.Fields["duration_ms"]);
        Assert.DoesNotContain("script", entry.Fields.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Same(exception, entry.Exception);
    }

    /// <summary>
    /// Verifies completion logging preserves the outcome and optional hash.
    /// </summary>
    [Fact]
    public void LogCompleted_LogsOutcome()
    {
        var logger = new CapturingLogger();

        ExecuteScript.LogCompleted(
            logger,
            "command",
            "TestContext",
            "success",
            TimeSpan.FromMilliseconds(4));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ScriptCompleted.Id, entry.EventId.Id);
        Assert.Equal("ScriptCompleted", entry.EventId.Name);
        Assert.Equal("success", entry.Fields["outcome"]);
        Assert.Equal(4L, entry.Fields["duration_ms"]);
        Assert.DoesNotContain("script_hash", entry.Fields.Keys);
    }

}
