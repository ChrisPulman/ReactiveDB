// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Frozen;
using Row = System.Collections.Generic.Dictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Finds the results a WHERE clause can still have when only the partition values of a file are known.</summary>
/// <param name="sql">Statement text.</param>
/// <param name="tokens">Statement tokens followed by the end marker.</param>
/// <param name="columns">Partition columns under every name that the statement can use for them.</param>
internal sealed class SqlPartitionPredicate(string sql, List<SqlToken> tokens, Dictionary<string, Func<Row, object?>> columns)
{
    /// <summary>Bound on nested groups and negations.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Tokens in a qualified name or a decimal number.</summary>
    private const int PairLength = 3;

    /// <summary>Distance from NULL to IS in IS NOT NULL.</summary>
    private const int NullTestLength = 2;

    /// <summary>Operators that give the same result for the same operands in every session.</summary>
    private static readonly SearchValues<char> Symbols = SearchValues.Create("=<>!+-*/%|:");

    /// <summary>Predicate words that never read a column. NULL is only safe after IS or NOT, because a column can have that name.</summary>
    private static readonly FrozenSet<string> Keywords = FrozenSet.ToFrozenSet(
        ["AND", "OR", "NOT", "IN", "IS", "BETWEEN", "LIKE", "ILIKE", "GLOB", "ESCAPE", "DISTINCT", "FROM", "AS", "CAST"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Cast targets that do not depend on the session.</summary>
    private static readonly FrozenSet<string> Types = FrozenSet.ToFrozenSet(
        [
            "BOOLEAN", "TINYINT", "SMALLINT", "INTEGER", "INT", "BIGINT", "HUGEINT", "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT",
            "REAL", "FLOAT", "DOUBLE", "DECIMAL", "NUMERIC", "VARCHAR", "TEXT", "DATE", "TIMESTAMP",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Results that a condition can have for some row of a file. No flag means that it is always null.</summary>
    [Flags]
    internal enum Truth
    {
        /// <summary>The condition is null for every row.</summary>
        None = 0,

        /// <summary>The condition can be true.</summary>
        True = 1 << 0,

        /// <summary>The condition can be false.</summary>
        False = 1 << 1,

        /// <summary>The partition values do not decide the condition.</summary>
        Unknown = True | False,
    }

    /// <summary>Gets the nesting change of a token, including lists and structs.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="token">Token.</param>
    /// <returns>One for an opening bracket, minus one for a closing one, otherwise zero.</returns>
    internal static int Nesting(string sql, in SqlToken token) => token is { Kind: SqlTokenKind.Other, Length: 1 }
        ? sql[token.Start] switch
        {
            '[' or '{' => 1,
            ']' or '}' => -1,
            _ => 0,
        }
        : SqlTokens.Depth(token.Kind);

    /// <summary>Binds a condition once for all files.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the condition.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Possible results for the partition values of one file.</returns>
    internal Func<Row, Truth> Bind(int start, int end, int depth = 0)
    {
        if (start == end || depth == MaximumDepth)
        {
            return static _ => Truth.Unknown;
        }

        if (IsDecidable(start, end) && Evaluate(start, end) is { } decided)
        {
            return decided;
        }

        if (Split(start, end, "OR") is { } alternatives)
        {
            return Combine(alternatives, Truth.True, depth);
        }

        if (Split(start, end, "AND") is { } conditions)
        {
            return Combine(conditions, Truth.False, depth);
        }

        if (Is(start, "NOT"))
        {
            var operand = Bind(start + 1, end, depth + 1);
            return row => Negate(operand(row));
        }

        return tokens[start].Kind == SqlTokenKind.Open && SqlTokens.Matching(tokens, start) == end - 1
            ? Bind(start + 1, end - 1, depth + 1)
            : static _ => Truth.Unknown;
    }

    /// <summary>Recognizes digits, including a missing decimal part.</summary>
    /// <param name="text">Token text.</param>
    /// <returns>Whether the text starts with a digit.</returns>
    private static bool IsNumber(string text) => text is [>= '0' and <= '9', ..];

    /// <summary>Exchanges the true and false results.</summary>
    /// <param name="value">Possible results.</param>
    /// <returns>Possible results of the negated condition.</returns>
    private static Truth Negate(Truth value) => value is Truth.True or Truth.False ? value ^ Truth.Unknown : value;

    /// <summary>Combines operands. One operand with the dominant result decides, and every operand must allow the other result.</summary>
    /// <param name="parts">Token ranges of the operands.</param>
    /// <param name="dominant">True for OR, false for AND.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Possible results of the combination.</returns>
    private Func<Row, Truth> Combine(List<(int Start, int End)> parts, Truth dominant, int depth)
    {
        var operands = new Func<Row, Truth>[parts.Count];
        for (var index = 0; index < operands.Length; index++)
        {
            operands[index] = Bind(parts[index].Start, parts[index].End, depth + 1);
        }

        return row =>
        {
            var any = Truth.None;
            var all = Truth.Unknown;
            foreach (var operand in operands)
            {
                var value = operand(row);
                any |= value;
                all &= value;
            }

            return (any & dominant) | (all & ~dominant);
        };
    }

    /// <summary>Separates operands at the outer level.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the condition.</param>
    /// <param name="word">Separating keyword.</param>
    /// <returns>Operand ranges, or null when the word does not separate anything or a CASE hides the structure.</returns>
    private List<(int Start, int End)>? Split(int start, int end, string word)
    {
        List<(int Start, int End)>? parts = null;
        var depth = 0;
        var ranges = 0;
        var first = start;
        for (var index = start; index < end; index++)
        {
            depth += Nesting(sql, tokens[index]);
            if (depth != 0)
            {
                continue;
            }

            if (Is(index, "CASE"))
            {
                return null;
            }

            if (Is(index, "BETWEEN"))
            {
                ranges++;
            }
            else if (ranges != 0 && Is(index, "AND"))
            {
                ranges--;
            }
            else if (Is(index, word))
            {
                (parts ??= []).Add((first, index));
                first = index + 1;
            }
        }

        parts?.Add((first, end));
        return parts;
    }

    /// <summary>Checks that a condition only reads partition columns and constants.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the condition.</param>
    /// <returns>Whether the condition has one result for a complete file.</returns>
    private bool IsDecidable(int start, int end)
    {
        for (var index = start; index < end;)
        {
            var length = Accept(index);
            if (length == 0)
            {
                return false;
            }

            index += length;
        }

        return true;
    }

    /// <summary>Accepts one operand, operator or keyword.</summary>
    /// <param name="index">Token position.</param>
    /// <returns>Accepted token count, or zero.</returns>
    private int Accept(int index)
    {
        var token = tokens[index];
        var accepted = token.Kind switch
        {
            SqlTokenKind.Text or SqlTokenKind.Open or SqlTokenKind.Close or SqlTokenKind.Comma => true,
            SqlTokenKind.Other => Symbols.Contains(sql[token.Start]),
            SqlTokenKind.Quoted => IsColumn(SqlIdentifier.Decode(Text(index)), index + 1),
            _ => false,
        };
        if (accepted)
        {
            return 1;
        }

        return token.Kind == SqlTokenKind.Word ? AcceptWord(index) : 0;
    }

    /// <summary>Accepts a number, a partition column or a known keyword.</summary>
    /// <param name="index">Token position.</param>
    /// <returns>Accepted token count, or zero.</returns>
    private int AcceptWord(int index)
    {
        var text = Text(index);
        if (tokens[index + 1].Kind == SqlTokenKind.Dot)
        {
            var second = index + PairLength - 1;
            var name = Text(second);
            var pair = IsNumber(text) ? IsNumber(name) : IsColumn($"{text}.{name}", second + 1);
            return pair ? PairLength : 0;
        }

        return IsNumber(text) || IsColumn(text, index + 1) || Keywords.Contains(text) || IsType(text, index) || IsNullTest(text, index) ? 1 : 0;
    }

    /// <summary>Recognizes a partition column that is not a function name or the start of a longer path.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="next">Following token.</param>
    /// <returns>Whether the name reads a partition value.</returns>
    private bool IsColumn(string name, int next) => columns.ContainsKey(name) && tokens[next].Kind is not (SqlTokenKind.Open or SqlTokenKind.Dot);

    /// <summary>Recognizes the target of a cast or the type of a literal.</summary>
    /// <param name="text">Type name.</param>
    /// <param name="index">Token position.</param>
    /// <returns>Whether the word names a supported type.</returns>
    private bool IsType(string text, int index) =>
        Types.Contains(text) && (Is(index - 1, "AS") || sql[tokens[index - 1].Start] == ':' || tokens[index + 1].Kind == SqlTokenKind.Text);

    /// <summary>Recognizes the end of IS NULL and IS NOT NULL.</summary>
    /// <param name="text">Keyword.</param>
    /// <param name="index">Token position.</param>
    /// <returns>Whether the word belongs to a null test.</returns>
    private bool IsNullTest(string text, int index) =>
        text.Equals("NULL", StringComparison.OrdinalIgnoreCase) && (Is(index - 1, "IS") || (Is(index - 1, "NOT") && Is(index - NullTestLength, "IS")));

    /// <summary>Binds a decidable condition with the comparison rules of the query.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the condition.</param>
    /// <returns>Exact result for a file, or null when the condition does not bind.</returns>
    private Func<Row, Truth>? Evaluate(int start, int end)
    {
        Func<Row, bool?> test;
        try
        {
            var last = tokens[end - 1];
            test = new SqlPredicate<Row>(sql[tokens[start].Start..(last.Start + last.Length)], columns, SqlComparison.Values).Bind();
        }
        catch (Exception)
        {
            // The query reports the error when it binds the same text.
            return null;
        }

        return row =>
        {
            try
            {
                return test(row) switch
                {
                    true => Truth.True,
                    false => Truth.False,
                    null => Truth.None,
                };
            }
            catch (Exception)
            {
                // The scan must reach the rows that raise this error.
                return Truth.Unknown;
            }
        };
    }

    /// <summary>Compares a word token with a keyword.</summary>
    /// <param name="index">Token position.</param>
    /// <param name="word">Expected keyword.</param>
    /// <returns>Whether the token is the keyword.</returns>
    private bool Is(int index, string word)
    {
        var token = tokens[index];
        return token.Kind == SqlTokenKind.Word && sql.AsSpan(token.Start, token.Length).Equals(word, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the text of a token.</summary>
    /// <param name="index">Token position.</param>
    /// <returns>Token text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Text(int index) => SqlTokens.Text(sql, tokens[index]);
}
