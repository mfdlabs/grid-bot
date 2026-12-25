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

using Grid.Testing;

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

    private static MetadataReference EmitReference(CSharpCompilation compilation)
    {
        using var stream = new MemoryStream();
        var result = compilation.WithOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .Emit(stream);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray());
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeGroups(string source, bool includeProjectReferences = true)
    {
        var core = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
        var project = CSharpCompilation.Create("Project.Lib",
            new[] { CSharpSyntaxTree.ParseText("namespace Project.Tools { public static class Tool {} } " +
                "namespace Grid.PortManagement { public class Port {} } " +
                "namespace Grid.ProcessManagement { public class Process {} } " +
                "namespace Grid.ProcessManagement.Core { public class Core {} }") },
            new[] { core });
        var external = CSharpCompilation.Create("External.Lib",
            new[] { CSharpSyntaxTree.ParseText("namespace External.Tools { public static class Tool {} } " +
                "namespace Grid.ProcessManagement.Docker { public class Docker {} } " +
                "namespace Gridish { public class Other {} }") },
            new[] { core });
        var compilation = CSharpCompilation.Create("Current.Project")
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(source))
            .AddReferences(core, EmitReference(project), EmitReference(external));
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new UsingDirectiveAnalyzer());
        var options = new AnalyzerOptions(ImmutableArray<AdditionalText>.Empty, new ProjectOptionsProvider(includeProjectReferences));
        return await compilation.WithAnalyzers(analyzers, options).GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>
    /// Checks using name lengths within each group.
    /// </summary>
    /// <param name="source">The using directives to analyze.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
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
    /// <param name="source">The using directives to analyze.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("using A;\nusing X = A.B;", 0)]
    [InlineData("using X = A.B;\nusing A;", 1)]
    [InlineData("namespace N;\nusing X = A.B;\n\nusing A;", 1)]
    [InlineData("using X = A.B;\nnamespace N;\nusing A;", 1)]
    [InlineData("using A;\nnamespace N;\nusing X = A.B;", 0)]
    [InlineData("namespace A { using X = B.C; }\nnamespace B { using C; }", 0)]
    [InlineData("using X = A.B; namespace N { using C; }", 1)]
    [InlineData("namespace A { using X = B.C; namespace B { using C; } }", 1)]
    [InlineData("namespace A { using X = B.C; namespace B { using Y = B.C; } namespace C { using D; } }", 1)]
    [InlineData("global using X = A.B; using C;", 0)]
    [InlineData("global using X = A.B; namespace N { using C; }", 0)]
    [InlineData("global using X = A.B; global using C;", 1)]
    [InlineData("#if ACTIVE\nusing X = A.B;\n#else\nusing A;\n#endif", 0)]
    public async Task AliasesFollowRegularDirectives(string source, int expected)
    {
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID002"));
    }

    /// <summary>
    /// Checks group classification, ordering, and separation using resolved references.
    /// </summary>
    /// <param name="source">The using directives to analyze.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("using System;\n\nusing External.Tools;\n\nusing Project.Tools;", 0)]
    [InlineData("using External.Tools;\n\nusing System;", 1)]
    [InlineData("using Project.Tools;\n\nusing External.Tools;", 1)]
    [InlineData("using System;\nusing External.Tools;", 1)]
    [InlineData("using External.Tools;\nusing Project.Tools;", 1)]
    [InlineData("using Missing.Namespace;\n\nusing System;", 0)]
    [InlineData("using static External.Tools.Tool;\n\nusing static Project.Tools.Tool;", 0)]
    [InlineData("using Project.Local;\n\nusing External.Tools;\nnamespace Project.Local { class C {} }", 1)]
    [InlineData("using External.Tools;\n\nusing Project.Tools;\nnamespace External.Tools { class LocalThing {} }", 0)]
    [InlineData("global using Project.Tools;\nusing System;", 0)]
    public async Task ResolvedUsingsAreGroupedByDependency(string source, int expected)
    {
        var diagnostics = await AnalyzeGroups(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID009"));
    }

    /// <summary>
    /// Checks that separated namespace groups have independent length ordering.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task LengthOrderingRestartsForSeparatedGroups()
    {
        var diagnostics = await AnalyzeGroups("using System.Collections.Generic;\n\nusing System;");

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "GRID001");
    }

    /// <summary>
    /// Checks namespace groups that span project and external dependencies.
    /// </summary>
    /// <param name="source">The using directives to analyze.</param>
    /// <param name="lengthWarnings">The expected number of length warnings.</param>
    /// <param name="groupWarnings">The expected number of group warnings.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("using Grid.PortManagement;\nusing Grid.ProcessManagement;\nusing Grid.ProcessManagement.Core;\nusing Grid.ProcessManagement.Docker;", 0, 0)]
    [InlineData("using Grid.ProcessManagement;\nusing Grid.ProcessManagement.Core;\nusing Grid.ProcessManagement.Docker;", 0, 0)]
    [InlineData("using Grid;\nusing Grid.ProcessManagement;\nusing Grid.ProcessManagement.Core;\nusing Grid.ProcessManagement.Docker;", 0, 0)]
    [InlineData("using Grid.ProcessManagement.Docker;\nusing Grid.ProcessManagement;", 1, 0)]
    [InlineData("using Grid.ProcessManagement.Docker;\n\nusing Grid.PortManagement;", 0, 0)]
    [InlineData("using Grid.ProcessManagement.Core;\n\nusing Grid.PortManagement;", 0, 0)]
    [InlineData("using Grid.PortManagement;\nusing Gridish;", 0, 2)]
    [InlineData("using global::Grid.ProcessManagement;\nusing Grid.ProcessManagement.Docker;", 1, 0)]
    public async Task SharedNamespaceGroupsAllowMixedDependencies(string source, int lengthWarnings, int groupWarnings)
    {
        var diagnostics = await AnalyzeGroups(source);

        Assert.Equal(lengthWarnings, diagnostics.Count(diagnostic => diagnostic.Id == "GRID001"));
        Assert.Equal(groupWarnings, diagnostics.Count(diagnostic => diagnostic.Id == "GRID009"));
    }

    /// <summary>
    /// Avoids guessing package or project membership without reference metadata.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task MissingProjectMetadataDoesNotMisclassifyReferences()
    {
        var diagnostics = await AnalyzeGroups("using Project.Tools;\n\nusing External.Tools;", includeProjectReferences: false);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "GRID009");
    }

    /// <summary>
    /// Ensures the analyzer's own source follows its using conventions.
    /// </summary>
    /// <returns>A task representing the test.</returns>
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

    /// <summary>
    /// Ensures analyzer source follows grouping rules with resolved symbols.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task AnalyzerSourceFollowsResolvedGroupingConventions()
    {
        var assembly = typeof(UsingDirectiveAnalyzerTests).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("AnalyzerSource/", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(resources);
        var trees = ImmutableArray.CreateBuilder<SyntaxTree>();
        foreach (var resource in resources)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            Assert.NotNull(stream);
            using var reader = new StreamReader(stream);
            trees.Add(CSharpSyntaxTree.ParseText(await reader.ReadToEndAsync(), path: resource));
        }

        var runtimeAssemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var references = runtimeAssemblies.Concat(new[]
        {
            MetadataReference.CreateFromFile(typeof(DiagnosticAnalyzer).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(CSharpCompilation).Assembly.Location)
        });
        var compilation = CSharpCompilation.Create("Grid.Bot.Analyzers", trees.ToImmutable(), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new UsingDirectiveAnalyzer());
        var options = new AnalyzerOptions(ImmutableArray<AdditionalText>.Empty, new ProjectOptionsProvider());
        var diagnostics = await compilation.WithAnalyzers(analyzers, options).GetAnalyzerDiagnosticsAsync();
        Assert.Empty(diagnostics);
    }
}
