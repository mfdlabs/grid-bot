namespace Grid.Bot.ClientSettings.Tests.Unit.ClientSettings;

using System;

using Xunit;

using Grid.Testing;
using Grid.Bot.ClientSettings;

/// <summary>
/// Tests structured client-settings lifecycle logging.
/// </summary>
public sealed class ClientSettingsFactoryLoggingTests
{
    /// <summary>
    /// Verifies refresh completion logs counts and duration without setting values.
    /// </summary>
    [Fact]
    public void LogRefreshCompleted_UsesSafeFields()
    {
        var logger = new CapturingCategoryLogger<ClientSettingsFactory>();

        ClientSettingsFactory.LogRefreshCompleted(logger, 3, TimeSpan.FromMilliseconds(12), "success");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ClientSettingsRefreshCompleted.Id, entry.EventId.Id);
        Assert.Equal(3, entry.Fields["application_count"]);
        Assert.Equal(12L, entry.Fields["duration_ms"]);
        Assert.Equal("success", entry.Fields["outcome"]);
    }

    /// <summary>
    /// Verifies client-settings write failures preserve exceptions.
    /// </summary>
    [Fact]
    public void LogWriteFailed_PreservesException()
    {
        var logger = new CapturingCategoryLogger<ClientSettingsFactory>();
        var exception = new InvalidOperationException("write failed");

        ClientSettingsFactory.LogWriteFailed(logger, "Example", 2, exception);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(Grid.Bot.Observability.LogEventCatalog.ClientSettingsWriteFailed.Id, entry.EventId.Id);
        Assert.Equal("Example", entry.Fields["application"]);
        Assert.Equal(2, entry.Fields["setting_count"]);
        Assert.Same(exception, entry.Exception);
    }

}
