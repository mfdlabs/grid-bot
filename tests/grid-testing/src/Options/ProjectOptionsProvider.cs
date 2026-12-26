using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Grid.Testing;

/// <summary>
/// Provides analyzer configuration options backed by <see cref="ProjectOptions"/>.
/// </summary>
public sealed class ProjectOptionsProvider : AnalyzerConfigOptionsProvider
{
    private readonly AnalyzerConfigOptions _options;

    /// <inheritdoc />
    public override AnalyzerConfigOptions GlobalOptions => _options;

    /// <summary>
    /// Creates a provider for project-reference analyzer options.
    /// </summary>
    /// <param name="includeProjectReferences">Whether project-reference properties should be available.</param>
    public ProjectOptionsProvider(bool includeProjectReferences = true)
    {
        _options = new ProjectOptions(includeProjectReferences);
    }

    /// <summary>
    /// Creates a provider for project-directory analyzer options.
    /// </summary>
    /// <param name="projectDirectory">The project directory exposed to analyzers.</param>
    public ProjectOptionsProvider(string projectDirectory)
    {
        _options = new ProjectOptions(projectDirectory);
    }

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => _options;

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => _options;
}
