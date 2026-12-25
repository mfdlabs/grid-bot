namespace Grid.Bot.Settings.Tests.Unit.Vault;

using System;

using Xunit;
using Microsoft.Extensions.Logging;

using Grid.Bot;
using Grid.Testing;

/// <summary>
/// Tests structured Vault settings write logging.
/// </summary>
public sealed class SettingsWriterLoggingTests
{
    /// <summary>
    /// Verifies settings write start logs safe operation metadata.
    /// </summary>
    [Fact]
    public void LogWriteStarted_UsesSafeFields()
    {
        var logger = new CapturingCategoryLogger<SettingsWriter>();

        SettingsWriter.LogWriteStarted(logger, "Maintenance", "maintenance", 2, true);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.SettingsWriteStarted.Id, entry.EventId.Id);
        Assert.Equal("SettingsWriteStarted", entry.EventId.Name);
        Assert.Equal("Maintenance", entry.Fields["section"]);
        Assert.Equal("maintenance", entry.Fields["path"]);
        Assert.Equal(2, entry.Fields["value_count"]);
        Assert.Equal(true, entry.Fields["vault_enabled"]);
    }

    /// <summary>
    /// Verifies settings write failures preserve the exception without logging values.
    /// </summary>
    [Fact]
    public void LogWriteFailed_PreservesException()
    {
        var logger = new CapturingCategoryLogger<SettingsWriter>();
        var exception = new InvalidOperationException("Vault unavailable");

        SettingsWriter.LogWriteFailed(logger, "Maintenance", 1, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.SettingsWriteFailed.Id, entry.EventId.Id);
        Assert.Equal("Maintenance", entry.Fields["section"]);
        Assert.Equal(1, entry.Fields["value_count"]);
        Assert.DoesNotContain("value", entry.Fields.Keys);
        Assert.Same(exception, entry.Exception);
    }

}
