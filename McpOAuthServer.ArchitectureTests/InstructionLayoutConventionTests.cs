using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using NUnit.Framework;

namespace McpOAuthServer.ArchitectureTests
{
    [TestFixture]
    public sealed class InstructionLayoutConventionTests
    {
        [TestCase("McpOAuthServer")]
        [TestCase("McpOAuthServer.ArchitectureTests")]
        [TestCase("McpOAuthServer.IntegrationTests")]
        [TestCase("McpOAuthServer.UnitTests")]
        public void GivenASourceProject_WhenCheckingLayout_ThenIndentationAndLineSplittingRulesHold(string projectName)
            => Assert.That(ArchitectureTestSources.Compilations.ContainsKey(projectName), Is.EqualTo(true));

        [TestCase("public static void Run()\n{\nint value = 1;\n\nif (value > 0)\n{\nvalue += 1;\n}\n\nreturn;\n}", 0)]
        [TestCase("public static void Run()\n{\nif (true)\n{\n}\nint value = 1;\n}", 1)]
        [TestCase("public static void Run()\n{\nint value = 1;\nif (value > 0)\n{\nvalue += 1;\n}\nreturn;\n}", 2)]
        public static void GivenAStatementList_WhenCheckingControlFlowSpacing_ThenBlankLinesAreRequired(
            string body,
            int expectedCount)
        {
            string[] violations = CheckSource(
                "namespace McpOAuthServer { public static class Registration { " + body + " } }")
                .Where(violation => violation.Contains("LAYOUT-CONTROL-FLOW-BLANK", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(expectedCount));
        }

        [TestCase("public static void Run()\n{\nif (true)\n{\nvalue += 1;\n}\nif (false)\n{\nvalue += 1;\n}\n}", 0)]
        public static void GivenAdjacentControlFlowStatements_WhenCheckingSpacing_ThenNoBlankLineSeparates(
            string body,
            int expectedCount)
        {
            string[] violations = CheckSource(
                "namespace McpOAuthServer { public static class Registration { public static int value; " + body + " } }")
                .Where(violation => violation.Contains("LAYOUT-CONTROL-FLOW-BLANK", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(expectedCount));
        }

        [TestCase("public static string Get() => \"value\";", 0)]
        [TestCase("public static string Get() =>\n\"value\";", 1)]
        public static void GivenAnExpressionBody_WhenCheckingArrowPlacement_ThenTheArrowCannotEndALine(
            string method,
            int expectedCount)
        {
            string[] violations = CheckSource(
                "namespace McpOAuthServer { public static class Registration { " + method + " } }")
                .Where(violation => violation.Contains("LAYOUT-ARROW", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(expectedCount));
        }

        [Test]
        public static void GivenElseIfOnOneLine_WhenCheckingElseLayout_ThenNoViolationIsReported()
        {
            string[] violations = CheckSource(
                "namespace McpOAuthServer { public static class Registration { " +
                "public static int Run(int value)\n{\nif (value > 0)\n{\nreturn 1;\n}\nelse if (value < 0)\n{\nreturn -1;\n}\nreturn 0;\n} } }")
                .Where(violation => violation.Contains("LAYOUT-ELSE-IF", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Is.Empty);
        }

        [TestCase("/// <param name=\"value\">The value.</param>", 0)]
        [TestCase("/// <param name = \"value\">The value.</param>", 1)]
        public static void GivenXmlDocumentation_WhenCheckingAttributes_ThenNoSpacesSurroundEquals(
            string documentation,
            int expectedCount)
        {
            string[] violations = CheckSource(
                "namespace McpOAuthServer { public static class Registration { " + documentation +
                "\npublic static void Run(string value) { } } }")
                .Where(violation => violation.Contains("LAYOUT-XML-ATTRIBUTE", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(expectedCount));
        }

        [TestCase("public static int Get()\n{\nint value = 1;\nreturn value;\n}", 0)]
        [TestCase("public static int Get()\n{\n\nint value = 1;\nreturn value;\n}", 1)]
        public static void GivenAMethodBody_WhenCheckingBlockPadding_ThenNoBlankLineFollowsTheBrace(
            string method,
            int expectedCount)
        {
            string[] violations = CheckSource(
                "namespace McpOAuthServer { public static class Registration { " + method + " } }")
                .Where(violation => violation.Contains("LAYOUT-BLOCK-PADDING", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(expectedCount));
        }

        [TestCase("public static void Run() { }", 0)]
        [TestCase("public static void Run() { }\n\npublic static void Stop() { }", 0)]
        [TestCase("public static void Run() { }\npublic static void Stop() { }", 1)]
        public static void GivenAdjacentMembers_WhenCheckingSeparation_ThenExactlyOneBlankLineIsRequired(
            string members,
            int expectedCount)
        {
            string[] violations = CheckSource(
                "namespace McpOAuthServer { public static class Registration { " + members + " } }")
                .Where(violation => violation.Contains("LAYOUT-MEMBER-BLANK", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(expectedCount));
        }

        private static IEnumerable<string> CheckSource(string source)
        {
            string path = Path.Combine(ArchitectureTestSources.Root, "McpOAuthServer", "Registration.cs");
            SyntaxTree tree = CSharpSyntaxTree.ParseText(source, path: path);

            return LayoutConventionRules.Check(tree);
        }
    }
}
