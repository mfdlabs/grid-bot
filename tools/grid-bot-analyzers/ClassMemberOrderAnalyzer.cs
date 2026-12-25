namespace Grid.Bot.Analyzers;

using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Checks the order of members in class declarations.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ClassMemberOrderAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor MemberOrderRule = new(
        "GRID007",
        "Order class members by kind",
        "Place {0} before {1}",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor AccessibilityOrderRule = new(
        "GRID008",
        "Order fields and properties by accessibility",
        "Place {0} {1} before {2} {1}",
        "Style",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly string[] MemberKinds = { "nested types", "fields", "properties", "constructors", "methods" };
    private static readonly string[] Accessibilities = { "private", "protected", "public" };

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(MemberOrderRule, AccessibilityOrderRule);

    private static void AnalyzeClass(SyntaxNodeAnalysisContext context)
    {
        var declaration = (TypeDeclarationSyntax)context.Node;
        if (declaration is RecordDeclarationSyntax record && record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword))
            return;

        var lastKind = -1;
        var lastFieldAccessibility = -1;
        var lastPropertyAccessibility = -1;

        foreach (var member in declaration.Members)
        {
            var kind = GetKind(member);
            if (kind < 0)
                continue;

            var location = member.GetFirstToken().GetLocation();
            if (kind < lastKind)
                context.ReportDiagnostic(Diagnostic.Create(MemberOrderRule, location, MemberKinds[kind], MemberKinds[lastKind]));
            else
                lastKind = kind;

            if (kind != 1 && kind != 2)
                continue;

            var accessibility = GetAccessibility(member.Modifiers);
            if (accessibility < 0)
                continue;

            var lastAccessibility = kind == 1 ? lastFieldAccessibility : lastPropertyAccessibility;
            if (accessibility < lastAccessibility)
            {
                context.ReportDiagnostic(Diagnostic.Create(AccessibilityOrderRule, location,
                    Accessibilities[accessibility], MemberKinds[kind], Accessibilities[lastAccessibility]));
            }
            else if (kind == 1)
            {
                lastFieldAccessibility = accessibility;
            }
            else
            {
                lastPropertyAccessibility = accessibility;
            }
        }
    }

    private static int GetKind(MemberDeclarationSyntax member)
    {
        return member switch
        {
            BaseTypeDeclarationSyntax => 0,
            DelegateDeclarationSyntax => 0,
            FieldDeclarationSyntax => 1,
            PropertyDeclarationSyntax => 2,
            IndexerDeclarationSyntax => 2,
            ConstructorDeclarationSyntax => 3,
            MethodDeclarationSyntax => 4,
            _ => -1
        };
    }

    private static int GetAccessibility(SyntaxTokenList modifiers)
    {
        if (modifiers.Any(SyntaxKind.PublicKeyword))
            return 2;
        if (modifiers.Any(SyntaxKind.ProtectedKeyword))
            return 1;
        if (modifiers.Any(SyntaxKind.InternalKeyword))
            return -1;
        return 0;
    }

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeClass, SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration);
    }
}
