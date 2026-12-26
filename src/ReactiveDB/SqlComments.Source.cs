// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Scans original SQL before rewriting delimiters or removing digit separators.</summary>
internal static partial class SqlComments
{
    /// <summary>Maximum open groups in a statement.</summary>
    internal const int MaximumDepth = 256;

    /// <summary>Maximum non-trivia tokens per statement.</summary>
    internal const int MaximumTokens = 4_194_304;

    /// <summary>Maximum source width of a literal including delimiters.</summary>
    internal const int MaximumLiteral = 16_777_216;

    /// <summary>Maximum parameter occurrences per statement.</summary>
    internal const int MaximumParameters = 65_536;

    /// <summary>Applies lexical budgets and strips validated numeric separators, and makes select-list aliases explicit.</summary>
    /// <param name="sql">Original statement or batch.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Text suitable for existing parsers.</returns>
    internal static string Prepare(string sql, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (sql.Length <= MaximumDepth && !sql.Contains('_'))
        {
            return SqlSelectAliases.Normalize(sql, CancellationToken.None);
        }

        StringBuilder? result = null;
        var copied = 0;
        var count = 0;
        var depth = 0;
        var parameters = 0;
        var ordinal = 1;
        foreach (var (start, length, statement) in Source(sql))
        {
            token.ThrowIfCancellationRequested();
            if (ordinal != statement)
            {
                ordinal = statement;
                count = 0;
                depth = 0;
                parameters = 0;
            }

            count++;
            var text = sql.AsSpan(start, length);
            depth = Math.Max(0, depth + GroupChange(text[0]));
            if (IsParameter(text))
            {
                parameters++;
            }

            if (Exceeded(count, depth, parameters, text) is { } code)
            {
                throw SqlDiagnostic.Error(sql, start, length, SqlDiagnosticCategory.ResourceLimit, code, "SQL statement is too complex.", ordinal);
            }

            if (IsNumeric(text))
            {
                Strip(sql, start, length, ordinal, ref copied, ref result);
            }
        }

        return SqlSelectAliases.Normalize(result is null ? sql : result.Append(sql.AsSpan(copied)).ToString(), token);
    }

    /// <summary>Locates a binding or unexpected token in the original statement.</summary>
    /// <param name="sql">Original text.</param>
    /// <param name="ordinal">Statement number.</param>
    /// <param name="name">Ambiguous identifier, when known.</param>
    /// <param name="category">Failure category.</param>
    /// <returns>Original offset and width.</returns>
    internal static (int Start, int Length) Location(string sql, int ordinal, string? name, SqlDiagnosticCategory category)
    {
        (int Start, int Length) last = (sql.Length, 0);
        var first = sql.Length;
        ReadOnlySpan<char> previous = default;
        foreach (var (start, length, statement) in Source(sql))
        {
            if (statement != ordinal)
            {
                continue;
            }

            var text = sql.AsSpan(start, length);
            first = Math.Min(first, start);
            if (Matches(name, text, previous, category))
            {
                return (start, length);
            }

            last = (start, length);
            previous = text;
        }

        return category == SqlDiagnosticCategory.Syntax ? last : (first, last.Start + last.Length - first);
    }

    /// <summary>Enumerates nonempty statements without allocating individual token strings.</summary>
    /// <param name="sql">Original text.</param>
    /// <returns>Source spans and statement numbers.</returns>
    internal static IEnumerable<(int Start, int Length, int Statement)> Source(string sql)
    {
        var ordinal = 0;
        var first = true;
        for (var i = 0; i < sql.Length;)
        {
            if (char.IsWhiteSpace(sql[i]))
            {
                i++;
                continue;
            }

            var end = CommentEnd(sql, i);
            if (end >= 0)
            {
                i = end + 1;
                continue;
            }

            if (sql[i] == ';')
            {
                first = true;
                i++;
                continue;
            }

            if (first)
            {
                ordinal++;
                first = false;
            }

            var start = i;
            i = TokenEnd(sql, start);
            yield return (start, i - start, ordinal);
        }
    }

    /// <summary>Checks a statement budget at the current token.</summary>
    /// <param name="count">Tokens.</param>
    /// <param name="depth">Open groups.</param>
    /// <param name="parameters">Parameter occurrences.</param>
    /// <param name="text">Token.</param>
    /// <returns>Exceeded limit code, if any.</returns>
    private static string? Exceeded(int count, int depth, int parameters, ReadOnlySpan<char> text) => count switch
    {
        > MaximumTokens => "SQL_LIMIT_TOKENS",
        _ when depth > MaximumDepth => "SQL_LIMIT_NESTING",
        _ when parameters > MaximumParameters => "SQL_LIMIT_PARAMETERS",
        _ when text.Length > MaximumLiteral && (IsNumeric(text) || "'$".Contains(text[0]) || text[1] == '\'') => "SQL_LIMIT_LITERAL",
        _ => null,
    };

    /// <summary>Measures group depth outside literals.</summary>
    /// <param name="c">Token opener.</param>
    /// <returns>Depth change.</returns>
    private static int GroupChange(char c) => c switch
    {
        '(' or '[' or '{' => 1,
        ')' or ']' or '}' => -1,
        _ => 0,
    };

    /// <summary>Recognizes parameter tokens.</summary>
    /// <param name="text">Token.</param>
    /// <returns>Whether a parameter.</returns>
    private static bool IsParameter(ReadOnlySpan<char> text) => text[0] == '?' || (text[0] == '$' && text[^1] != '$');

    /// <summary>Recognizes numeric tokens.</summary>
    /// <param name="text">Token.</param>
    /// <returns>Whether numeric.</returns>
    private static bool IsNumeric(ReadOnlySpan<char> text) => char.IsAsciiDigit(text[0]) || (text[0] == '.' && text.Length > 1);

    /// <summary>Removes separators between digits only.</summary>
    /// <param name="sql">Source.</param>
    /// <param name="start">Offset.</param>
    /// <param name="length">Width.</param>
    /// <param name="ordinal">Statement number.</param>
    /// <param name="copied">Copied prefix.</param>
    /// <param name="result">Optional rewrite.</param>
    private static void Strip(string sql, int start, int length, int ordinal, ref int copied, ref StringBuilder? result)
    {
        for (var j = start; j < start + length; j++)
        {
            if (sql[j] != '_')
            {
                continue;
            }

            if (j + 1 == start + length || !char.IsAsciiDigit(sql[j - 1]) || !char.IsAsciiDigit(sql[j + 1]))
            {
                throw SqlDiagnostic.Error(sql, start, length, SqlDiagnosticCategory.Lexical, "SQL_LEX_NUMBER", "Digit separators must occur between digits.", ordinal);
            }

            result ??= new(sql.Length);
            _ = result.Append(sql, copied, j - copied);
            copied = j + 1;
        }
    }

    /// <summary>Matches the erroneous reference, skipping qualified and declared columns.</summary>
    /// <param name="name">Ambiguous identifier, when known.</param>
    /// <param name="text">Current token.</param>
    /// <param name="previous">Preceding token.</param>
    /// <param name="category">Failure category.</param>
    /// <returns>Whether this is the offending token.</returns>
    private static bool Matches(string? name, ReadOnlySpan<char> text, ReadOnlySpan<char> previous, SqlDiagnosticCategory category) =>
        name is null
            ? category == SqlDiagnosticCategory.Syntax && Unexpected(text, previous)
            : previous is not ("." or "(") && text.Trim('"').Equals(name.AsSpan().Trim('"'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Identifies an unexpected delimiter or missing expression.</summary>
    /// <param name="text">Current token.</param>
    /// <param name="previous">Preceding token.</param>
    /// <returns>Whether to stop at this token.</returns>
    private static bool Unexpected(ReadOnlySpan<char> text, ReadOnlySpan<char> previous) =>
        text is "@" or "!" || (previous is "," or "+" or "-" && (text is ")" or "," || text.Equals("FROM", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Reads one original token including extended string forms.</summary>
    /// <param name="sql">Original text.</param>
    /// <param name="start">Token start.</param>
    /// <returns>Exclusive end.</returns>
    private static int TokenEnd(string sql, int start)
    {
        var c = sql[start];
        var i = start + 1;
        if (c is '\'' or '"')
        {
            return Math.Min(sql.Length, Quoted(sql, start) + 1);
        }

        var width = Opening(sql, start, false);
        if (width > 0)
        {
            return ExtendedEnd(sql, start, width);
        }

        if (StartsNumber(sql, start))
        {
            return NumberEnd(sql, i);
        }

        if (Identifier(c))
        {
            while (i < sql.Length && Identifier(sql[i]))
            {
                i++;
            }
        }

        return i;
    }

    /// <summary>Measures an extended literal.</summary>
    /// <param name="sql">Source.</param>
    /// <param name="start">Start.</param>
    /// <param name="width">Delimiter width.</param>
    /// <returns>Exclusive end.</returns>
    private static int ExtendedEnd(string sql, int start, int width)
    {
        if (sql[start] != '$')
        {
            return Escaped(sql, start + width, new()) + 1;
        }

        var close = sql.AsSpan(start + width).IndexOf(sql.AsSpan(start, width), StringComparison.Ordinal);
        return close < 0 ? sql.Length : start + width + close + width;
    }

    /// <summary>Recognizes a decimal prefix.</summary>
    /// <param name="sql">Source.</param>
    /// <param name="i">Start.</param>
    /// <returns>Whether numeric.</returns>
    private static bool StartsNumber(string sql, int i) => char.IsAsciiDigit(sql[i]) || (sql[i] == '.' && i + 1 < sql.Length && char.IsAsciiDigit(sql[i + 1]));

    /// <summary>Consumes a decimal and optional signed exponent.</summary>
    /// <param name="sql">Source.</param>
    /// <param name="i">Next character.</param>
    /// <returns>Exclusive end.</returns>
    private static int NumberEnd(string sql, int i)
    {
        while (i < sql.Length && (char.IsAsciiDigit(sql[i]) || "_.eE".Contains(sql[i])
            || (sql[i] is '+' or '-' && sql[i - 1] is 'e' or 'E')))
        {
            i++;
        }

        return i;
    }
}
