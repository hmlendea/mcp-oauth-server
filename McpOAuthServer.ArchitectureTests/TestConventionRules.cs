using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class TestConventionRules
    {
        private static readonly IEnumerable<string> legacyAssertions =
        [
            "AreEqual", "AreNotEqual", "IsTrue", "IsFalse", "IsNull", "IsNotNull", "IsEmpty", "IsNotEmpty"
        ];

        internal static IEnumerable<string> Check(
            CSharpCompilation compilation,
            bool isBusinessUnitProject)
        {
            IEnumerable<SyntaxTree> trees = [.. compilation.SyntaxTrees];

            return CheckFixtures(trees, compilation)
                .Concat(CheckLegacyAssertions(trees, compilation))
                .Concat(CheckUnapprovedFrameworks(trees, compilation, isBusinessUnitProject))
                .Concat(CheckParameterisation(trees, compilation, isBusinessUnitProject))
                .Concat(CheckConsoleGuards(trees));
        }

        private static IEnumerable<string> CheckFixtures(
            IEnumerable<SyntaxTree> trees,
            CSharpCompilation compilation)
        {
            foreach (ClassDeclarationSyntax type in trees.SelectMany(tree =>
                tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()))
            {
                if (!type.Identifier.ValueText.EndsWith("Tests", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!ConventionHelper.HasAttribute(type, "TestFixtureAttribute", compilation))
                {
                    yield return ConventionHelper.Describe(
                        type,
                        "TEST-FIXTURE-ATTRIBUTE",
                        "NUnit fixtures require the TestFixture attribute.");
                }

                if (!type.Modifiers.Any(SyntaxKind.PublicKeyword) || !type.Modifiers.Any(SyntaxKind.SealedKeyword))
                {
                    yield return ConventionHelper.Describe(
                        type,
                        "TEST-FIXTURE-DECLARATION",
                        "Test fixtures must be public sealed classes.");
                }
            }
        }

        private static IEnumerable<string> CheckLegacyAssertions(
            IEnumerable<SyntaxTree> trees,
            CSharpCompilation compilation)
        {
            foreach (InvocationExpressionSyntax invocation in trees.SelectMany(tree =>
                tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()))
            {
                if (compilation.GetSemanticModel(invocation.SyntaxTree).GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
                {
                    continue;
                }

                if (method.ContainingType.Name is not ("Assert" or "ClassicAssert") ||
                    !method.ContainingNamespace.ToDisplayString().StartsWith("NUnit.Framework", StringComparison.Ordinal))
                {
                    continue;
                }

                if (legacyAssertions.Contains(method.Name, StringComparer.Ordinal))
                {
                    yield return ConventionHelper.Describe(
                        invocation,
                        "TEST-LEGACY-ASSERTION",
                        $"Use the NUnit constraint model instead of Assert.{method.Name}.");
                }
            }
        }

        private static IEnumerable<string> CheckUnitNames(
            IEnumerable<SyntaxTree> trees,
            CSharpCompilation compilation,
            bool isBusinessUnitProject)
        {
            if (!isBusinessUnitProject)
            {
                yield break;
            }

            foreach (MethodDeclarationSyntax method in trees.SelectMany(tree =>
                tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()))
            {
                string name = method.Identifier.ValueText;

                if (name.StartsWith("Build", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!name.StartsWith("Given", StringComparison.Ordinal) ||
                    !name.Contains("_When", StringComparison.Ordinal) ||
                    !name.Contains("_Then", StringComparison.Ordinal))
                {
                    yield return ConventionHelper.Describe(
                        method,
                        "TEST-UNIT-NAMING",
                        "Business unit tests require Given..._When..._Then... names.");
                }
            }
        }

        private static IEnumerable<string> CheckParameterisation(
            IEnumerable<SyntaxTree> trees,
            CSharpCompilation compilation,
            bool isBusinessUnitProject)
        {
            if (!isBusinessUnitProject)
            {
                yield break;
            }

            foreach (MethodDeclarationSyntax method in trees.SelectMany(tree =>
                tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()))
            {
                int cases = method.AttributeLists.SelectMany(list => list.Attributes).Count(attribute =>
                    compilation.GetSemanticModel(method.SyntaxTree).GetSymbolInfo(attribute).Symbol is IMethodSymbol constructor &&
                    constructor.ContainingType.Name == "TestCaseAttribute");

                if (cases == 1)
                {
                    yield return ConventionHelper.Describe(
                        method,
                        "TEST-UNIT-PARAMETERISATION",
                        "Parameterised unit tests require at least two test cases.");
                }
            }
        }

        private static IEnumerable<string> CheckUnapprovedFrameworks(
            IEnumerable<SyntaxTree> trees,
            CSharpCompilation compilation,
            bool isBusinessUnitProject)
        {
            if (!isBusinessUnitProject)
            {
                yield break;
            }

            foreach (SyntaxTree tree in trees)
            {
                foreach (IdentifierNameSyntax identifier in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
                {
                    if (compilation.GetSemanticModel(tree).GetSymbolInfo(identifier).Symbol is INamedTypeSymbol type &&
                        type.ContainingNamespace.ToDisplayString().StartsWith("Xunit", StringComparison.Ordinal))
                    {
                        yield return ConventionHelper.Describe(
                            identifier,
                            "TEST-UNAPPROVED-FRAMEWORK",
                            "Do not adopt xunit unless it was explicitly chosen as the project framework.");
                    }
                }
            }
        }

        private static IEnumerable<string> CheckConsoleGuards(IEnumerable<SyntaxTree> trees)
        {
            foreach (InvocationExpressionSyntax invocation in trees.SelectMany(tree =>
                tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()))
            {
                if (invocation.Expression is not MemberAccessExpressionSyntax access ||
                    access.Expression.ToString() != "Console")
                {
                    continue;
                }

                bool isGuarded = invocation.Ancestors().OfType<IfStatementSyntax>().Any(conditional =>
                    conditional.Condition.ToString().Contains("IsInputRedirected", StringComparison.Ordinal) ||
                    conditional.Condition.ToString().Contains("IsOutputRedirected", StringComparison.Ordinal) ||
                    conditional.Condition.ToString().Contains("BufferWidth", StringComparison.Ordinal));

                bool isParityComparison = invocation.Ancestors().OfType<InvocationExpressionSyntax>().Any(outer =>
                    outer.Expression is MemberAccessExpressionSyntax outerAccess &&
                    outerAccess.Expression.ToString() == "System.Console");

                if (isGuarded || isParityComparison)
                {
                    continue;
                }

                yield return ConventionHelper.Describe(
                    invocation,
                    "TEST-CONSOLE-GUARD",
                    "Console assertions must be guarded or compared against the equivalent System.Console call.");
            }
        }
    }
}
