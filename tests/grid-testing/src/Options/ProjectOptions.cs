using System.Collections.Generic;

using Microsoft.CodeAnalysis.Diagnostics;

namespace Grid.Testing;

/// <summary>
/// Provides in-memory analyzer configuration options for tests.
/// </summary>
public sealed class ProjectOptions : AnalyzerConfigOptions
{
    private readonly IReadOnlyDictionary<string, string> _values;

    /// <summary>
    /// Creates project-reference analyzer options.
    /// </summary>
    /// <param name="includeProjectReferences">Whether project-reference properties should be available.</param>
    public ProjectOptions(bool includeProjectReferences)
        : this(new Dictionary<string, string>
        {
            ["build_property.GridBotProjectAssemblies"] = includeProjectReferences ? "Project.Lib" : null,
        })
    {
    }

    /// <summary>
    /// Creates project-directory analyzer options.
    /// </summary>
    /// <param name="projectDirectory">The project directory exposed to analyzers.</param>
    public ProjectOptions(string projectDirectory)
        : this(new Dictionary<string, string>
        {
            ["build_property.MSBuildProjectDirectory"] = projectDirectory,
        })
    {
    }

    /// <summary>
    /// Creates analyzer options from explicit key/value pairs.
    /// </summary>
    /// <param name="values">The configured analyzer values.</param>
    public ProjectOptions(IReadOnlyDictionary<string, string> values)
    {
        _values = values;
    }

    /// <inheritdoc />
    public override bool TryGetValue(string key, out string value)
    {
        if (_values.TryGetValue(key, out var result) && result != null)
        {
            value = result;
            return true;
        }

        value = null;
        return false;
    }
}
