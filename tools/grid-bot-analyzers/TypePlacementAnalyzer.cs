namespace Grid.Bot.Analyzers;

using System;
using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Checks folders for types whose roles can be identified automatically.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TypePlacementAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor PlacementRule = new(
        "GRID004",
        "Place types in the appropriate folder",
        "Place '{0}' in {1}",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly ImmutableArray<string> SpecializedFolders = ImmutableArray.Create(
        "Factories", "Models", "Operations", "Entities", "Events", "Routes", "Options",
        "Commands", "Settings", "Metrics", "Monitoring", "Middleware");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(PlacementRule);

    private static void AnalyzeType(SyntaxNodeAnalysisContext context)
    {
        var declaration = (BaseTypeDeclarationSyntax)context.Node;
        if (declaration.Parent is not BaseNamespaceDeclarationSyntax &&
            declaration.Parent is not CompilationUnitSyntax)
            return;

        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not INamedTypeSymbol type)
            return;

        var folder = GetRequiredFolder(type, context.Compilation);
        if (folder == null)
            return;

        var path = declaration.SyntaxTree.FilePath.Replace('\\', '/');
        if (string.IsNullOrEmpty(path))
            return;

        if (context.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
                "build_property.MSBuildProjectDirectory", out var projectDirectory))
        {
            var root = projectDirectory.Replace('\\', '/').TrimEnd('/') + "/";
            if (!path.StartsWith(root, StringComparison.Ordinal))
                return;

            path = path.Substring(root.Length);
        }

        var lastSlash = path.LastIndexOf('/');
        var directory = lastSlash < 0 ? "" : path.Substring(0, lastSlash);
        var segments = directory.Split('/');

        foreach (var segment in segments)
        {
            if (string.Equals(segment, folder, StringComparison.Ordinal))
                return;

            if (folder == "Implementation" && SpecializedFolders.Contains(segment))
                return;
        }

        var expected = folder == "Implementation"
            ? "an Implementation folder or an applicable specialized folder"
            : $"an {folder} folder";
        context.ReportDiagnostic(Diagnostic.Create(PlacementRule, declaration.Identifier.GetLocation(), type.Name, expected));
    }

    private static string GetRequiredFolder(INamedTypeSymbol type, Compilation compilation)
    {
        if (type.TypeKind == TypeKind.Enum)
            return "Enums";
        if (type.TypeKind == TypeKind.Interface)
            return "Interfaces";
        if (type.TypeKind != TypeKind.Class)
            return null;

        var exception = compilation.GetTypeByMetadataName("System.Exception");
        for (var current = type.BaseType; current != null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, exception))
                return "Exceptions";
        }

        if (type.IsStatic)
        {
            foreach (var member in type.GetMembers())
            {
                if (member is IMethodSymbol method && method.IsExtensionMethod)
                    return "Extensions";
            }
        }

        if (type.Name.EndsWith("Factory", StringComparison.Ordinal))
            return "Factories";
        if (!type.AllInterfaces.IsEmpty)
            return "Implementation";

        return null;
    }

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeType,
            SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration,
            SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration);
    }
}
