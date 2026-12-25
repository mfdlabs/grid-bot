namespace Grid.Bot.Analyzers;

using System;
using System.Linq;
using System.Xml.Linq;
using System.Collections.Generic;
using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Checks XML documentation for public and protected declarations.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DocumentationAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor DocumentationRule = new(
        "GRID010",
        "Document public and protected declarations",
        "Document '{0}' with {1}",
        "Documentation",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor ExceptionRule = new(
        "GRID011",
        "Document explicitly thrown exceptions",
        "Document exception '{0}' thrown by '{1}'",
        "Documentation",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(DocumentationRule, ExceptionRule);

    private static void AnalyzeDeclaration(SyntaxNodeAnalysisContext context)
    {
        var symbol = GetSymbol(context);
        if (symbol == null || symbol.IsImplicitlyDeclared || !IsVisible(symbol))
            return;

        var documentationSymbol = symbol is IMethodSymbol method && method.PartialDefinitionPart != null
            ? method.PartialDefinitionPart
            : symbol;
        var firstDeclaration = documentationSymbol.DeclaringSyntaxReferences.FirstOrDefault();
        var isFirst = firstDeclaration == null ||
            (firstDeclaration.SyntaxTree == context.Node.SyntaxTree && context.Node.Span.Contains(firstDeclaration.Span));
        var xml = documentationSymbol.GetDocumentationCommentXml(expandIncludes: true, cancellationToken: context.CancellationToken);
        if (string.IsNullOrWhiteSpace(xml) && documentationSymbol is IMethodSymbol partialMethod &&
            partialMethod.PartialImplementationPart != null)
        {
            xml = partialMethod.PartialImplementationPart.GetDocumentationCommentXml(
                expandIncludes: true, cancellationToken: context.CancellationToken);
        }
        if (string.IsNullOrWhiteSpace(xml))
        {
            if (isFirst)
                ReportMissing(context, symbol, "<summary>");
            return;
        }

        XElement root;
        try
        {
            root = XDocument.Parse(xml).Root;
        }
        catch (System.Xml.XmlException)
        {
            return;
        }

        if (root == null || HasFullInheritdoc(root))
            return;

        if (isFirst)
        {
            if (!HasContent(root.Element("summary")))
                ReportMissing(context, symbol, "<summary>");

            foreach (var parameter in GetParameters(symbol, context.Node))
            {
                if (!HasNamedElement(root, "param", parameter))
                    ReportMissing(context, symbol, $"<param name=\"{parameter}\">");
            }

            foreach (var parameter in GetTypeParameters(symbol))
            {
                if (!HasNamedElement(root, "typeparam", parameter))
                    ReportMissing(context, symbol, $"<typeparam name=\"{parameter}\">");
            }

            if (ReturnsValue(symbol) && !HasContent(root.Element("returns")))
                ReportMissing(context, symbol, "<returns>");
        }

        CheckExceptions(context, symbol, root);
    }

    private static ISymbol GetSymbol(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is BaseFieldDeclarationSyntax field)
        {
            var variable = field.Declaration.Variables.FirstOrDefault();
            return variable == null ? null : context.SemanticModel.GetDeclaredSymbol(variable, context.CancellationToken);
        }

        return context.SemanticModel.GetDeclaredSymbol(context.Node, context.CancellationToken);
    }

    private static bool IsVisible(ISymbol symbol)
    {
        for (var current = symbol; current != null; current = current.ContainingType)
        {
            var accessibility = current.DeclaredAccessibility;
            if (accessibility != Accessibility.Public &&
                accessibility != Accessibility.Protected &&
                accessibility != Accessibility.ProtectedOrInternal &&
                accessibility != Accessibility.ProtectedAndInternal)
                return false;
        }

        return true;
    }

    private static bool HasFullInheritdoc(XElement root)
    {
        return root.Elements("inheritdoc").Any(element =>
            element.Attribute("path") == null && element.Attribute("select") == null);
    }

    private static bool HasContent(XElement element)
    {
        return element != null && element.Nodes().Any(node =>
            node is XElement || node is XText text && !string.IsNullOrWhiteSpace(text.Value));
    }

    private static bool HasNamedElement(XElement root, string elementName, string name)
    {
        return root.Elements(elementName).Any(element =>
            (string)element.Attribute("name") == name && HasContent(element));
    }

    private static IEnumerable<string> GetParameters(ISymbol symbol, SyntaxNode declaration)
    {
        if (symbol is IMethodSymbol method)
            return method.Parameters.Select(parameter => parameter.Name);
        if (symbol is IPropertySymbol property)
            return property.Parameters.Select(parameter => parameter.Name);
        if (symbol is INamedTypeSymbol type && type.TypeKind == TypeKind.Delegate)
            return type.DelegateInvokeMethod?.Parameters.Select(parameter => parameter.Name) ?? Enumerable.Empty<string>();

        var parameters = GetPrimaryParameters(declaration);
        return parameters?.Parameters.Select(parameter => parameter.Identifier.ValueText) ?? Enumerable.Empty<string>();
    }

    private static ParameterListSyntax GetPrimaryParameters(SyntaxNode declaration)
    {
        return declaration switch
        {
            ClassDeclarationSyntax classDeclaration => classDeclaration.ParameterList,
            StructDeclarationSyntax structDeclaration => structDeclaration.ParameterList,
            RecordDeclarationSyntax recordDeclaration => recordDeclaration.ParameterList,
            _ => null
        };
    }

    private static IEnumerable<string> GetTypeParameters(ISymbol symbol)
    {
        if (symbol is IMethodSymbol method)
            return method.TypeParameters.Select(parameter => parameter.Name);
        if (symbol is INamedTypeSymbol type)
            return type.TypeParameters.Select(parameter => parameter.Name);
        return Enumerable.Empty<string>();
    }

    private static bool ReturnsValue(ISymbol symbol)
    {
        if (symbol is IMethodSymbol method)
            return !method.ReturnsVoid && method.MethodKind != MethodKind.Constructor;
        return symbol is INamedTypeSymbol type && type.TypeKind == TypeKind.Delegate &&
            type.DelegateInvokeMethod is { ReturnsVoid: false };
    }

    private static void ReportMissing(SyntaxNodeAnalysisContext context, ISymbol symbol, string section)
    {
        context.ReportDiagnostic(Diagnostic.Create(DocumentationRule, context.Node.GetFirstToken().GetLocation(), symbol.Name, section));
    }

    private static void CheckExceptions(SyntaxNodeAnalysisContext context, ISymbol symbol, XElement root)
    {
        var documented = new HashSet<string>(
            root.Elements("exception").Where(HasContent).Select(element => (string)element.Attribute("cref")),
            StringComparer.Ordinal);
        var reported = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var node in GetExceptionNodes(context.Node))
        {
            var exception = GetThrownType(context, node);
            if (exception == null || exception.TypeKind == TypeKind.Error || IsCaught(context, node, exception))
                continue;

            var baseException = context.Compilation.GetTypeByMetadataName("System.Exception");
            if (!IsDerivedFrom(exception, baseException) || IsDocumented(exception, documented) || !reported.Add(exception))
                continue;

            context.ReportDiagnostic(Diagnostic.Create(ExceptionRule, node.GetLocation(), exception.ToDisplayString(), symbol.Name));
        }
    }

    private static IEnumerable<SyntaxNode> GetExceptionNodes(SyntaxNode declaration)
    {
        if (declaration is TypeDeclarationSyntax type && GetPrimaryParameters(type) != null)
        {
            if (type.BaseList != null)
            {
                foreach (var baseType in type.BaseList.Types.OfType<PrimaryConstructorBaseTypeSyntax>())
                {
                    foreach (var node in baseType.ArgumentList.DescendantNodes(ShouldVisit))
                        yield return node;
                }
            }

            foreach (var member in type.Members)
            {
                if (member.Modifiers.Any(SyntaxKind.StaticKeyword))
                    continue;

                if (member is FieldDeclarationSyntax field)
                {
                    foreach (var variable in field.Declaration.Variables)
                    {
                        if (variable.Initializer == null)
                            continue;
                        foreach (var node in variable.Initializer.DescendantNodes(ShouldVisit))
                            yield return node;
                    }
                }
                else if (member is PropertyDeclarationSyntax property && property.Initializer != null)
                {
                    foreach (var node in property.Initializer.DescendantNodes(ShouldVisit))
                        yield return node;
                }
            }
        }
        else if (declaration is BaseMethodDeclarationSyntax ||
                 declaration is PropertyDeclarationSyntax ||
                 declaration is IndexerDeclarationSyntax ||
                 declaration is EventDeclarationSyntax)
        {
            foreach (var node in declaration.DescendantNodes(ShouldVisit))
                yield return node;
        }
    }

    private static INamedTypeSymbol GetThrownType(SyntaxNodeAnalysisContext context, SyntaxNode node)
    {
        ExpressionSyntax expression;
        if (node is ThrowStatementSyntax statement)
        {
            expression = statement.Expression;
            if (expression == null)
            {
                var clause = node.Ancestors().OfType<CatchClauseSyntax>().FirstOrDefault();
                if (clause == null)
                    return null;
                return clause.Declaration == null
                    ? context.Compilation.GetTypeByMetadataName("System.Exception")
                    : context.SemanticModel.GetTypeInfo(clause.Declaration.Type, context.CancellationToken).Type as INamedTypeSymbol;
            }
        }
        else if (node is ThrowExpressionSyntax throwExpression)
        {
            expression = throwExpression.Expression;
        }
        else
        {
            return null;
        }

        if (expression.IsKind(SyntaxKind.NullLiteralExpression))
            return context.Compilation.GetTypeByMetadataName("System.NullReferenceException");
        return context.SemanticModel.GetTypeInfo(expression, context.CancellationToken).Type as INamedTypeSymbol;
    }

    private static bool ShouldVisit(SyntaxNode node)
    {
        return node is not AnonymousFunctionExpressionSyntax &&
            node is not LocalFunctionStatementSyntax &&
            node is not BaseTypeDeclarationSyntax;
    }

    private static bool IsCaught(SyntaxNodeAnalysisContext context, SyntaxNode node, INamedTypeSymbol exception)
    {
        foreach (var ancestor in node.Ancestors().TakeWhile(ancestor => ancestor != context.Node))
        {
            if (ancestor is not TryStatementSyntax statement || !statement.Block.Span.Contains(node.Span))
                continue;

            foreach (var clause in statement.Catches)
            {
                if (clause.Filter != null)
                    continue;
                if (clause.Declaration == null)
                    return true;
                var caught = context.SemanticModel.GetTypeInfo(clause.Declaration.Type, context.CancellationToken).Type;
                if (IsDerivedFrom(exception, caught))
                    return true;
            }
        }
        return false;
    }

    private static bool IsDerivedFrom(INamedTypeSymbol type, ITypeSymbol expected)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, expected))
                return true;
        }
        return false;
    }

    private static bool IsDocumented(INamedTypeSymbol exception, HashSet<string> documented)
    {
        for (var current = exception; current != null; current = current.BaseType)
        {
            if (documented.Contains(current.GetDocumentationCommentId()))
                return true;
        }
        return false;
    }

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeDeclaration,
            SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration, SyntaxKind.InterfaceDeclaration,
            SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration, SyntaxKind.EnumDeclaration,
            SyntaxKind.DelegateDeclaration, SyntaxKind.EnumMemberDeclaration, SyntaxKind.ConstructorDeclaration,
            SyntaxKind.MethodDeclaration, SyntaxKind.OperatorDeclaration, SyntaxKind.ConversionOperatorDeclaration,
            SyntaxKind.PropertyDeclaration, SyntaxKind.IndexerDeclaration, SyntaxKind.FieldDeclaration,
            SyntaxKind.EventDeclaration, SyntaxKind.EventFieldDeclaration);
    }
}
