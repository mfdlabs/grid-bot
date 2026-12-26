namespace Grid.Bot.Analyzers.Tests.Unit;

using System.Linq;

using Xunit;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Tests convention diagnostic severities.
/// </summary>
public sealed class ConventionSeverityTests
{
    /// <summary>
    /// Checks that every analyzer convention is enabled as an error.
    /// </summary>
    [Fact]
    public void ConventionDiagnosticsAreErrors()
    {
        var analyzers = new DiagnosticAnalyzer[]
        {
            new UsingDirectiveAnalyzer(),
            new TypePlacementAnalyzer(),
            new TypeFileAnalyzer(),
            new ClassMemberOrderAnalyzer(),
            new DocumentationAnalyzer()
        };
        var diagnostics = analyzers.SelectMany(analyzer => analyzer.SupportedDiagnostics).ToArray();

        Assert.Equal(10, diagnostics.Length);
        Assert.All(diagnostics, diagnostic =>
        {
            Assert.True(diagnostic.IsEnabledByDefault);
            Assert.Equal(DiagnosticSeverity.Error, diagnostic.DefaultSeverity);
        });
    }
}
