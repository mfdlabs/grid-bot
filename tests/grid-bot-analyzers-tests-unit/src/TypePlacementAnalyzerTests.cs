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
/// Tests type placement conventions.
/// </summary>
public sealed class TypePlacementAnalyzerTests
{
    private sealed class ProjectOptions : AnalyzerConfigOptions
    {
        private readonly string _projectDirectory;

        /// <summary>Creates project-directory analyzer options.</summary>
        /// <param name="projectDirectory">The project directory.</param>
        public ProjectOptions(string projectDirectory)
        {
            _projectDirectory = projectDirectory;
        }

        /// <inheritdoc />
        public override bool TryGetValue(string key, out string value)
        {
            value = key == "build_property.MSBuildProjectDirectory" ? _projectDirectory : null;
            return value != null;
        }
    }

    private sealed class ProjectOptionsProvider : AnalyzerConfigOptionsProvider
    {
        private readonly AnalyzerConfigOptions _options;

        /// <inheritdoc />
        public override AnalyzerConfigOptions GlobalOptions => _options;

        /// <summary>Creates a provider for project-directory analyzer options.</summary>
        /// <param name="projectDirectory">The project directory.</param>
        public ProjectOptionsProvider(string projectDirectory)
        {
            _options = new ProjectOptions(projectDirectory);
        }

        /// <inheritdoc />
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => _options;

        /// <inheritdoc />
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => _options;
    }

    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source, string path, string projectDirectory = null)
    {
        var tree = CSharpSyntaxTree.ParseText(source, path: path);
        var compilation = CSharpCompilation.Create("AnalyzerTests")
            .AddSyntaxTrees(tree)
            .AddReferences(MetadataReference.CreateFromFile(typeof(object).Assembly.Location));
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new TypePlacementAnalyzer());
        var options = new AnalyzerOptions(ImmutableArray<AdditionalText>.Empty, new ProjectOptionsProvider(projectDirectory));
        return await compilation.WithAnalyzers(analyzers, options).GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>
    /// Checks identifiable roles and their folder precedence.
    /// </summary>
    /// <param name="source">The declaration to analyze.</param>
    /// <param name="path">The source path.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("enum Color { Red }", "/project/Color.cs", 1)]
    [InlineData("enum Color { Red }", "/project/Enums/Nested/Color.cs", 0)]
    [InlineData("interface IThing {}", "/project/Implementation/IThing.cs", 1)]
    [InlineData("interface IThing {}", "/project/Interfaces/IThing.cs", 0)]
    [InlineData("class MyException : System.Exception {}", "/project/MyException.cs", 1)]
    [InlineData("class MyException : System.Exception {}", "/project/Exceptions/MyException.cs", 0)]
    [InlineData("static class Helpers { public static void Help(this string value) {} }", "/project/Helpers.cs", 1)]
    [InlineData("static class Helpers { public static void Help(this string value) {} }", "/project/Extensions/Helpers.cs", 0)]
    [InlineData("class ThingFactory : System.IDisposable { public void Dispose() {} }", "/project/Implementation/ThingFactory.cs", 1)]
    [InlineData("class ThingFactory : System.IDisposable { public void Dispose() {} }", "/project/Factories/ThingFactory.cs", 0)]
    [InlineData("class Thing : System.IDisposable { public void Dispose() {} }", "/project/Thing.cs", 1)]
    [InlineData("class Thing : System.IDisposable { public void Dispose() {} }", "/project/Implementation/Nested/Thing.cs", 0)]
    [InlineData("class Thing : System.IDisposable { public void Dispose() {} }", "/project/Models/Thing.cs", 0)]
    [InlineData("class Thing : System.IDisposable { public void Dispose() {} }", "/project/Options/Thing.cs", 0)]
    [InlineData("class Thing : System.IDisposable { public void Dispose() {} }", "/project/Commands/Thing.cs", 0)]
    [InlineData("class Thing {}", "/project/Thing.cs", 0)]
    [InlineData("class Thing { public enum Color { Red } }", "/project/Thing.cs", 0)]
    public async Task IdentifiableTypesUseTheAppropriateFolders(string source, string path, int expected)
    {
        var diagnostics = await Analyze(source, path);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID004"));
    }

    /// <summary>
    /// Checks implementations inherited from base classes.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task InheritedInterfacesAreChecked()
    {
        const string source = "abstract class Base : System.IDisposable { public void Dispose() {} } class Derived : Base {}";
        var diagnostics = await Analyze(source, "/project/Derived.cs");

        Assert.Equal(2, diagnostics.Count(diagnostic => diagnostic.Id == "GRID004"));
    }

    /// <summary>
    /// Ignores folders outside the project and files linked from elsewhere.
    /// </summary>
    /// <param name="path">The source path.</param>
    /// <param name="projectDirectory">The project directory.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("/repo/Interfaces/project/Widget.cs", "/repo/Interfaces/project", 1)]
    [InlineData("/repo/project/Interfaces/Widget.cs", "/repo/project", 0)]
    [InlineData("/repo/other/Widget.cs", "/repo/project", 0)]
    [InlineData("/repo/project-other/Widget.cs", "/repo/project", 0)]
    public async Task PlacementRespectsTheProjectBoundary(string path, string projectDirectory, int expected)
    {
        var diagnostics = await Analyze("interface IWidget {}", path, projectDirectory);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID004"));
    }

    /// <summary>
    /// Ignores generated code.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task GeneratedTypesAreIgnored()
    {
        var diagnostics = await Analyze("interface IWidget {}", "/project/Widget.g.cs");

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Checks the location of each partial declaration.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task PartialDeclarationsAreCheckedIndividually()
    {
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText("partial class Widget : System.IDisposable { public void Dispose() {} }", path: "/project/Implementation/Widget.cs"),
            CSharpSyntaxTree.ParseText("partial class Widget {}", path: "/project/Widget.Partial.cs")
        };
        var compilation = CSharpCompilation.Create("AnalyzerTests").AddSyntaxTrees(trees)
            .AddReferences(MetadataReference.CreateFromFile(typeof(object).Assembly.Location));
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new TypePlacementAnalyzer());
        var diagnostics = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("/project/Widget.Partial.cs", diagnostic.Location.SourceTree.FilePath);
    }

    /// <summary>
    /// Ensures analyzer source follows its own placement conventions.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task AnalyzerSourceFollowsPlacementConventions()
    {
        var assembly = typeof(TypePlacementAnalyzerTests).Assembly;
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
        var compilation = CSharpCompilation.Create("AnalyzerSelfTest", trees.ToImmutable(), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.DoesNotContain(compilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new TypePlacementAnalyzer());
        var diagnostics = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
        Assert.Empty(diagnostics);
    }
}
