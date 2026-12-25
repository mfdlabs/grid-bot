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
/// Tests XML documentation conventions.
/// </summary>
public sealed class DocumentationAnalyzerTests
{
    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source, string path = "Example.cs")
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose);
        var tree = CSharpSyntaxTree.ParseText(source, options, path);
        var compilation = CSharpCompilation.Create("AnalyzerTests").AddSyntaxTrees(tree)
            .AddReferences(MetadataReference.CreateFromFile(typeof(object).Assembly.Location));
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new DocumentationAnalyzer());
        return await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>
    /// Checks summaries and signature details for visible declarations.
    /// </summary>
    /// <param name="source">The source to analyze.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("public class C {}", 1)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {}", 0)]
    [InlineData("/// <summary> </summary>\npublic class C {}", 1)]
    [InlineData("/// <summary><see cref=\"object\"/></summary>\npublic class C {}", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C<T> {}", 1)]
    [InlineData("/// <summary>Class.</summary>\n/// <typeparam name=\"T\">Type.</typeparam>\npublic class C<T> {}", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C(int value) {}", 1)]
    [InlineData("/// <summary>Class.</summary>\n/// <param name=\"value\">Value.</param>\npublic record C(int value);", 0)]
    [InlineData("/// <summary>Delegate.</summary>\npublic delegate T Mapper<T>(T value);", 3)]
    [InlineData("/// <summary>Delegate.</summary>\n/// <typeparam name=\"T\">Type.</typeparam>\n/// <param name=\"value\">Value.</param>\n/// <returns>Result.</returns>\npublic delegate T Mapper<T>(T value);", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C { public int F; }", 1)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <summary>Field.</summary>\npublic int F; }", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <summary>Fields.</summary>\npublic int F, G; }", 0)]
    [InlineData("internal class C { public void M() {} protected void P() {} private void Q() {} internal void R() {} }", 0)]
    [InlineData("internal class C { public class Nested { public void M() {} } }", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C { private class Nested { public void M() {} protected void P() {} } }", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C { internal class Nested { public class Deeper { public void M() {} } } }", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C { protected class Nested { public void M() {} } }", 2)]
    [InlineData("/// <summary>Interface.</summary>\npublic interface IC { void M(); }", 1)]
    [InlineData("/// <summary>Enum.</summary>\npublic enum E { Value }", 1)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <summary>Method.</summary>\npublic int M<T>(T value) => 0; }", 3)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <summary>Method.</summary>\n/// <param name=\"value\">Value.</param>\npublic void M(int value) {} }", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <summary>Method.</summary>\npublic System.Threading.Tasks.Task M() => null; }", 1)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <summary>Indexer.</summary>\npublic int this[int index] => index; }", 1)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <inheritdoc />\npublic int M(int value) => value; }", 0)]
    [InlineData("/// <summary>Class.</summary>\npublic class C {\n/// <inheritdoc path=\"/summary\"/>\npublic int M(int value) => value; }", 3)]
    public async Task VisibleDeclarationsHaveRequiredSections(string source, int expected)
    {
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID010"));
    }

    /// <summary>
    /// Checks direct throws and ignores locally caught exceptions or deferred bodies.
    /// </summary>
    /// <param name="body">The method body to analyze.</param>
    /// <param name="exceptionDocumentation">The exception documentation to include.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("throw new System.ArgumentException();", "", 1)]
    [InlineData("throw null;", "", 1)]
    [InlineData("throw new System.ArgumentException();", "/// <exception cref=\"System.ArgumentException\">Invalid.</exception>\n", 0)]
    [InlineData("throw new System.ArgumentNullException();", "/// <exception cref=\"System.ArgumentException\">Invalid.</exception>\n", 0)]
    [InlineData("throw new System.ArgumentException(); throw new System.ArgumentException();", "", 1)]
    [InlineData("try { throw new System.ArgumentException(); } catch (System.Exception) {}", "", 0)]
    [InlineData("try { throw new System.ArgumentException(); } catch (System.Exception) when (true) {}", "", 1)]
    [InlineData("try {} catch (System.ArgumentException) { throw; }", "", 1)]
    [InlineData("try {} catch (System.ArgumentException) { throw; }", "/// <exception cref=\"System.ArgumentException\">Invalid.</exception>\n", 0)]
    [InlineData("System.Action action = () => throw new System.ArgumentException();", "", 0)]
    [InlineData("void Local() { throw new System.ArgumentException(); }", "", 0)]
    public async Task ExplicitExceptionsAreDocumented(string body, string exceptionDocumentation, int expected)
    {
        var source = "/// <summary>Class.</summary>\npublic class C {\n" +
            "/// <summary>Method.</summary>\n" + exceptionDocumentation +
            "public void M() { " + body + " } }";
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID011"));
    }

    /// <summary>
    /// Ignores public members and their exceptions inside non-public types.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task ExceptionsInNonPublicTypesAreIgnored()
    {
        var diagnostics = await Analyze("internal class C {\n/// <summary>Method.</summary>\n" +
            "public void M() { throw new System.ArgumentException(); } }");

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Checks exceptions in primary-constructor initialization.
    /// </summary>
    /// <param name="member">The member containing an initializer or method.</param>
    /// <param name="expected">The expected number of diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("private string _value = value ?? throw new System.ArgumentNullException();", 1)]
    [InlineData("private string Value { get; } = value ?? throw new System.ArgumentNullException();", 1)]
    [InlineData("private static string _value = \"\" ?? throw new System.ArgumentException();", 0)]
    [InlineData("private void M() { throw new System.ArgumentException(); }", 0)]
    public async Task PrimaryConstructorExceptionsAreDocumented(string member, int expected)
    {
        var source = "/// <summary>Class.</summary>\n/// <param name=\"value\">Value.</param>\n" +
            "public class C(string value) { " + member + " }";
        var diagnostics = await Analyze(source);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID011"));
    }

    /// <summary>
    /// Checks that partial type documentation is reported only once.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task PartialDeclarationsAreNotReportedTwice()
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose);
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText("public partial class C {}", options, "C.cs"),
            CSharpSyntaxTree.ParseText("public partial class C {}", options, "C.Partial.cs")
        };
        var compilation = CSharpCompilation.Create("AnalyzerTests").AddSyntaxTrees(trees)
            .AddReferences(MetadataReference.CreateFromFile(typeof(object).Assembly.Location));
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new DocumentationAnalyzer());
        var diagnostics = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();

        Assert.Single(diagnostics, diagnostic => diagnostic.Id == "GRID010");
    }

    /// <summary>
    /// Checks documentation and exceptions across a partial method's declarations.
    /// </summary>
    /// <param name="definitionDocumentation">Documentation on the defining declaration.</param>
    /// <param name="implementationDocumentation">Documentation on the implementing declaration.</param>
    /// <param name="missingDocumentation">The expected number of documentation diagnostics.</param>
    /// <param name="missingExceptions">The expected number of exception diagnostics.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("/// <summary>Method.</summary>\n", "", 0, 1)]
    [InlineData("", "/// <summary>Method.</summary>\n", 0, 1)]
    [InlineData("", "", 1, 0)]
    [InlineData("/// <summary>Method.</summary>\n/// <exception cref=\"System.ArgumentException\">Invalid.</exception>\n", "", 0, 0)]
    [InlineData("", "/// <summary>Method.</summary>\n/// <exception cref=\"System.ArgumentException\">Invalid.</exception>\n", 0, 0)]
    public async Task PartialMethodUsesItsContractDocumentation(
        string definitionDocumentation, string implementationDocumentation, int missingDocumentation, int missingExceptions)
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose);
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText("/// <summary>Class.</summary>\npublic partial class C {\n" +
                definitionDocumentation + "public partial void M(); }", options, "C.cs"),
            CSharpSyntaxTree.ParseText("public partial class C {\n" + implementationDocumentation +
                "public partial void M() { throw new System.ArgumentException(); } }", options, "C.Partial.cs")
        };
        var compilation = CSharpCompilation.Create("AnalyzerTests").AddSyntaxTrees(trees)
            .AddReferences(MetadataReference.CreateFromFile(typeof(object).Assembly.Location));
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new DocumentationAnalyzer());
        var diagnostics = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();

        Assert.Equal(missingDocumentation, diagnostics.Count(diagnostic => diagnostic.Id == "GRID010"));
        Assert.Equal(missingExceptions, diagnostics.Count(diagnostic => diagnostic.Id == "GRID011"));
        Assert.All(diagnostics.Where(diagnostic => diagnostic.Id == "GRID010"),
            diagnostic => Assert.Equal("C.cs", diagnostic.Location.SourceTree.FilePath));
    }

    /// <summary>
    /// Ignores generated code.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task GeneratedDeclarationsAreIgnored()
    {
        var diagnostics = await Analyze("public class C {}", "Example.g.cs");

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Ensures analyzer source follows its own documentation conventions.
    /// </summary>
    /// <returns>A task representing the test.</returns>
    [Fact]
    public async Task AnalyzerSourceFollowsDocumentationConventions()
    {
        var assembly = typeof(DocumentationAnalyzerTests).Assembly;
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
            trees.Add(CSharpSyntaxTree.ParseText(await reader.ReadToEndAsync(),
                new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose), resource));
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

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new DocumentationAnalyzer());
        var diagnostics = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
        Assert.Empty(diagnostics);
    }
}
