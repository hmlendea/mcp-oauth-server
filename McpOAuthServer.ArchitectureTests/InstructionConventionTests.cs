using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using NUnit.Framework;

namespace McpOAuthServer.ArchitectureTests
{
    [TestFixture]
    public sealed class InstructionConventionTests
    {
        [TestCase("McpOAuthServer")]
        [TestCase("McpOAuthServer.ArchitectureTests")]
        [TestCase("McpOAuthServer.IntegrationTests")]
        [TestCase("McpOAuthServer.UnitTests")]
        public void GivenASourceProject_WhenCheckingCodingRules_ThenTheDocumentedFormsAreUsed(string projectName)
            => AssertConventions(projectName, CodingConventionRules.Check);

        [TestCase("McpOAuthServer")]
        [TestCase("McpOAuthServer.ArchitectureTests")]
        [TestCase("McpOAuthServer.IntegrationTests")]
        [TestCase("McpOAuthServer.UnitTests")]
        public void GivenASourceProject_WhenCheckingDeclarationRules_ThenTheDocumentedFormsAreUsed(string projectName)
            => AssertConventions(projectName, DeclarationsConventionRules.Check);

        [TestCase("McpOAuthServer")]
        [TestCase("McpOAuthServer.ArchitectureTests")]
        [TestCase("McpOAuthServer.IntegrationTests")]
        [TestCase("McpOAuthServer.UnitTests")]
        public void GivenASourceProject_WhenCheckingCollectionRules_ThenEnumerableContractsAreUsed(string projectName)
            => AssertConventions(projectName, CollectionsConventionRules.Check);

        [TestCase("McpOAuthServer")]
        [TestCase("McpOAuthServer.ArchitectureTests")]
        [TestCase("McpOAuthServer.IntegrationTests")]
        [TestCase("McpOAuthServer.UnitTests")]
        public void GivenASourceProject_WhenCheckingSecurityRules_ThenForbiddenPatternsAreAbsent(string projectName)
            => AssertConventions(projectName, SecurityConventionRules.Check);

        [TestCase("McpOAuthServer")]
        [TestCase("McpOAuthServer.ArchitectureTests")]
        [TestCase("McpOAuthServer.IntegrationTests")]
        [TestCase("McpOAuthServer.UnitTests")]
        public void GivenASourceProject_WhenCheckingErrorHandlingRules_ThenNullAndCastRulesHold(string projectName)
            => AssertConventions(projectName, ErrorHandlingConventionRules.Check);

        [TestCase("McpOAuthServer")]
        [TestCase("McpOAuthServer.ArchitectureTests")]
        [TestCase("McpOAuthServer.IntegrationTests")]
        [TestCase("McpOAuthServer.UnitTests")]
        public void GivenASourceProject_WhenCheckingProviderRules_ThenLoggingAndNetworkRulesHold(string projectName)
            => AssertConventions(projectName, ProviderConventionRules.Check);

        [TestCase("McpOAuthServer.ArchitectureTests", false)]
        [TestCase("McpOAuthServer.IntegrationTests", false)]
        [TestCase("McpOAuthServer.UnitTests", true)]
        public void GivenATestProject_WhenCheckingTestRules_ThenFrameworkConventionsHold(
            string projectName,
            bool isBusinessUnitProject)
        {
            CSharpCompilation compilation = ArchitectureTestSources.Compilations[projectName];
            string[] violations = [.. TestConventionRules.Check(compilation, isBusinessUnitProject)];

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }

        private static void AssertConventions(
            string projectName,
            Func<SyntaxTree, SemanticModel, IEnumerable<string>> rule)
        {
            CSharpCompilation compilation = ArchitectureTestSources.Compilations[projectName];
            string[] violations = [.. compilation.SyntaxTrees.SelectMany(tree =>
                rule(tree, compilation.GetSemanticModel(tree)))];

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }
    }
}
