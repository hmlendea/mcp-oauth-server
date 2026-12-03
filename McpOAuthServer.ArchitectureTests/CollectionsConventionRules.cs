using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class CollectionsConventionRules
    {
        private static readonly IEnumerable<string> concreteCollectionNames =
        [
            "System.Collections.Generic.List`1",
            "System.Collections.Generic.IList`1",
            "System.Collections.Generic.IReadOnlyList`1",
            "System.Collections.Generic.IReadOnlyCollection`1",
            "System.Collections.Generic.HashSet`1",
            "System.Collections.Generic.ISet`1",
            "System.Collections.Generic.Dictionary`2",
            "System.Collections.Generic.IDictionary`2",
            "System.Collections.Generic.SortedDictionary`2",
            "System.Collections.Generic.SortedSet`1",
            "System.Collections.Generic.Queue`1",
            "System.Collections.Generic.Stack`1"
        ];

        internal static IEnumerable<string> Check(SyntaxTree tree, SemanticModel model)
        {
            SyntaxNode root = tree.GetRoot();

            return CheckPropertyContracts(tree, root, model)
                .Concat(CheckMethodContracts(tree, root, model))
                .Concat(CheckInlineInitialisers(tree, root, model));
        }

        private static IEnumerable<string> CheckPropertyContracts(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (PropertyDeclarationSyntax property in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
            {
                if (IsXmlSerialisedDataObjectProperty(property, model))
                {
                    continue;
                }

                if (IsFrameworkProperty(property, model))
                {
                    continue;
                }

                if (model.GetTypeInfo(property.Type).Type is ITypeSymbol type &&
                    IsConcreteCollection(type))
                {
                    yield return ConventionHelper.Describe(
                        property,
                        "COLLECTION-CONTRACT",
                        "Use IEnumerable<T> for every collection contract.");
                }
            }
        }

        private static IEnumerable<string> CheckMethodContracts(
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
                if (model.GetDeclaredSymbol(method) is not IMethodSymbol symbol)
                {
                    continue;
                }

                if (IsFrameworkMethod(method, symbol))
                {
                    continue;
                }

                foreach (ITypeSymbol contract in symbol.Parameters.Select(parameter => parameter.Type).Append(symbol.ReturnType))
                {
                    if (IsConcreteCollection(contract))
                    {
                        yield return ConventionHelper.Describe(
                            method,
                            "COLLECTION-CONTRACT",
                            $"{method.Identifier.ValueText}: collection parameters and returns must use IEnumerable<T>.");
                    }
                }
            }
        }

        private static IEnumerable<string> CheckInlineInitialisers(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (BaseObjectCreationExpressionSyntax creation in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                if (creation.ArgumentList?.Arguments.Count != 0 && creation.ArgumentList is not null)
                {
                    continue;
                }

                if (model.GetTypeInfo(creation).Type is ITypeSymbol type &&
                    IsConcreteCollection(type) &&
                    !HasElementInitialiser(creation))
                {
                    yield return ConventionHelper.Describe(
                        creation,
                        "COLLECTION-EXPRESSION",
                        "Use a collection expression instead of an empty collection constructor.");
                }
            }
        }

        private static bool HasElementInitialiser(BaseObjectCreationExpressionSyntax creation)
            => creation is ObjectCreationExpressionSyntax objectCreation && objectCreation.Initializer is not null;

        private static bool IsConcreteCollection(ITypeSymbol type)
            => type is INamedTypeSymbol named &&
                concreteCollectionNames.Contains(named.OriginalDefinition.ToDisplayString(), StringComparer.Ordinal) &&
                named.TypeKind != TypeKind.Interface;

        private static bool IsXmlSerialisedDataObjectProperty(
            PropertyDeclarationSyntax property,
            SemanticModel model)
            => property.Parent is ClassDeclarationSyntax type &&
                type.BaseList?.Types.Any(basetype =>
                    basetype.Type.ToString().Contains("EntityBase", StringComparison.Ordinal)) == true;

        private static bool IsFrameworkProperty(
            PropertyDeclarationSyntax property,
            SemanticModel model)
        {
            ITypeSymbol? type = model.GetTypeInfo(property.Type).Type;

            return type is null || type.SpecialType == SpecialType.System_String;
        }

        private static bool IsFrameworkMethod(
            MethodDeclarationSyntax method,
            IMethodSymbol symbol)
        {
            string containing = symbol.ContainingType.ToDisplayString();

            if (containing is "McpOAuthServer.Program" or "McpOAuthServer.ServiceCollectionExtensions" or
                "McpOAuthServer.Startup" or "McpOAuthServer.ArchitectureTests.ConventionHelper")
            {
                return true;
            }

            if (!method.Modifiers.Any(SyntaxKind.PublicKeyword) &&
                !method.Modifiers.Any(SyntaxKind.InternalKeyword) &&
                !method.Modifiers.Any(SyntaxKind.ProtectedKeyword))
            {
                return false;
            }

            ITypeSymbol[] parameters = [.. symbol.Parameters.Select(parameter => parameter.Type)];

            return parameters.Any(parameter =>
                parameter is INamedTypeSymbol named &&
                named.ToDisplayString() is "Microsoft.Extensions.DependencyInjection.IServiceCollection");
        }
    }
}
