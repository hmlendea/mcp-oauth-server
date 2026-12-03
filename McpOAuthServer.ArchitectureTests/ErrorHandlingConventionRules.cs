using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class ErrorHandlingConventionRules
    {
        internal static IEnumerable<string> Check(SyntaxTree tree, SemanticModel model)
        {
            SyntaxNode root = tree.GetRoot();

            return CheckExplicitCasts(tree, root, model)
                .Concat(CheckDiscouragedExceptions(tree, root, model))
                .Concat(CheckErrorMessages(tree, root));
        }

        private static IEnumerable<string> CheckExplicitCasts(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (CastExpressionSyntax cast in root.DescendantNodes().OfType<CastExpressionSyntax>())
            {
                if (cast.Expression is LiteralExpressionSyntax || cast.Expression is PrefixUnaryExpressionSyntax)
                {
                    continue;
                }

                ITypeSymbol? target = model.GetTypeInfo(cast.Type).Type;
                ITypeSymbol? source = model.GetTypeInfo(cast.Expression).Type;

                if (target is null || source is null || target.SpecialType != SpecialType.None)
                {
                    continue;
                }

                if (source.SpecialType is not SpecialType.None && source.SpecialType != SpecialType.System_Object)
                {
                    continue;
                }

                if (target is not INamedTypeSymbol named)
                {
                    continue;
                }

                if (named.BaseType is not null &&
                    (named.BaseType.SpecialType == SpecialType.System_Object ||
                     named.BaseType.ToDisplayString().StartsWith("System.", StringComparison.Ordinal)))
                {
                    continue;
                }

                yield return ConventionHelper.Describe(
                    cast,
                    "ERROR-EXPLICIT-CAST",
                    "Prefer 'as' over a direct cast when the conversion may fail.");
            }
        }

        private static IEnumerable<string> CheckDiscouragedExceptions(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (ObjectCreationExpressionSyntax creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                if (model.GetSymbolInfo(creation).Symbol is not IMethodSymbol constructor)
                {
                    continue;
                }

                string name = constructor.ContainingType.ToDisplayString();

                if (name is "System.Exception" or "System.ApplicationException" or "System.SystemException" &&
                    creation.Ancestors().OfType<CatchClauseSyntax>().Any() == false &&
                    IsRethrowOrGeneralThrow(creation))
                {
                    yield return ConventionHelper.Describe(
                        creation,
                        "ERROR-BCL-EXCEPTION",
                        "Prefer a specific BCL exception that fits the failure.");
                }
            }
        }

        private static bool IsRethrowOrGeneralThrow(ObjectCreationExpressionSyntax creation)
            => creation.Parent is ThrowStatementSyntax;

        private static IEnumerable<string> CheckErrorMessages(SyntaxTree tree, SyntaxNode root)
        {
            string[] repeated = [.. root.DescendantNodes().OfType<ThrowStatementSyntax>()
                .SelectMany(statement => statement.DescendantNodes().OfType<LiteralExpressionSyntax>())
                .Where(literal => literal.IsKind(SyntaxKind.StringLiteralExpression))
                .Select(literal => literal.Token.ValueText)
                .Where(value => value.Length > 40)
                .GroupBy(value => value, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)];

            foreach (string message in repeated)
            {
                yield return ConventionHelper.Describe(
                    tree,
                    1,
                    "ERROR-MESSAGE-CENTRALISATION",
                    $"Repeated error message '{message}' must be centralised in a dedicated constants type.");
            }
        }
    }
}
