using System;

namespace Grid.Testing;

/// <summary>
/// Provides a shared no-op disposable logging scope.
/// </summary>
public sealed class NullScope : IDisposable
{
    /// <summary>
    /// Gets the shared no-op scope instance.
    /// </summary>
    public static NullScope Instance { get; } = new();

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
