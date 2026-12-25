namespace Grid.Bot.Analyzers;

using System;
using System.Collections.Generic;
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

    private static readonly DiagnosticDescriptor GroupRule = new(
        "GRID009",
        "Group using directives by dependency",
        "{0}",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(LengthRule, AliasRule, GroupRule);

    private static void AnalyzeCompilationUnit(SyntaxNodeAnalysisContext context)
    {
        var root = (CompilationUnitSyntax)context.Node;
        AnalyzeUsings(context, root.Usings);
        AnalyzeAliasesInChildScopes(context, root.Usings, root.Members);
    }

    private static void AnalyzeNamespace(SyntaxNodeAnalysisContext context)
    {
        var declaration = (BaseNamespaceDeclarationSyntax)context.Node;
        AnalyzeUsings(context, declaration.Usings);
        AnalyzeAliasesInChildScopes(context, declaration.Usings, declaration.Members);
    }

    private static void AnalyzeUsings(SyntaxNodeAnalysisContext context, SyntaxList<UsingDirectiveSyntax> directives)
    {
        var text = context.Node.SyntaxTree.GetText(context.CancellationToken);
        var hasProjectReferences = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
            "build_property.GridBotProjectAssemblies", out var assemblyNames);
        var projectAssemblies = new HashSet<string>(
            (assemblyNames ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase);
        UsingDirectiveSyntax previous = null;
        UsingDirectiveSyntax alias = null;
        var previousCategory = -1;
        var greatestCategory = -1;
        var longest = 0;
        string previousRoot = null;
        var hasPreviousDirective = false;
        var previousGlobal = false;

        foreach (var directive in directives)
        {
            var isGlobal = directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword);
            if (hasPreviousDirective && isGlobal != previousGlobal)
            {
                previous = null;
                alias = null;
                previousCategory = -1;
                greatestCategory = -1;
                longest = 0;
                previousRoot = null;
            }
            hasPreviousDirective = true;
            previousGlobal = isGlobal;

            if (directive.Alias != null)
            {
                alias = directive;
                previous = null;
                previousCategory = -1;
                longest = 0;
                previousRoot = null;
                continue;
            }

            if (alias != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(AliasRule, alias.GetLocation()));
                alias = null;
            }

            var name = directive.Name;
            if (name != null && !name.IsMissing)
            {
                var category = GetCategory(context, name, projectAssemblies, hasProjectReferences);
                var blankLine = previous != null && HasBlankLine(text, previous, directive);
                var root = GetRootName(name);
                var sameNamespaceGroup = previous != null && !blankLine && root != null &&
                    string.Equals(root, previousRoot, StringComparison.Ordinal);
                if (blankLine)
                    longest = 0;

                if (category >= 0)
                {
                    if (category < greatestCategory && !sameNamespaceGroup)
                    {
                        context.ReportDiagnostic(Diagnostic.Create(GroupRule, directive.GetLocation(),
                            "Order using groups as System, external packages, then project namespaces"));
                    }

                    if (previous != null && previousCategory >= 0 && category != previousCategory && !blankLine &&
                        !sameNamespaceGroup)
                    {
                        context.ReportDiagnostic(Diagnostic.Create(GroupRule, directive.GetLocation(),
                            "Separate different using groups with a blank line"));
                    }

                    if (category != previousCategory && !sameNamespaceGroup)
                        longest = 0;
                    greatestCategory = Math.Max(greatestCategory, category);
                }
                else if (previous == null || blankLine || previousCategory >= 0 && !sameNamespaceGroup)
                {
                    longest = 0;
                }

                var length = name.ToString().Length;
                if (length < longest)
                    context.ReportDiagnostic(Diagnostic.Create(LengthRule, directive.GetLocation(), name.ToString()));

                longest = Math.Max(longest, length);
                previousCategory = category;
                previousRoot = root;
            }

            previous = directive;
        }
    }

    private static string GetRootName(NameSyntax name)
    {
        while (name is QualifiedNameSyntax qualified)
            name = qualified.Left;

        if (name is AliasQualifiedNameSyntax alias)
        {
            return alias.Alias.Identifier.ValueText == "global"
                ? alias.Name.Identifier.ValueText
                : alias.Alias.Identifier.ValueText + "::" + alias.Name.Identifier.ValueText;
        }

        return (name as SimpleNameSyntax)?.Identifier.ValueText;
    }

    private static int GetCategory(
        SyntaxNodeAnalysisContext context,
        NameSyntax name,
        HashSet<string> projectAssemblies,
        bool hasProjectReferences)
    {
        var symbol = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol;
        if (symbol is not INamespaceSymbol && symbol is not INamedTypeSymbol)
            return -1;

        var qualifiedName = symbol.ToDisplayString();
        if (qualifiedName == "System" || qualifiedName.StartsWith("System.", StringComparison.Ordinal))
            return 0;

        if (symbol is INamespaceSymbol namespaceSymbol)
        {
            var containsProject = false;
            var containsExternal = false;
            foreach (var part in namespaceSymbol.ConstituentNamespaces)
            {
                if (IsProjectAssembly(part.ContainingAssembly, context.Compilation, projectAssemblies))
                    containsProject = true;
                else if (part.ContainingAssembly != null)
                    containsExternal = true;
            }

            if (containsProject && !containsExternal)
                return 2;
            if (containsExternal)
                return hasProjectReferences ? 1 : -1;
        }
        else if (IsProjectAssembly(symbol.ContainingAssembly, context.Compilation, projectAssemblies))
        {
            return 2;
        }

        return hasProjectReferences ? 1 : -1;
    }

    private static bool IsProjectAssembly(IAssemblySymbol assembly, Compilation compilation, HashSet<string> projectAssemblies)
    {
        return assembly != null &&
            (SymbolEqualityComparer.Default.Equals(assembly, compilation.Assembly) ||
             projectAssemblies.Contains(assembly.Identity.Name));
    }

    private static void AnalyzeAliasesInChildScopes(
        SyntaxNodeAnalysisContext context,
        SyntaxList<UsingDirectiveSyntax> directives,
        SyntaxList<MemberDeclarationSyntax> members)
    {
        if (directives.Count == 0)
            return;

        var lastUsing = directives[directives.Count - 1];
        if (lastUsing.Alias != null && !lastUsing.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword) &&
            HasRegularUsingsInChildNamespaces(members))
            context.ReportDiagnostic(Diagnostic.Create(AliasRule, lastUsing.GetLocation()));
    }

    private static bool HasRegularUsingsInChildNamespaces(SyntaxList<MemberDeclarationSyntax> members)
    {
        foreach (var member in members)
        {
            if (member is not BaseNamespaceDeclarationSyntax declaration)
                continue;

            foreach (var directive in declaration.Usings)
            {
                if (directive.Alias == null)
                    return true;
            }

            if (HasRegularUsingsInChildNamespaces(declaration.Members))
                return true;
        }

        return false;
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
