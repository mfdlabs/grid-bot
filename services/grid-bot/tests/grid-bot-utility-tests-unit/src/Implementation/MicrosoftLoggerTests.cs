namespace Grid.Bot.Utility.Tests.Unit.Implementation;

using System;
using System.Collections.Generic;
using System.Diagnostics;

using Xunit;

using Grid.Bot.Utility;

using Logging;

/// <summary>
/// Tests for forwarding Microsoft.Extensions.Logging records to the custom logger.
/// </summary>
public sealed class MicrosoftLoggerTests
{
    /// <summary>
    /// Verifies that category, event, activity, and scope context is forwarded.
    /// </summary>
    [Fact]
    public void Log_ForwardsMicrosoftContext()
    {
        var concurrentLoggingEnabled = Logger.ConcurrentLoggingEnabled;
        Logger.ConcurrentLoggingEnabled = false;

        var loggerName = $"ms_logger_{Guid.NewGuid():N}";
        using var customLogger = new Logger(loggerName, () => LogLevel.Verbose, false, false);
        using var provider = new MicrosoftLoggerProvider(customLogger);
        var logger = provider.CreateLogger("Grid.Bot.Tests.Category");
        var written = new List<(LogLevel Level, string Name, string Message)>();

        void OnLogWritten(LogLevel level, string name, string message) => written.Add((level, name, message));
        Logger.LogWritten += OnLogWritten;

        try
        {
            using var activity = new Activity("test").SetIdFormat(ActivityIdFormat.W3C).Start();
            using (logger.BeginScope(new Dictionary<string, object> { ["request_id"] = "request-123" }))
            {
                logger.Log(
                    Microsoft.Extensions.Logging.LogLevel.Information,
                    new Microsoft.Extensions.Logging.EventId(17, "Started"),
                    "hello",
                    null,
                    (state, _) => state
                );
            }

            var record = Assert.Single(written);
            Assert.Equal(LogLevel.Information, record.Level);
            Assert.Equal(loggerName, record.Name);
            Assert.Contains("category=Grid.Bot.Tests.Category", record.Message);
            Assert.Contains("event_id=17", record.Message);
            Assert.Contains("event_name=Started", record.Message);
            Assert.Contains($"trace_id={activity.TraceId}", record.Message);
            Assert.Contains($"span_id={activity.SpanId}", record.Message);
            Assert.Contains("scope=request_id=request-123", record.Message);
            Assert.EndsWith(" hello", record.Message);
        }
        finally
        {
            Logger.LogWritten -= OnLogWritten;
            Logger.ConcurrentLoggingEnabled = concurrentLoggingEnabled;
        }
    }
}
