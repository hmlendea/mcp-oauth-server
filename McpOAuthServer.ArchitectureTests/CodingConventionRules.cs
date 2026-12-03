using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class CodingConventionRules
    {
        internal static IEnumerable<string> Check(SyntaxTree tree, SemanticModel model)
        {
            SyntaxNode root = tree.GetRoot();

            return CheckCompoundAssignment(tree, root)
                .Concat(CheckGlobalUsings(tree, root))
                .Concat(CheckInlineQualifiedTypes(tree, root, model))
                .Concat(CheckOverloadOrdering(tree, root))
                .Concat(CheckStaticEligibility(tree, root, model))
                .Concat(CheckCancellationTokenPlacement(tree, root, model))
                .Concat(CheckAsynchronousDeclarations(tree, root, model));
        }

        private static IEnumerable<string> CheckCompoundAssignment(
            SyntaxTree tree,
            SyntaxNode root)
        {
            foreach (AssignmentExpressionSyntax assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) ||
                    assignment.Right is not BinaryExpressionSyntax binary)
                {
                    continue;
                }

                bool isIncrement = binary.IsKind(SyntaxKind.AddExpression) && IsOne(binary.Right);
                bool isDecrement = binary.IsKind(SyntaxKind.SubtractExpression) && IsOne(binary.Right);

                if ((isIncrement || isDecrement) &&
                    string.Equals(assignment.Left.ToString(), binary.Left.ToString(), StringComparison.Ordinal))
                {
                    yield return ConventionHelper.Describe(
                        assignment,
                        "CODING-COMPOUND-ASSIGNMENT",
                        "Use += 1 or -= 1 instead of a = a + 1 or a = a - 1.");
                }
            }
        }

        private static bool IsOne(ExpressionSyntax expression)
            => expression is LiteralExpressionSyntax literal &&
                literal.IsKind(SyntaxKind.NumericLiteralExpression) &&
                string.Equals(literal.Token.ValueText, "1", StringComparison.Ordinal);

        private static IEnumerable<string> CheckGlobalUsings(SyntaxTree tree, SyntaxNode root)
        {
            foreach (UsingDirectiveSyntax directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
            {
                if (directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword))
                {
                    yield return ConventionHelper.Describe(
                        directive,
                        "CODING-GLOBAL-USING",
                        "Global using directives are prohibited; add a using to each file.");
                }
            }
        }

        private static IEnumerable<string> CheckInlineQualifiedTypes(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (MemberAccessExpressionSyntax access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                ExpressionSyntax left = access.Expression;

                if (left is not IdentifierNameSyntax and not QualifiedNameSyntax)
                {
                    continue;
                }

                string text = left.ToString();

                if (!text.StartsWith("System.", StringComparison.Ordinal) &&
                    !text.StartsWith("Microsoft.", StringComparison.Ordinal) &&
                    !text.StartsWith("McpOAuthServer.", StringComparison.Ordinal))
                {
                    continue;
                }

                if (model.GetSymbolInfo(left).Symbol is not INamedTypeSymbol)
                {
                    continue;
                }

                if (access.Parent is QualifiedNameSyntax or UsingDirectiveSyntax)
                {
                    continue;
                }

                yield return ConventionHelper.Describe(
                    access,
                    "CODING-FULLY-QUALIFIED-TYPE",
                    "Add a using directive instead of an inline fully qualified type.");
            }
        }

        private static IEnumerable<string> CheckOverloadOrdering(
            SyntaxTree tree,
            SyntaxNode root)
        {
            foreach (TypeDeclarationSyntax type in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                MethodDeclarationSyntax[] methods = [.. type.Members.OfType<MethodDeclarationSyntax>()];

                for (int index = 0; index < methods.Length; index++)
                {
                    MethodDeclarationSyntax method = methods[index];
                    string name = method.Identifier.ValueText;
                    int[] grouped = [.. methods
                        .Select((candidate, position) => position)
                        .Where(position => string.Equals(methods[position].Identifier.ValueText, name, StringComparison.Ordinal))];

                    if (grouped.Length < 2)
                    {
                        continue;
                    }

                    int lastGrouped = grouped[^1];

                    if (methods.Skip(grouped[0]).Take(lastGrouped - grouped[0] + 1)
                        .Any(candidate => !string.Equals(candidate.Identifier.ValueText, name, StringComparison.Ordinal)))
                    {
                        yield return ConventionHelper.Describe(
                            method,
                            "CODING-OVERLOAD-ADJACENCY",
                            $"Overloads of {name} must be declared adjacent to one another.");
                    }

                    int[] counts = [.. grouped.Select(position => methods[position].ParameterList.Parameters.Count)];

                    if (counts.SequenceEqual(counts.OrderBy(count => count)) is false)
                    {
                        yield return ConventionHelper.Describe(
                            method,
                            "CODING-OVERLOAD-ORDER",
                            $"Overloads of {name} must be ordered from fewest to most parameters.");
                    }
                }
            }
        }

        private static IEnumerable<string> CheckStaticEligibility(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            if (ArchitectureTestSources.GetRole(tree.FilePath) == "Test")
            {
                yield break;
            }

            foreach (MethodDeclarationSyntax method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                ClassDeclarationSyntax? containingType = method.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();

                if (containingType?.ParameterList is not null ||
                    containingType?.BaseList?.Types.Any(type => type.ToString().Contains("ControllerBase", StringComparison.Ordinal)) == true)
                {
                    continue;
                }

                if (method.Parent is InterfaceDeclarationSyntax ||
                    method.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                    method.Modifiers.Any(SyntaxKind.VirtualKeyword) ||
                    method.Modifiers.Any(SyntaxKind.OverrideKeyword) ||
                    method.Modifiers.Any(SyntaxKind.AbstractKeyword) ||
                    method.Modifiers.Any(SyntaxKind.PartialKeyword) ||
                    method.ExplicitInterfaceSpecifier is not null)
                {
                    continue;
                }

                if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol ||
                    symbol.MethodKind != MethodKind.Ordinary ||
                    symbol.IsOverride ||
                    ImplementsInterfaceMember(symbol))
                {
                    continue;
                }

                if (UsesInstanceState(method, model, symbol.ContainingType))
                {
                    continue;
                }

                if (symbol.ContainingType.Name == "Startup" &&
                    method.Identifier.ValueText is "Configure" or "ConfigureServices")
                {
                    continue;
                }

                yield return ConventionHelper.Describe(
                    method,
                    "CODING-STATIC-ELIGIBILITY",
                    $"{method.Identifier.ValueText} has no instance state and must be static.");
            }
        }

        private static bool ImplementsInterfaceMember(IMethodSymbol method)
            => method.ContainingType.AllInterfaces
                .SelectMany(contract => contract.GetMembers().OfType<IMethodSymbol>())
                .Any(interfaceMethod => SymbolEqualityComparer.Default.Equals(
                    method.ContainingType.FindImplementationForInterfaceMember(interfaceMethod), method));

        private static bool UsesInstanceState(
            MethodDeclarationSyntax method,
            SemanticModel model,
            INamedTypeSymbol containingType)
        {
            foreach (SyntaxNode node in method.DescendantNodes())
            {
                if (node is ThisExpressionSyntax or BaseExpressionSyntax)
                {
                    return true;
                }

                if (node is not IdentifierNameSyntax and not MemberAccessExpressionSyntax)
                {
                    continue;
                }

                ISymbol? symbol = model.GetSymbolInfo(node).Symbol;

                if (symbol is null || symbol.IsStatic)
                {
                    continue;
                }

                if (symbol is IFieldSymbol or IPropertySymbol or IEventSymbol or IMethodSymbol &&
                    symbol.ContainingType is not null &&
                    SymbolEqualityComparer.Default.Equals(symbol.ContainingType, containingType))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<string> CheckCancellationTokenPlacement(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (MethodDeclarationSyntax method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                ParameterSyntax[] tokens = [.. method.ParameterList.Parameters
                    .Where(parameter => model.GetTypeInfo(parameter.Type!).Type?.ToDisplayString() == "System.Threading.CancellationToken")];

                if (tokens.Length == 0)
                {
                    continue;
                }

                ParameterSyntax last = method.ParameterList.Parameters[^1];

                if (tokens.Length > 1 || !string.Equals(tokens[0].Identifier.ValueText, last.Identifier.ValueText, StringComparison.Ordinal))
                {
                    yield return ConventionHelper.Describe(
                        method,
                        "CODING-CANCELLATION-LAST",
                        "CancellationToken must be the single, final parameter in an authored asynchronous signature.");
                }
            }
        }

        private static IEnumerable<string> CheckAsynchronousDeclarations(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (MethodDeclarationSyntax method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (!method.Modifiers.Any(SyntaxKind.AsyncKeyword))
                {
                    continue;
                }

                if (method.DescendantNodes().OfType<AwaitExpressionSyntax>().Any())
                {
                    continue;
                }

                yield return ConventionHelper.Describe(
                    method,
                    "CODING-ASYNC-REQUIRED",
                    "Only introduce async when an asynchronous operation or contract requires it.");
            }
        }
    }
}
