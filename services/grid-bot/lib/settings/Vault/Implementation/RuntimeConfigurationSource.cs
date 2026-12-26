namespace Grid.Bot;

using Microsoft.Extensions.Configuration;

/// <summary>
/// A configuration source holding values written at runtime.
/// </summary>
public class RuntimeConfigurationSource : IConfigurationSource
{
    /// <summary>
    /// Gets the provider this source builds.
    /// </summary>
    public RuntimeConfigurationProvider Provider { get; } = new();

    /// <inheritdoc/>
    public IConfigurationProvider Build(IConfigurationBuilder builder) => Provider;
}
