namespace Grid.Bot.Analyzers.Tests.Unit;

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Immutable;

using Xunit;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Tests using directive conventions.
/// </summary>
public sealed class UsingDirectiveAnalyzerTests
{
    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var compilation = CSharpCompilation.Create("AnalyzerTests").AddSyntaxTrees(tree);
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new UsingDirectiveAnalyzer());
        return await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>
    /// Checks using name lengths within each group.
    /// </summary>
    [Theory]
    [InlineData("using A;\nusing A.B;\nusing A.B.C;", 0)]
    [InlineData("using A.B;\nusing C.D;", 0)]
    [InlineData("using A.B.C;\nusing A.B;\nusing A;", 2)]
    [InlineData("using A.B.C;\n\nusing A;", 0)]
    [InlineData("using A.B.C;\n// comment\nusing A;", 1)]
    [InlineData("namespace N;\nusing A.B.C;\nusing A;", 1)]
    [InlineData("using static A.B.C;\nusing A;", 1)]
    public async Task LengthOrderingIsCheckedWithinGroups(string source, int expected)
    {
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID001"));
    }

    /// <summary>
    /// Checks aliases are after regular directives in each scope.
    /// </summary>
    [Theory]
    [InlineData("using A;\nusing X = A.B;", 0)]
    [InlineData("using X = A.B;\nusing A;", 1)]
    [InlineData("namespace N;\nusing X = A.B;\n\nusing A;", 1)]
    [InlineData("using X = A.B;\nnamespace N;\nusing A;", 1)]
    [InlineData("using A;\nnamespace N;\nusing X = A.B;", 0)]
    [InlineData("namespace A { using X = B.C; }\nnamespace B { using C; }", 0)]
    [InlineData("#if ACTIVE\nusing X = A.B;\n#else\nusing A;\n#endif", 0)]
    public async Task AliasesFollowRegularDirectives(string source, int expected)
    {
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID002"));
    }

    /// <summary>
    /// Ensures the analyzer's own source follows its using conventions.
    /// </summary>
    [Fact]
    public async Task AnalyzerSourceFollowsUsingConventions()
    {
        var assembly = typeof(UsingDirectiveAnalyzerTests).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("AnalyzerSource/", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(resources);
        foreach (var resource in resources)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            Assert.NotNull(stream);
            using var reader = new StreamReader(stream);
            var diagnostics = await Analyze(await reader.ReadToEndAsync());
            Assert.Empty(diagnostics);
        }
    }
}
