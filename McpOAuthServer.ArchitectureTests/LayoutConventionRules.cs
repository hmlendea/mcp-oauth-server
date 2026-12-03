using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpOAuthServer.ArchitectureTests
{
    internal static class LayoutConventionRules
    {
        private static int conditionLimit => 72;

        private static int signatureLimit => 96;

        internal static IEnumerable<string> Check(SyntaxTree tree)
        {
            SyntaxNode root = tree.GetRoot();
            IEnumerable<string> lines = [.. ConventionHelper.GetLines(tree)];

            return CheckConditionSplitting(tree, root, lines)
                .Concat(CheckSignatureWrapping(tree, root, lines))
                .Concat(CheckArrowPlacement(tree, root, lines))
                .Concat(CheckElseLayout(tree, root, lines))
                .Concat(CheckDocumentationAttributes(tree, root, lines))
                .Concat(CheckBlockPadding(tree, root, lines))
                .Concat(CheckControlFlowSeparation(tree, root))
                .Concat(CheckMemberSeparation(tree, root));
        }

        private static IEnumerable<string> CheckBlockPadding(
            SyntaxTree tree,
            SyntaxNode root,
            IEnumerable<string> sourceLines)
        {
            string[] lines = [.. sourceLines];

            foreach (BlockSyntax block in root.DescendantNodes().OfType<BlockSyntax>())
            {
                if (block.Statements.Count == 0)
                {
                    continue;
                }

                int firstLine = tree.GetLineSpan(block.Statements[0].GetFirstToken().Span).StartLinePosition.Line;

                if (firstLine > 0 && ConventionHelper.IsBlankLine(lines, firstLine - 1))
                {
                    yield return ConventionHelper.Describe(
                        block.Statements[0],
                        "LAYOUT-BLOCK-PADDING",
                        "No blank line is allowed directly after an opening brace.");
                }

                int lastLine = tree.GetLineSpan(block.Statements[^1].GetLastToken().Span).EndLinePosition.Line;

                if (ConventionHelper.IsBlankLine(lines, lastLine + 1))
                {
                    yield return ConventionHelper.Describe(
                        block.Statements[^1],
                        "LAYOUT-BLOCK-PADDING",
                        "No blank line is allowed directly before a closing brace.");
                }
            }
        }

        private static IEnumerable<string> CheckControlFlowSeparation(
            SyntaxTree tree,
            SyntaxNode root)
        {
            foreach (BlockSyntax block in root.DescendantNodes().OfType<BlockSyntax>())
            {
                foreach (string violation in CheckStatementList(tree, block.Statements))
                {
                    yield return violation;
                }
            }
        }

        private static IEnumerable<string> CheckStatementList(
            SyntaxTree tree,
            IEnumerable<StatementSyntax> sourceStatements)
        {
            StatementSyntax[] statements = [.. sourceStatements];

            for (int index = 0; index + 1 < statements.Length; index++)
            {
                StatementSyntax current = statements[index];
                StatementSyntax next = statements[index + 1];
                bool currentFlow = ConventionHelper.IsControlFlowStatement(current);
                bool nextFlow = ConventionHelper.IsControlFlowStatement(next);
                bool nextTerminal = ConventionHelper.IsTerminalStatement(next);

                if (currentFlow == nextFlow && !nextTerminal)
                {
                    continue;
                }

                int expected = 1;

                if (currentFlow == nextFlow)
                {
                    expected = 0;
                }

                int gap = CountBlankLines(tree, current.GetLastToken(), next.GetFirstToken());

                if (gap != expected)
                {
                    yield return ConventionHelper.Describe(
                        next,
                        "LAYOUT-CONTROL-FLOW-BLANK",
                        $"Separate control-flow statements from adjacent statements by exactly {expected} blank line(s); found {gap}.");
                }
            }
        }

        private static IEnumerable<string> CheckMemberSeparation(
            SyntaxTree tree,
            SyntaxNode root)
        {
            foreach (TypeDeclarationSyntax type in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                MemberDeclarationSyntax[] members = [.. type.Members];

                for (int index = 0; index + 1 < members.Length; index++)
                {
                    int gap = CountBlankLines(tree, members[index].GetLastToken(), members[index + 1].GetFirstToken());

                    if (gap != 1 && !ConventionHelper.IsMultilineCommentBetween(members[index], members[index + 1]))
                    {
                        yield return ConventionHelper.Describe(
                            members[index + 1],
                            "LAYOUT-MEMBER-BLANK",
                            $"Separate adjacent members by exactly one blank line; found {gap}.");
                    }
                }
            }
        }

        private static int CountBlankLines(
            SyntaxTree tree,
            SyntaxToken after,
            SyntaxToken before)
        {
            string[] lines = [.. ConventionHelper.GetLines(tree)];
            int afterLine = tree.GetLineSpan(after.Span).EndLinePosition.Line;
            int beforeLine = tree.GetLineSpan(before.Span).StartLinePosition.Line;
            int count = 0;

            for (int line = afterLine + 1; line < beforeLine; line++)
            {
                if (ConventionHelper.IsBlankLine(lines, line))
                {
                    count += 1;
                }
            }

            return count;
        }

        private static IEnumerable<string> CheckConditionSplitting(
            SyntaxTree tree,
            SyntaxNode root,
            IEnumerable<string> sourceLines)
        {
            string[] lines = [.. sourceLines];

            foreach (IfStatementSyntax conditional in root.DescendantNodes().OfType<IfStatementSyntax>())
            {
                FileLinePositionSpan span = tree.GetLineSpan(conditional.Condition.Span);

                if (span.StartLinePosition.Line != span.EndLinePosition.Line)
                {
                    continue;
                }

                if (lines[span.StartLinePosition.Line].Length > conditionLimit &&
                    (conditional.Condition.ToString().Contains("&&", StringComparison.Ordinal) ||
                     conditional.Condition.ToString().Contains("||", StringComparison.Ordinal)))
                {
                    yield return ConventionHelper.Describe(
                        conditional,
                        "LAYOUT-CONDITION-72",
                        $"Conditions exceeding {conditionLimit} characters must place one clause per line.");
                }
            }
        }

        private static IEnumerable<string> CheckSignatureWrapping(
            SyntaxTree tree,
            SyntaxNode root,
            IEnumerable<string> sourceLines)
        {
            string[] lines = [.. sourceLines];

            foreach (ArgumentListSyntax arguments in root.DescendantNodes().OfType<ArgumentListSyntax>())
            {
                if (arguments.Arguments.Count < 2)
                {
                    continue;
                }

                FileLinePositionSpan span = tree.GetLineSpan(arguments.Span);
                int startLine = span.StartLinePosition.Line;

                if (span.StartLinePosition.Line == span.EndLinePosition.Line &&
                    lines[startLine].Length > signatureLimit)
                {
                    yield return ConventionHelper.Describe(
                        arguments,
                        "LAYOUT-ARGUMENTS-96",
                        $"Argument lists exceeding {signatureLimit} characters must place one argument per line.");
                }

                if (span.StartLinePosition.Line != span.EndLinePosition.Line &&
                    arguments.Arguments.Any(argument =>
                        tree.GetLineSpan(argument.Span).StartLinePosition.Line == startLine))
                {
                    yield return ConventionHelper.Describe(
                        arguments,
                        "LAYOUT-MIXED-ITEMS",
                        "Do not mix inline and continued arguments.");
                }
            }
        }

        private static IEnumerable<string> CheckArrowPlacement(
            SyntaxTree tree,
            SyntaxNode root,
            IEnumerable<string> sourceLines)
        {
            string[] lines = [.. sourceLines];

            foreach (ArrowExpressionClauseSyntax arrow in root.DescendantNodes().OfType<ArrowExpressionClauseSyntax>())
            {
                SyntaxToken token = arrow.ArrowToken;
                int line = tree.GetLineSpan(token.Span).EndLinePosition.Line;
                string remainder = lines[line][(token.Span.End - tree.GetText().Lines[line].Start)..].Trim();

                if (remainder.Length == 0)
                {
                    yield return ConventionHelper.Describe(
                        arrow,
                        "LAYOUT-ARROW",
                        "A line must never end with the => operator.");
                }
            }
        }

        private static IEnumerable<string> CheckElseLayout(
            SyntaxTree tree,
            SyntaxNode root,
            IEnumerable<string> sourceLines)
        {
            string[] lines = [.. sourceLines];

            foreach (ElseClauseSyntax alternative in root.DescendantNodes().OfType<ElseClauseSyntax>())
            {
                if (alternative.Statement is not IfStatementSyntax)
                {
                    continue;
                }

                int line = tree.GetLineSpan(alternative.ElseKeyword.Span).StartLinePosition.Line;

                if (!lines[line].Trim().StartsWith("else if", StringComparison.Ordinal))
                {
                    yield return ConventionHelper.Describe(
                        alternative,
                        "LAYOUT-ELSE-IF",
                        "Keep 'else if' on a single line.");
                }
            }
        }

        private static IEnumerable<string> CheckDocumentationAttributes(
            SyntaxTree tree,
            SyntaxNode root,
            IEnumerable<string> sourceLines)
        {
            string[] lines = [.. sourceLines];

            foreach (SyntaxTrivia trivia in root.DescendantTrivia(descendIntoTrivia: true))
            {
                if (!trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia))
                {
                    continue;
                }

                string text = trivia.ToString();

                if (text.Contains(" = \"", StringComparison.Ordinal) || text.Contains("\" name =", StringComparison.Ordinal) ||
                    text.Contains("cref = ", StringComparison.Ordinal))
                {
                    int line = tree.GetLineSpan(trivia.Span).StartLinePosition.Line;
                    yield return ConventionHelper.Describe(
                        tree,
                        line + 1,
                        "LAYOUT-XML-ATTRIBUTE",
                        "XML documentation attributes must not contain spaces around '='.");
                }
            }
        }
    }
}
