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
/// Tests class member ordering conventions.
/// </summary>
public sealed class ClassMemberOrderAnalyzerTests
{
    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source, string path = "Example.cs")
    {
        var tree = CSharpSyntaxTree.ParseText(source, path: path);
        var compilation = CSharpCompilation.Create("AnalyzerTests").AddSyntaxTrees(tree);
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new ClassMemberOrderAnalyzer());
        return await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>
    /// Checks the documented order of class member kinds.
    /// </summary>
    /// <param name="source">The class declaration to analyze.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("class C { class N {} int x; int P { get; } C() {} void M() {} }", 0)]
    [InlineData("class C { void M() {} int x; }", 1)]
    [InlineData("class C { int P { get; } class N {} }", 1)]
    [InlineData("class C { int P { get; } int x; }", 1)]
    [InlineData("class C { C() {} int P { get; } }", 1)]
    [InlineData("class C { void M() {} C() {} }", 1)]
    [InlineData("class C { int x; delegate void D(); }", 1)]
    [InlineData("class C { void M() {} int this[int x] => x; }", 1)]
    [InlineData("record C { void M() {} int x; }", 1)]
    [InlineData("record struct C { void M() {} int x; }", 0)]
    [InlineData("struct C { void M() {} int x; }", 0)]
    [InlineData("class C { void M() {} event System.Action E; }", 0)]
    [InlineData("class C { public C(int x) {} private C() {} public void A() {} private void B() {} }", 0)]
    public async Task MemberKindsFollowTheDocumentedOrder(string source, int expected)
    {
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID007"));
    }

    /// <summary>
    /// Checks accessibility order for fields and properties.
    /// </summary>
    /// <param name="source">The class declaration to analyze.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("class C { int x; protected int y; public int z; }", 0)]
    [InlineData("class C { public int x; private int y; }", 1)]
    [InlineData("class C { protected int x; int y; }", 1)]
    [InlineData("class C { public int P { get; } private int Q { get; } }", 1)]
    [InlineData("class C { public int this[int x] => x; private int P { get; } }", 1)]
    [InlineData("class C { protected internal int x; private protected int y; public int z; }", 0)]
    [InlineData("class C { public int x; internal int y; private int z; }", 1)]
    [InlineData("class C { internal int x; private int y; protected int z; }", 0)]
    [InlineData("class C { public int x; public int P { get; } }", 0)]
    public async Task FieldsAndPropertiesFollowAccessibilityOrder(string source, int expected)
    {
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID008"));
    }

    /// <summary>
    /// Analyzes nested classes independently.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task NestedClassesAreChecked()
    {
        var diagnostics = await Analyze("class C { class N { void M() {} int x; } }");

        Assert.Single(diagnostics, diagnostic => diagnostic.Id == "GRID007");
    }

    /// <summary>
    /// Checks each partial declaration independently.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task PartialDeclarationsAreIndependent()
    {
        var diagnostics = await Analyze("partial class C { void M() {} } partial class C { int x; }");

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Ignores generated code.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task GeneratedClassesAreIgnored()
    {
        var diagnostics = await Analyze("class C { void M() {} int x; }", "Example.g.cs");

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Ensures analyzer source follows its own member ordering conventions.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task AnalyzerSourceFollowsMemberOrdering()
    {
        var assembly = typeof(ClassMemberOrderAnalyzerTests).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith("AnalyzerSource/", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(resources);
        foreach (var resource in resources)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            Assert.NotNull(stream);
            using var reader = new StreamReader(stream);
            var diagnostics = await Analyze(await reader.ReadToEndAsync(), resource);
            Assert.Empty(diagnostics);
        }
    }
}
