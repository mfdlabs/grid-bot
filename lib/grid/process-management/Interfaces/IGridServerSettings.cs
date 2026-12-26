namespace Grid.ProcessManagement;

using System.Diagnostics.CodeAnalysis;

using Core;

/// <summary>
/// Represents the Grid Server settings.
/// </summary>
[SuppressMessage("Style", "GRID006:Match the filename to the type", Justification = "Provides clarity with usage not by file name.")]
public interface IGridServerProcessSettings : IJobManagerSettings
{
    /// <summary>
    /// Gets the name of the executable used by process-based grid-servers.
    /// </summary>
    string GridServerExecutableName { get; }

    /// <summary>
    /// Gets the name of the Windows Registry Key used by process-based grid-servers.
    /// </summary>
    string GridServerRegistryKeyName { get; }

    /// <summary>
    /// Gets the name of the Windows Registry Value used by process-based grid-servers.
    /// </summary>
    string GridServerRegistryValueName { get; }

    /// <summary>
    /// The maximum amount of GridServer Service memory in bytes.
    /// </summary>
    long GridServerMaxMemoryInBytes { get; }

    /// <summary>
    /// Determines if verbose logging is enabled or not.
    /// </summary>
    bool VerboseLoggingEnabled { get; }

    /// <summary>
    /// The name of the file to cache app settings in.
    /// </summary>
    string GridServerApplicationSettingsFileName { get; }
}
