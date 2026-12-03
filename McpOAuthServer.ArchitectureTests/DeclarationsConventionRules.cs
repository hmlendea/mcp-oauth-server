using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class DeclarationsConventionRules
    {
        internal static IEnumerable<string> Check(SyntaxTree tree, SemanticModel model)
        {
            SyntaxNode root = tree.GetRoot();

            return CheckInterfacePairing(tree, root, model)
                .Concat(CheckMappingLocality(tree, root, model))
                .Concat(CheckCustomExceptions(tree, root, model))
                .Concat(CheckConstants(tree, root, model));
        }

        private static IEnumerable<string> CheckInterfacePairing(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            if (ArchitectureTestSources.GetRole(tree.FilePath) == "Test")
            {
                yield break;
            }

            foreach (ClassDeclarationSyntax type in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (type.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                    type.Modifiers.Any(SyntaxKind.AbstractKeyword) ||
                    type.Modifiers.Any(SyntaxKind.PartialKeyword) ||
                    type.Identifier.ValueText is "Startup" or "Program")
                {
                    continue;
                }

                INamedTypeSymbol? symbol = model.GetDeclaredSymbol(type);

                if (symbol is null || IsDataType(type, symbol))
                {
                    continue;
                }

                if (HasBase(symbol, "Microsoft.AspNetCore.Mvc.ControllerBase"))
                {
                    continue;
                }

                IMethodSymbol[] publicMethods = [.. symbol.GetMembers().OfType<IMethodSymbol>()
                    .Where(method => method.MethodKind == MethodKind.Ordinary &&
                        method.DeclaredAccessibility == Accessibility.Public &&
                        !method.IsStatic)];

                if (publicMethods.Length == 0)
                {
                    continue;
                }

                string expected = $"I{type.Identifier.ValueText}";

                if (!symbol.ContainingNamespace.GetTypeMembers(expected).Any())
                {
                    yield return ConventionHelper.Describe(
                        type,
                        "DECLARATION-INTERFACE-PAIRING",
                        $"{type.Identifier.ValueText} has public instance methods and requires a colocated {expected} interface.");
                }
            }
        }

        private static IEnumerable<string> CheckMappingLocality(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (ClassDeclarationSyntax type in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (type.Identifier.ValueText.EndsWith("MappingExtensions", StringComparison.Ordinal))
                {
                    continue;
                }

                TypeDeclarationSyntax? containing = type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();

                foreach (MethodDeclarationSyntax method in type.Members.OfType<MethodDeclarationSyntax>())
                {
                    bool isMappingShape = method.ReturnType is IdentifierNameSyntax or QualifiedNameSyntax &&
                        method.ParameterList.Parameters.Count == 1 &&
                        method.Identifier.ValueText.StartsWith("To", StringComparison.Ordinal) &&
                        (method.Identifier.ValueText.EndsWith("Model", StringComparison.Ordinal) ||
                         method.Identifier.ValueText.EndsWith("Models", StringComparison.Ordinal) ||
                         method.Identifier.ValueText.EndsWith("DataObject", StringComparison.Ordinal) ||
                         method.Identifier.ValueText.EndsWith("DataObjects", StringComparison.Ordinal));

                    if (isMappingShape && containing is not null)
                    {
                        yield return ConventionHelper.Describe(
                            method,
                            "DECLARATION-MAPPING-LOCALITY",
                            "Mapping methods belong only in dedicated *MappingExtensions classes.");
                    }
                }
            }
        }

        private static IEnumerable<string> CheckCustomExceptions(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (ClassDeclarationSyntax type in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                INamedTypeSymbol? symbol = model.GetDeclaredSymbol(type);

                if (symbol is null || symbol.BaseType is null ||
                    !string.Equals(symbol.BaseType.ToDisplayString(), "System.Exception", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!type.Identifier.ValueText.EndsWith("Exception", StringComparison.Ordinal))
                {
                    yield return ConventionHelper.Describe(
                        type,
                        "DECLARATION-EXCEPTION-SUFFIX",
                        "Custom exception names must end with Exception.");
                }

                foreach (ConstructorDeclarationSyntax constructor in type.Members.OfType<ConstructorDeclarationSyntax>())
                {
                    if (constructor.ParameterList.Parameters.Any(parameter =>
                        model.GetTypeInfo(parameter.Type!).Type is INamedTypeSymbol parameterType &&
                        (parameterType.ToDisplayString() == "System.Exception" || HasBase(parameterType, "System.Exception"))))
                    {
                        continue;
                    }

                    int arity = constructor.ParameterList.Parameters.Count;
                    bool hasInnerOverload = type.Members.OfType<ConstructorDeclarationSyntax>().Any(candidate =>
                        candidate.ParameterList.Parameters.Count == arity + 1 &&
                        candidate.ParameterList.Parameters.Take(arity).Select(parameter => parameter.Type!.ToString())
                            .SequenceEqual(constructor.ParameterList.Parameters.Select(parameter => parameter.Type!.ToString()), StringComparer.Ordinal) &&
                        candidate.ParameterList.Parameters[^1].Type!.ToString().Contains("Exception", StringComparison.Ordinal));

                    if (!hasInnerOverload)
                    {
                        yield return ConventionHelper.Describe(
                            constructor,
                            "DECLARATION-EXCEPTION-INNER",
                            "Each exception constructor needs a matching innerException overload.");
                    }
                }
            }
        }

        private static IEnumerable<string> CheckConstants(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (FieldDeclarationSyntax field in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
            {
                if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) ||
                    !field.Modifiers.Any(SyntaxKind.PublicKeyword))
                {
                    continue;
                }

                yield return ConventionHelper.Describe(
                    field,
                    "DECLARATION-PUBLIC-CONST",
                    "Public constant values must use a static expression-bodied property, not public const.");
            }
        }

        internal static bool IsDataType(ClassDeclarationSyntax type, INamedTypeSymbol symbol)
        {
            string role = ArchitectureTestSources.GetRole(type.SyntaxTree.FilePath);
            string space = symbol.ContainingNamespace.ToDisplayString();

            return role is "Configuration" or "DataAccess" ||
                space.EndsWith(".Models", StringComparison.Ordinal) ||
                space.EndsWith(".DataObjects", StringComparison.Ordinal) ||
                role == "Api" && (symbol.Name.EndsWith("Request", StringComparison.Ordinal) ||
                    symbol.Name.EndsWith("Response", StringComparison.Ordinal));
        }

        internal static bool HasBase(INamedTypeSymbol symbol, string expected)
        {
            INamedTypeSymbol? current = symbol;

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
