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
    public sealed class InstructionConventionCoverageTests
    {
        [TestCase("var value = 42;", "explicit local type")]
        [TestCase("foreach (var item in values) { }", "explicit foreach element type")]
        [TestCase("int value = true ? 1 : 0;", "Conditional expressions")]
        [TestCase("(int, int) value = (1, 2);", "dedicated result type")]
        [TestCase("int? value = null; int result = value ?? 42;", "?? operator")]
        [TestCase("bool result = value == null;", "equality with null")]
        [TestCase("try { } catch (Exception exception) { throw exception; }", "bare throw")]
        [TestCase("if (true) return;", "control-flow body")]
        [TestCase("if (true) { } else return;", "else body")]
        [TestCase("string[] buffer = new string[0];", "collection expression")]
        public static void GivenAForbiddenStatement_WhenCheckingSource_ThenTheSpecificRuleReportsIt(
            string statement,
            string expectedReason)
        {
            string[] violations = CheckStatementSource(statement).ToArray();

            Assert.That(
                violations.Any(violation => violation.Contains(expectedReason, StringComparison.Ordinal)),
                Is.EqualTo(true),
                string.Join(Environment.NewLine, violations));
        }

        [TestCase("public static void Run(ref int value) { }", "ref parameters")]
        [TestCase("public static void Run(int value = 42) { }", "optional parameters")]
        [TestCase("public static void Run(int a, int b, int c, int d, int e, int f, int g, int h) { }", "at most seven")]
        [TestCase("public int Value { get; init; }", "init accessors")]
        [TestCase("private const int Value = 42;", "const")]
        public static void GivenAForbiddenMember_WhenCheckingSource_ThenTheSpecificRuleReportsIt(
            string member,
            string expectedReason)
        {
            string[] violations = CheckClassMemberSource(member).ToArray();

            Assert.That(
                violations.Any(violation => violation.Contains(expectedReason, StringComparison.Ordinal)),
                Is.EqualTo(true),
                string.Join(Environment.NewLine, violations));
        }

        [Test]
        public static void GivenTopLevelStatements_WhenCheckingSource_ThenTheStructuredProgramIsRequired()
        {
            string[] violations = CheckRawSource("System.Console.WriteLine();").ToArray();

            Assert.That(violations.Any(violation => violation.Contains("Top-level statements", StringComparison.Ordinal)), Is.EqualTo(true));
        }

        [Test]
        public static void GivenRegionDirectives_WhenCheckingSource_ThenTheyAreRejected()
        {
            string[] violations = CheckRawSource(
                "namespace McpOAuthServer\n{\npublic class Registration\n{\n#region Group\n#endregion\n}\n}")
                .Where(violation => violation.Contains("Region directives", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Is.Not.Empty);
        }

        [Test]
        public static void GivenANullableDirective_WhenCheckingSource_ThenProjectConfigurationIsRequired()
        {
            string[] violations = CheckRawSource("#nullable enable\nnamespace McpOAuthServer { public class Registration { } }")
                .Where(violation => violation.Contains("nullable references", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Is.Not.Empty);
        }

        [TestCase("public class Registration { string Value; }", "requires explicit accessibility")]
        [TestCase("public class Registration { public string value; }", "must begin with an uppercase")]
        [TestCase("public class Registration { private string _value; }", "without an underscore prefix")]
        [TestCase("public interface registration { }", "I-prefixed PascalCase")]
        [TestCase("public class Registration { public string Get() { return string.Empty; } }", "expression body")]
        [TestCase("public class Registration { public int[] Get() => []; }", "collection parameters and returns")]
        [TestCase("public class Registration { }", "must be sealed")]
        [TestCase("public partial class Registration { }", "Partial types")]
        public static void GivenADeclaration_WhenCheckingSource_ThenTheSpecificRuleReportsIt(
            string declaration,
            string expectedReason)
        {
            string[] violations = CheckRawDeclarationSource(declaration).ToArray();

            Assert.That(
                violations.Any(violation => violation.Contains(expectedReason, StringComparison.Ordinal)),
                Is.EqualTo(true),
                string.Join(Environment.NewLine, violations));
        }

        [TestCase("public class Registration { public string Get(List<string> values) => string.Empty; }")]
        [TestCase("public class Registration { public string Get(string[] values) => string.Empty; }")]
        public static void GivenAConcreteCollectionContract_WhenCheckingSource_ThenEnumerableIsRequired(
            string declaration)
        {
            string[] violations = CheckRawDeclarationSource(declaration).ToArray();

            Assert.That(violations.Any(violation => violation.Contains("IEnumerable<T>", StringComparison.Ordinal)), Is.EqualTo(true));
        }

        [Test]
        public static void GivenAValidCollectionContract_WhenCheckingSource_ThenNoCollectionViolationIsReported()
        {
            string[] violations = CheckRawDeclarationSource(
                "public class Registration { public IEnumerable<string> Get(IEnumerable<string> values) => values; }")
                .Where(violation => violation.Contains("collection", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Is.Empty);
        }

        [Test]
        public static void GivenAValidNullCoalescingAssignment_WhenCheckingSource_ThenItRemainsPermitted()
        {
            string[] violations = CheckStatementSource("value ??= string.Empty;")
                .Where(violation => violation.Contains("coalesce", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Is.Empty);
        }

        [Test]
        public static void GivenAValidInterfaceImplementation_WhenCheckingSource_ThenParameterNamesMatch()
        {
            string[] violations = CheckRawDeclarationSource(
                "public interface IRegistration { string Get(string value); } " +
                "public class Registration : IRegistration { public string Get(string value) => value; }")
                .Where(violation => violation.Contains("Parameter names", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Is.Empty);
        }

        [TestCase("DateTime.Parse(value)", "Date/time")]
        [TestCase("DateTimeOffset.UtcNow.ToString()", "Date/time")]
        public static void GivenDateTimeWithoutAFormatProvider_WhenCheckingInvocation_ThenItIsRejected(
            string expression,
            string expectedReason)
        {
            string[] violations = CheckRawDeclarationSource(
                "public class Registration { public static object Get(string value) => " + expression + "; }")
                .ToArray();

            Assert.That(violations.Any(violation => violation.Contains(expectedReason, StringComparison.Ordinal)), Is.EqualTo(true));
        }

        [Test]
        public static void GivenAnApiIdentifierProperty_WhenCheckingSerialisation_ThenTheJsonIdMappingIsRequired()
        {
            string[] violations = CheckSource(
                "using System.Text.Json.Serialization; namespace McpOAuthServer.Api.Requests { public sealed class GetResponse { " +
                "public string ClientIdentifier { get; set; } = string.Empty; } }",
                "McpOAuthServer/Api/Requests/GetResponse.cs")
                .Where(violation => violation.Contains("JsonPropertyName", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(1));
        }

        [TestCase("new JsonSerializerOptions()", "Cache serializer options")]
        [TestCase("new Regex(\"abc\")", "GeneratedRegex")]
        public static void GivenARepeatedAllocationPattern_WhenCheckingSpecialisedRules_ThenTheSpecificRuleReportsIt(
            string expression,
            string expectedReason)
        {
            string[] violations = CheckRawDeclarationSource(
                "using System.Text.Json; using System.Text.RegularExpressions; public class Registration { public object Get() => " + expression + "; }")
                .ToArray();

            Assert.That(violations.Any(violation => violation.Contains(expectedReason, StringComparison.Ordinal)), Is.EqualTo(true));
        }

        [Test]
        public static void GivenAnExceptionWithoutAnInnerConstructor_WhenCheckingExceptions_ThenThePairIsRequired()
        {
            string[] violations = CheckRawDeclarationSource(
                "using System; public sealed class InvalidError : Exception { " +
                "public InvalidError(string message) : base(message) { } }")
                .Where(violation => violation.Contains("innerException", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(1));
        }

        [Test]
        public static void GivenAnExceptionWithTheWrongName_WhenCheckingExceptions_ThenTheSuffixIsRequired()
        {
            string[] violations = CheckRawDeclarationSource(
                "using System; public sealed class InvalidError : Exception { " +
                "public InvalidError() : base() { } public InvalidError(Exception innerException) : base(string.Empty, innerException) { } }")
                .Where(violation => violation.Contains("end with Exception", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(1));
        }

        [Test]
        public static void GivenASecretLogKeyWithoutSensitiveMarking_WhenCheckingLoggingRules_ThenItIsRejected()
        {
            string[] violations = CheckSource(
                "using NuciLog.Core; namespace McpOAuthServer.Logging { public sealed class TokenKey : LogInfoKey { " +
                "private TokenKey(string name) : base(name) { } " +
                "public static LogInfoKey Token => new TokenKey(nameof(Token)); } }",
                "McpOAuthServer/Logging/TokenKey.cs")
                .Where(violation => violation.Contains("sensitive", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            Assert.That(violations, Has.Length.EqualTo(1));
        }

        [Test]
        public static void GivenAnUppercaseBuiltInType_WhenCheckingNamingRules_ThenTheAliasIsRequired()
        {
            string[] violations = CheckRawDeclarationSource(
                "public sealed class Registration { public String Value { get; set; } }")
                .Where(violation => violation.Contains("lowercase alias", StringComparison.Ordinal))
                .ToArray();

            Assert.That(violations, Is.Not.Empty);
        }

        [Test]
        public static void GivenAFileScopedNamespace_WhenCheckingNamespaceRules_ThenBlockNamespacesAreRequired()
        {
            string[] violations = CheckRawSource("namespace McpOAuthServer; public class Registration { }").ToArray();

            Assert.That(violations.Any(violation => violation.Contains("block namespace", StringComparison.Ordinal)), Is.EqualTo(true));
        }

        private static IEnumerable<string> CheckStatementSource(string statement)
            => CheckRawDeclarationSource(
                "public class Registration { public static void Run(string incoming) { " + statement + " } }");

        private static IEnumerable<string> CheckClassMemberSource(string member)
            => CheckRawDeclarationSource(
                "public class Registration { " + member + " }");

        private static IEnumerable<string> CheckRawDeclarationSource(string declaration)
            => CheckSource(
                "using System; using System.Collections.Generic;" + Environment.NewLine +
                "namespace McpOAuthServer { " + declaration + " }",
                "McpOAuthServer/Registration.cs");

        private static IEnumerable<string> CheckRawSource(string source)
            => CheckCore(source, "McpOAuthServer/Registration.cs", validateErrors: false);

        private static IEnumerable<string> CheckSource(string source, string relativePath)
            => CheckCore(source, relativePath, validateErrors: true);

        private static IEnumerable<string> CheckCore(
            string source,
            string relativePath,
            bool validateErrors)
        {
            string path = Path.Combine(ArchitectureTestSources.Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            SyntaxTree tree = CSharpSyntaxTree.ParseText(source, path: path);
            CSharpCompilation compilation = ArchitectureTestSources.Compilations["McpOAuthServer"]
                .RemoveAllSyntaxTrees()
                .AddSyntaxTrees(tree);
            Diagnostic[] errors = [.. compilation.GetDiagnostics()
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Id != "CS0103")];

            if (validateErrors)
            {
                Assert.That(errors, Is.Empty, string.Join(Environment.NewLine, errors.Select(error => error.ToString())));
            }

            SemanticModel model = compilation.GetSemanticModel(tree);
            return SourceConventionRules.Check(tree, model, "McpOAuthServer")
                .Concat(SpecialisedConventionRules.Check(tree, model));
        }
    }
}
