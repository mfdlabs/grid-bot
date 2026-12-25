namespace Grid.Bot.Tests.Unit.Extensions;

using System;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

using Grid.Bot.ClientSettings;
using Grid.Bot.Extensions;

using Logging;
using CustomLogger = Logging.ILogger;

/// <summary>
/// Tests for <see cref="IServiceCollectionExtensions"/>.
/// </summary>
public sealed class IServiceCollectionExtensionsTests
{
    /// <summary>
    /// Verifies that the custom logger remains registered.
    /// </summary>
    [Fact]
    public void AddGlobalLogger_RegistersCustomLogger()
    {
        using var provider = CreateProvider();

        var logger = provider.GetRequiredService<CustomLogger>();

        Assert.IsType<Logger>(logger);
    }

    /// <summary>
    /// Verifies that Microsoft logger services are registered.
    /// </summary>
    [Fact]
    public void AddGlobalLogger_RegistersMicrosoftLoggers()
    {
        using var provider = CreateProvider();

        Assert.NotNull(provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger>());
        Assert.NotNull(provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<IServiceCollectionExtensionsTests>>());
    }

    /// <summary>
    /// Verifies that the compatibility bridge maps M.E.L. trace to the legacy verbose level.
    /// </summary>
    [Fact]
    public void AddGlobalLogger_MapsTraceToLegacyVerbose()
    {
        using var provider = CreateProvider(
            options => options.DefaultLoggerLevel = Microsoft.Extensions.Logging.LogLevel.Trace);

        var logger = Assert.IsType<Logger>(provider.GetRequiredService<CustomLogger>());

        Assert.Equal(LogLevel.Verbose, logger.LogLevel);
    }

    private static ServiceProvider CreateProvider(Action<GlobalOptions> configure = null)
    {
        var services = new ServiceCollection();

        services
            .AddOptions<GlobalOptions>()
            .Configure(options => configure?.Invoke(options));
        services.AddGlobalLogger();

        return services.BuildServiceProvider();
    }
}
