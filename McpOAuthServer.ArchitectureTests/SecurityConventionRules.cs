using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static partial class SecurityConventionRules
    {
        private static readonly IEnumerable<string> credentialKeywords =
        [
            "password", "passwd", "pwd", "passphrase", "secret", "apikey", "api_key", "connectionstring"
        ];

        internal static IEnumerable<string> Check(SyntaxTree tree, SemanticModel model)
        {
            SyntaxNode root = tree.GetRoot();

            return CheckHardcodedAddresses(tree, root)
                .Concat(CheckHardcodedCredentials(tree, root))
                .Concat(CheckInsecureApis(tree, root, model))
                .Concat(CheckForbiddenSecurityAttributes(tree, root, model));
        }

        [GeneratedRegex(@"\b\d{1,3}(\.\d{1,3}){3}\b")]
        private static partial Regex AddressPattern { get; }

        [GeneratedRegex(@"\b127\.\d{1,3}\.\d{1,3}\.\d{1,3}\b")]
        private static partial Regex LoopbackPattern { get; }

        [GeneratedRegex(@"\b255\.255\.255\.255\b")]
        private static partial Regex BroadcastPattern { get; }

        [GeneratedRegex(@"\b0\.0\.0\.0\b")]
        private static partial Regex UnspecifiedPattern { get; }

        [GeneratedRegex(@"\b(192\.0\.2|198\.51\.100|203\.0\.113)\.\d{1,3}\b")]
        private static partial Regex DocumentationPattern { get; }

        private static IEnumerable<string> CheckHardcodedAddresses(
            SyntaxTree tree,
            SyntaxNode root)
        {
            foreach (LiteralExpressionSyntax literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
            {
                if (!literal.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    continue;
                }

                string value = literal.Token.ValueText;

                if (!AddressPattern.IsMatch(value) || IsExemptAddress(value))
                {
                    continue;
                }

                yield return ConventionHelper.Describe(
                    literal,
                    "SECURITY-HARDCODED-IP",
                    "Never hardcode IP addresses; read them from configuration.");
            }
        }

        private static bool IsExemptAddress(string value)
            => LoopbackPattern.IsMatch(value) || BroadcastPattern.IsMatch(value) ||
                UnspecifiedPattern.IsMatch(value) || DocumentationPattern.IsMatch(value);

        private static IEnumerable<string> CheckHardcodedCredentials(
            SyntaxTree tree,
            SyntaxNode root)
        {
            if (ArchitectureTestSources.GetRole(tree.FilePath) == "Test")
            {
                yield break;
            }

            foreach (AssignmentExpressionSyntax assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            {
                if (assignment.Right is not LiteralExpressionSyntax { RawKind: (int)SyntaxKind.StringLiteralExpression } literal)
                {
                    continue;
                }

                string left = assignment.Left.ToString();

                if (credentialKeywords.Any(keyword => left.EndsWith(keyword, StringComparison.OrdinalIgnoreCase)) &&
                    !string.IsNullOrWhiteSpace(literal.Token.ValueText))
                {
                    yield return ConventionHelper.Describe(
                        assignment,
                        "SECURITY-HARDCODED-CREDENTIAL",
                        "Never hardcode credentials; read them from a secret store or configuration.");
                }
            }
        }

        private static IEnumerable<string> CheckInsecureApis(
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

                string type = constructor.ContainingType.ToDisplayString();

                if (type == "System.Random")
                {
                    yield return ConventionHelper.Describe(
                        creation,
                        "SECURITY-INSECURE-RANDOM",
                        "Use RandomNumberGenerator for security-sensitive values.");
                }

                if (type is "System.Security.Cryptography.MD5" or "System.Security.Cryptography.SHA1" or
                    "System.Security.Cryptography.SHA1Managed")
                {
                    yield return ConventionHelper.Describe(
                        creation,
                        "SECURITY-WEAK-HASH",
                        "Never use MD5 or SHA-1 for security purposes.");
                }

                if (type == "System.Text.RegularExpressions.Regex" &&
                    creation.ArgumentList is not null &&
                    creation.ArgumentList.Arguments.Count > 0)
                {
                    bool hasTimeout = creation.ArgumentList.Arguments.Any(argument =>
                        model.GetTypeInfo(argument.Expression).Type?.ToDisplayString() == "System.TimeSpan");
                    bool hasOption = creation.ArgumentList.Arguments.Any(argument =>
                        argument.Expression.ToString().Contains("NonBacktracking", StringComparison.Ordinal));

                    if (!hasTimeout && !hasOption)
                    {
                        yield return ConventionHelper.Describe(
                            creation,
                            "SECURITY-REGEX-TIMEOUT",
                            "Specify a timeout for every Regex, or use RegexOptions.NonBacktracking.");
                    }
                }
            }

            foreach (UnsafeStatementSyntax unsafeStatement in root.DescendantNodes().OfType<UnsafeStatementSyntax>())
            {
                yield return ConventionHelper.Describe(
                    unsafeStatement,
                    "SECURITY-UNSAFE",
                    "Never use unsafe code blocks unless strictly necessary.");
            }
        }

        private static IEnumerable<string> CheckForbiddenSecurityAttributes(
            SyntaxTree tree,
            SyntaxNode root,
            SemanticModel model)
        {
            foreach (AttributeSyntax attribute in root.DescendantNodes().OfType<AttributeSyntax>())
            {
                if (model.GetSymbolInfo(attribute).Symbol is not IMethodSymbol constructor)
                {
                    continue;
                }

                string name = constructor.ContainingType.Name;

                if (name is "IgnoreAntiforgeryTokenAttribute" or "ValidateInputAttribute" or
                    "DisableRequestSizeLimitAttribute" or "IgnoreAntiforgeryToken")
                {
                    yield return ConventionHelper.Describe(
                        attribute,
                        "SECURITY-WEAKENED-PROTECTION",
                        $"{name} weakens a required protection and is prohibited.");
                }
            }

            foreach (InvocationExpressionSyntax invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
                {
                    continue;
                }

                if (method.Name == "AllowAnyOrigin")
                {
                    yield return ConventionHelper.Describe(
                        invocation,
                        "SECURITY-CORS-WILDCARD",
                        "Never permit all origins in CORS; enumerate authorised origins.");
                }

                if (method.Name == "UseDeveloperExceptionPage" &&
                    !invocation.Ancestors().OfType<IfStatementSyntax>().Any(conditional =>
                        conditional.Condition.ToString().Contains("IsDevelopment", StringComparison.Ordinal)))
                {
                    yield return ConventionHelper.Describe(
                        invocation,
                        "SECURITY-DEVELOPER-PAGE",
                        "Guard UseDeveloperExceptionPage with env.IsDevelopment().");
                }
            }
        }
    }
}
