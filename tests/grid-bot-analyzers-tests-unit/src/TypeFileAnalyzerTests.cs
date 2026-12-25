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
/// Tests type and filename conventions.
/// </summary>
public sealed class TypeFileAnalyzerTests
{
    private static async Task<ImmutableArray<Diagnostic>> Analyze(string source, string path)
    {
        var tree = CSharpSyntaxTree.ParseText(source, path: path);
        var compilation = CSharpCompilation.Create("AnalyzerTests").AddSyntaxTrees(tree);
        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new TypeFileAnalyzer());
        return await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>
    /// Checks filenames for each top-level type kind.
    /// </summary>
    [Theory]
    [InlineData("class Widget {}", "Widget.cs", false)]
    [InlineData("class Widget {}", "widget.cs", true)]
    [InlineData("class widget {}", "widget.cs", true)]
    [InlineData("class Widget {}", "Other.cs", true)]
    [InlineData("struct Widget {}", "Widget.cs", false)]
    [InlineData("record struct Widget;", "Widget.cs", false)]
    [InlineData("record Widget;", "Other.cs", true)]
    [InlineData("enum Widget { A }", "Widget.cs", false)]
    [InlineData("interface IWidget {}", "IWidget.cs", false)]
    [InlineData("delegate void Widget();", "Other.cs", true)]
    [InlineData("class Widget<T> {}", "Widget.cs", false)]
    [InlineData("class @Widget {}", "Widget.cs", false)]
    public async Task FilenamesMatchTheirType(string source, string path, bool expectWarning)
    {
        var diagnostics = await Analyze(source, path);

        Assert.Equal(expectWarning, diagnostics.Any(diagnostic => diagnostic.Id == "GRID006"));
    }

    /// <summary>
    /// Checks partial filenames and their PascalCase suffixes.
    /// </summary>
    [Theory]
    [InlineData("partial class Widget {}", "Widget.cs", false)]
    [InlineData("partial class Widget {}", "Widget.Inner.cs", false)]
    [InlineData("partial class Widget {}", "Widget.Inner.Helper.cs", false)]
    [InlineData("partial class Widget {}", "Widget.inner.cs", true)]
    [InlineData("partial class Widget {}", "Widget..cs", true)]
    [InlineData("partial class Widget {}", "Widget.Inner_Name.cs", true)]
    [InlineData("partial class Widget {}", "Other.Inner.cs", true)]
    [InlineData("class Widget {}", "Widget.Inner.cs", true)]
    public async Task PartialFilesUseTypeAndDescriptiveSuffix(string source, string path, bool expectWarning)
    {
        var diagnostics = await Analyze(source, path);

        Assert.Equal(expectWarning, diagnostics.Any(diagnostic => diagnostic.Id == "GRID006"));
    }

    /// <summary>
    /// Checks distinct top-level types without counting nested types or repeated partial declarations.
    /// </summary>
    [Theory]
    [InlineData("class Widget {} class Other {}", 1)]
    [InlineData("class Widget {} delegate void Other(); enum Third { A }", 2)]
    [InlineData("namespace A { class Widget {} } namespace B { class Widget {} }", 1)]
    [InlineData("class Widget { class Other {} delegate void Handler(); }", 0)]
    [InlineData("partial class Widget {} partial class Widget {}", 0)]
    [InlineData("#if DISABLED\nclass Other {}\n#endif\nclass Widget {}", 0)]
    public async Task FilesContainOneTopLevelType(string source, int expected)
    {
        var diagnostics = await Analyze(source, "Widget.cs");

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "GRID005"));
    }

    /// <summary>
    /// Ignores generated files.
    /// </summary>
    [Fact]
    public async Task GeneratedFilesAreIgnored()
    {
        var diagnostics = await Analyze("class Widget {} class Other {}", "Widget.g.cs");

        Assert.Empty(diagnostics);
    }

    /// <summary>
    /// Ensures analyzer source follows its own type and filename conventions.
    /// </summary>
    [Fact]
    public async Task AnalyzerSourceFollowsFileConventions()
    {
        var assembly = typeof(TypeFileAnalyzerTests).Assembly;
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
