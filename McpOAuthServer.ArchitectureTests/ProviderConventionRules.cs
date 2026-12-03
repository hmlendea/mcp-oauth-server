using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class ProviderConventionRules
    {
        internal static IEnumerable<string> Check(SyntaxTree tree, SemanticModel model)
        {
            SyntaxNode root = tree.GetRoot();

            return CheckLoggingOperations(tree, root, model)
                .Concat(CheckConfigurationKeyMappings(tree, root, model))
                .Concat(CheckHttpClientCreation(tree, root, model));
        }

        private static IEnumerable<string> CheckLoggingOperations(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (InvocationExpressionSyntax invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
                {
                    continue;
                }

                if (!method.ContainingNamespace.ToDisplayString().StartsWith("NuciLog", StringComparison.Ordinal) ||
                    method.Name is not ("Debug" or "Info" or "Warn" or "Error" or "Fatal" or "Log" or "Write"))
                {
                    continue;
                }

                bool hasOperation = invocation.ArgumentList.Arguments.Any(argument =>
                    model.GetTypeInfo(argument.Expression).Type is ITypeSymbol argumentType &&
                    DerivesFrom(argumentType, "NuciLog.Core.Operation"));

                if (!hasOperation)
                {
                    yield return ConventionHelper.Describe(
                        invocation,
                        "PROVIDER-LOG-OPERATION",
                        "Every NuciLog call must carry an Operation.");
                }
            }
        }

        private static IEnumerable<string> CheckConfigurationKeyMappings(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            if (ArchitectureTestSources.GetRole(tree.FilePath) != "Configuration")
            {
                yield break;
            }

            foreach (PropertyDeclarationSyntax property in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
            {
                AttributeSyntax? mapping = property.AttributeLists.SelectMany(list => list.Attributes)
                    .FirstOrDefault(attribute => model.GetSymbolInfo(attribute).Symbol is IMethodSymbol constructor &&
                        constructor.ContainingType.Name == "ConfigurationKeyNameAttribute");

                string name = property.Identifier.ValueText;

                if (mapping?.ArgumentList?.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax literal)
                {
                    string configured = literal.Token.ValueText;

                    if (string.Equals(configured, name, StringComparison.OrdinalIgnoreCase))
                    {
                        yield return ConventionHelper.Describe(
                            mapping,
                            "PROVIDER-CONFIGURATION-KEY",
                            "Never add ConfigurationKeyName when the key differs only by case from the property name.");
                    }

                    continue;
                }

                if (name.EndsWith("Identifier", StringComparison.Ordinal))
                {
                    yield return ConventionHelper.Describe(
                        property,
                        "PROVIDER-CONFIGURATION-KEY",
                        $"Property {name} must bind the shortened key 'id' through ConfigurationKeyName.");
                }
            }
        }

        private static IEnumerable<string> CheckHttpClientCreation(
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

                if (constructor.ContainingType.ToDisplayString() == "System.Net.Http.HttpClient")
                {
                    yield return ConventionHelper.Describe(
                        creation,
                        "PROVIDER-HTTP-CLIENT",
                        "Instantiate HttpClient through NuciWeb.HTTP's HttpClientCreator.");
                }
            }
        }

        private static bool DerivesFrom(ITypeSymbol type, string expected)
        {
            ITypeSymbol? current = type;

            while (current is not null)
            {
                if (string.Equals(current.ToDisplayString(), expected, StringComparison.Ordinal))
                {
                    return true;
                }

                current = current.BaseType;
            }

            return false;
        }
    }
}
