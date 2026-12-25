namespace Grid.Bot.Analyzers;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Checks top-level type declarations and their filenames.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TypeFileAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor OneTypeRule = new(
        "GRID005",
        "Use one type per file",
        "Place '{0}' in its own file",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor FileNameRule = new(
        "GRID006",
        "Match the filename to the type",
        "Name the file for '{0}' using {1}",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(OneTypeRule, FileNameRule);

    private static void AnalyzeTree(SemanticModelAnalysisContext context)
    {
        var tree = context.SemanticModel.SyntaxTree;
        var path = tree.FilePath.Replace('\\', '/');
        if (string.IsNullOrEmpty(path))
            return;

        var fileName = path.Substring(path.LastIndexOf('/') + 1);
        if (!fileName.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            return;

        fileName = fileName.Substring(0, fileName.Length - 3);
        var model = context.SemanticModel;
        var declarations = new List<(INamedTypeSymbol Type, SyntaxToken Identifier, bool Partial)>();
        var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var root = tree.GetRoot(context.CancellationToken);

        foreach (var node in root.DescendantNodes())
        {
            if (node.Parent is not BaseNamespaceDeclarationSyntax && node.Parent is not CompilationUnitSyntax)
                continue;

            SyntaxToken identifier;
            bool isPartial;
            INamedTypeSymbol type;
            if (node is BaseTypeDeclarationSyntax declaration)
            {
                identifier = declaration.Identifier;
                isPartial = declaration.Modifiers.Any(SyntaxKind.PartialKeyword);
                type = model.GetDeclaredSymbol(declaration, context.CancellationToken);
            }
            else if (node is DelegateDeclarationSyntax delegateDeclaration)
            {
                identifier = delegateDeclaration.Identifier;
                isPartial = false;
                type = model.GetDeclaredSymbol(delegateDeclaration, context.CancellationToken);
            }
            else
            {
                continue;
            }

            if (type != null && !identifier.IsMissing && seen.Add(type))
                declarations.Add((type, identifier, isPartial));
        }

        if (declarations.Count > 1)
        {
            var retainedIndex = declarations.FindIndex(declaration =>
                HasValidName(fileName, declaration.Type.Name, declaration.Partial));
            if (retainedIndex < 0)
                retainedIndex = 0;

            for (var index = 0; index < declarations.Count; index++)
            {
                if (index == retainedIndex)
                    continue;

                var declaration = declarations[index];
                context.ReportDiagnostic(Diagnostic.Create(OneTypeRule, declaration.Identifier.GetLocation(), declaration.Type.Name));
            }
            return;
        }

        if (declarations.Count != 1)
            return;

        var only = declarations[0];
        if (HasValidName(fileName, only.Type.Name, only.Partial))
            return;

        var expected = only.Partial ? "Type.cs or Type.PascalCaseName.cs" : "Type.cs";
        context.ReportDiagnostic(Diagnostic.Create(FileNameRule, only.Identifier.GetLocation(), only.Type.Name, expected));
    }

    private static bool HasValidName(string fileName, string typeName, bool isPartial)
    {
        if (!IsPascalCase(typeName))
            return false;
        if (string.Equals(fileName, typeName, StringComparison.Ordinal))
            return true;
        if (!isPartial || !fileName.StartsWith(typeName + ".", StringComparison.Ordinal))
            return false;

        var suffixes = fileName.Substring(typeName.Length + 1).Split('.');
        foreach (var suffix in suffixes)
        {
            if (!IsPascalCase(suffix))
                return false;
        }

        return true;
    }

    private static bool IsPascalCase(string name)
    {
        if (string.IsNullOrEmpty(name) || !char.IsUpper(name[0]))
            return false;

        for (var index = 1; index < name.Length; index++)
        {
            if (!char.IsLetterOrDigit(name[index]))
                return false;
        }

        return true;
    }

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSemanticModelAction(AnalyzeTree);
    }
}
