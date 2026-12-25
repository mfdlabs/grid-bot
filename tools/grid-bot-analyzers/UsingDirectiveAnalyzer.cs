namespace Grid.Bot.Analyzers;

using System;
using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Checks the ordering of using directives.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UsingDirectiveAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor LengthRule = new(
        "GRID001",
        "Order using directives by length",
        "Place '{0}' before longer namespace names in its group",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor AliasRule = new(
        "GRID002",
        "Place using aliases last",
        "Place using aliases after all regular using directives in this scope",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(LengthRule, AliasRule);

    private static void AnalyzeCompilationUnit(SyntaxNodeAnalysisContext context)
    {
        var root = (CompilationUnitSyntax)context.Node;
        AnalyzeUsings(context, root.Usings);

        if (root.Usings.Count == 0 || root.Members.Count != 1 ||
            root.Members[0] is not FileScopedNamespaceDeclarationSyntax declaration)
            return;

        var lastUsing = root.Usings[root.Usings.Count - 1];
        if (lastUsing.Alias == null)
            return;

        foreach (var directive in declaration.Usings)
        {
            if (directive.Alias == null)
            {
                context.ReportDiagnostic(Diagnostic.Create(AliasRule, lastUsing.GetLocation()));
                break;
            }
        }
    }

    private static void AnalyzeNamespace(SyntaxNodeAnalysisContext context)
    {
        var declaration = (BaseNamespaceDeclarationSyntax)context.Node;
        AnalyzeUsings(context, declaration.Usings);
    }

    private static void AnalyzeUsings(SyntaxNodeAnalysisContext context, SyntaxList<UsingDirectiveSyntax> directives)
    {
        var text = context.Node.SyntaxTree.GetText(context.CancellationToken);
        UsingDirectiveSyntax previous = null;
        UsingDirectiveSyntax alias = null;
        var longest = 0;

        foreach (var directive in directives)
        {
            if (directive.Alias != null)
            {
                alias = directive;
                previous = null;
                longest = 0;
                continue;
            }

            if (alias != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(AliasRule, alias.GetLocation()));
                alias = null;
            }

            if (previous == null || HasBlankLine(text, previous, directive))
                longest = 0;

            var name = directive.Name;
            if (name != null && !name.IsMissing)
            {
                var length = name.ToString().Length;
                if (length < longest)
                    context.ReportDiagnostic(Diagnostic.Create(LengthRule, directive.GetLocation(), name.ToString()));

                longest = Math.Max(longest, length);
            }

            previous = directive;
        }
    }

    private static bool HasBlankLine(SourceText text, UsingDirectiveSyntax previous, UsingDirectiveSyntax current)
    {
        var firstLine = text.Lines.GetLineFromPosition(previous.Span.End).LineNumber + 1;
        var lastLine = text.Lines.GetLineFromPosition(current.SpanStart).LineNumber;

        for (var line = firstLine; line < lastLine; line++)
        {
            if (string.IsNullOrWhiteSpace(text.Lines[line].ToString()))
                return true;
        }

        return false;
    }

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeCompilationUnit, SyntaxKind.CompilationUnit);
        context.RegisterSyntaxNodeAction(AnalyzeNamespace, SyntaxKind.NamespaceDeclaration, SyntaxKind.FileScopedNamespaceDeclaration);
    }
}
