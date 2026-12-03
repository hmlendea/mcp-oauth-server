using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class ConventionHelper
    {
        internal static string Describe(SyntaxNode node, string ruleId, string reason)
            => $"{node.SyntaxTree.FilePath}:{GetLine(node)}: [{ruleId}] {reason}";

        internal static string Describe(SyntaxTree tree, int line, string ruleId, string reason)
            => $"{tree.FilePath}:{line}: [{ruleId}] {reason}";

        internal static int GetLine(SyntaxNode node)
            => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

        internal static IEnumerable<string> GetLines(SyntaxTree tree)
            => tree.GetText().Lines.Select(line => line.ToString());

        internal static bool IsBlankLine(IEnumerable<string> lines, int line)
            => line >= 0 && string.IsNullOrWhiteSpace(lines.ElementAt(line));

        internal static bool IsControlFlowStatement(StatementSyntax statement)
            => statement is IfStatementSyntax or ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax
                or DoStatementSyntax or SwitchStatementSyntax or TryStatementSyntax or UsingStatementSyntax
                or LockStatementSyntax or ContinueStatementSyntax or BreakStatementSyntax;

        internal static bool IsTerminalStatement(StatementSyntax statement)
            => statement is ReturnStatementSyntax or ThrowStatementSyntax;

        internal static bool IsMultilineCommentBetween(
            MemberDeclarationSyntax first,
            MemberDeclarationSyntax second)
            => first.GetTrailingTrivia().Concat(second.GetLeadingTrivia())
                .Any(trivia => trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
                    trivia.IsKind(SyntaxKind.SingleLineCommentTrivia));

        internal static bool HasAttribute(
            SyntaxNode node,
            string attributeName,
            CSharpCompilation compilation)
            => node.ChildNodes().OfType<AttributeListSyntax>().SelectMany(list => list.Attributes).Any(attribute =>
                compilation.GetSemanticModel(node.SyntaxTree).GetSymbolInfo(attribute).Symbol is IMethodSymbol constructor &&
                string.Equals(constructor.ContainingType.Name, attributeName, StringComparison.Ordinal));
    }
}