namespace Grid.Bot.Tests.Unit.Extensions;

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

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();

        services.AddOptions<GlobalOptions>();
        services.AddGlobalLogger();

        return services.BuildServiceProvider();
    }
}
