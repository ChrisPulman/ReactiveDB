// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Matches whole SQL strings without compiling regular expressions or allocating substrings.</summary>
internal static class SqlLike
{
    /// <summary>Escape character of a pattern whose literal parts were transformed.</summary>
    private const char CollatedEscape = '!';

    /// <summary>Matches a whole string with case-sensitive wildcard syntax.</summary>
    /// <param name="input">Input value.</param>
    /// <param name="pattern">Wildcard pattern.</param>
    /// <returns>Match result, or unknown for null operands.</returns>
    internal static bool? Glob(object? input, object? pattern) =>
        input is null || pattern is null ? null : SqlGlob.Match(SqlMath.Text(input)!, SqlMath.Text(pattern)!);

    /// <summary>Binds scalar LIKE functions with a custom escape.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>The bound operation, or null for another function.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        const string notIlike = "NOT_ILIKE_ESCAPE";
        if (name is not ("LIKE_ESCAPE" or "NOT_LIKE_ESCAPE" or "ILIKE_ESCAPE" or notIlike))
        {
            return null;
        }

        if (args.Count != 3)
        {
            throw new FormatException($"{name} requires three arguments.");
        }

        var insensitive = name is "ILIKE_ESCAPE" or notIlike;
        var negate = name is "NOT_LIKE_ESCAPE" or notIlike;
        var transform = SqlCollatedCall.Transform(name, SqlCollatedReader<T>.Resolve(args[0], args[1]));
        var escape = SqlCollatedCall.Reject("An escape character", args[2]);
        return row => SqlComparison.Box(Match(args[0](row), args[1](row), escape(row), insensitive, transform) ^ negate);
    }

    /// <summary>Applies SQL null semantics and validates an optional single-character escape.</summary>
    /// <param name="input">Value to match.</param>
    /// <param name="pattern">Pattern containing percent and underscore wildcards.</param>
    /// <param name="escape">One literal escape character or the empty string.</param>
    /// <param name="insensitive">Use invariant Unicode case folding.</param>
    /// <param name="transform">Collation transform of the input and the literal parts of the pattern, or null.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Match result, or unknown when an operand is null.</returns>
    /// <exception cref="FormatException">Multiple escape characters.</exception>
    internal static bool? Match(object? input, object? pattern, object? escape, bool insensitive, Func<string, string>? transform = null, CancellationToken token = default)
    {
        if (input is null || pattern is null || escape is null)
        {
            return null;
        }

        var marker = SqlMath.Text(escape)!;
        var code = -1;
        if (marker.Length != 0)
        {
            var rune = Rune.GetRuneAt(marker, 0);
            if (marker.Length != rune.Utf16SequenceLength)
            {
                throw new FormatException("ESCAPE requires a single character.");
            }

            code = rune.Value;
        }

        var text = SqlMath.Text(input)!;
        var expression = SqlMath.Text(pattern)!;
        return transform is null
            ? Matches(text, expression, code, insensitive, token)
            : Matches(transform(text), Transform(expression, code, transform), CollatedEscape, insensitive, token);
    }

    /// <summary>Transforms the literal parts of a pattern and keeps its wildcards.</summary>
    /// <param name="pattern">SQL pattern.</param>
    /// <param name="escape">Escape code point or minus one.</param>
    /// <param name="transform">Collation transform.</param>
    /// <returns>Pattern whose escape character is <see cref="CollatedEscape"/>.</returns>
    private static string Transform(string pattern, int escape, Func<string, string> transform)
    {
        var result = new StringBuilder();
        var literal = new StringBuilder();
        var position = 0;
        while (position < pattern.Length)
        {
            var rune = Next(pattern, ref position, escape, out var wildcard);
            if (wildcard)
            {
                Flush();
                _ = result.Append(rune);
            }
            else
            {
                _ = literal.Append(rune);
            }
        }

        Flush();
        return result.ToString();

        void Flush()
        {
            foreach (var character in transform(literal.ToString()))
            {
                if (character is '%' or '_' or CollatedEscape)
                {
                    _ = result.Append(CollatedEscape);
                }

                _ = result.Append(character);
            }

            _ = literal.Clear();
        }
    }

    /// <summary>Expands only the most recent percent wildcard on mismatches.</summary>
    /// <param name="text">Input string.</param>
    /// <param name="pattern">SQL pattern.</param>
    /// <param name="escape">Escape code point or minus one.</param>
    /// <param name="insensitive">Whether to ignore case.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Whether the complete string is matched.</returns>
    private static bool Matches(string text, string pattern, int escape, bool insensitive, CancellationToken token)
    {
        var index = 0;
        var position = 0;
        var retry = -1;
        var consumed = 0;
        while (position < pattern.Length || index < text.Length)
        {
            token.ThrowIfCancellationRequested();
            if (position < pattern.Length)
            {
                var expected = Next(pattern, ref position, escape, out var wildcard);
                if (wildcard && expected.Value == '%')
                {
                    retry = position;
                    consumed = index;
                    continue;
                }

                if (Consume(text, ref index, expected, wildcard, insensitive))
                {
                    continue;
                }
            }

            if (retry < 0 || index == text.Length)
            {
                return false;
            }

            consumed += Rune.GetRuneAt(text, consumed).Utf16SequenceLength;
            index = consumed;
            position = retry;
        }

        return true;
    }

    /// <summary>Decodes one pattern symbol, consuming an escaped character as a literal.</summary>
    /// <param name="pattern">Pattern text.</param>
    /// <param name="position">Next UTF-16 offset.</param>
    /// <param name="escape">Escape code point or minus one.</param>
    /// <param name="wildcard">Whether this token represents a wildcard.</param>
    /// <returns>Decoded symbol.</returns>
    /// <exception cref="FormatException">Trailing escape without a literal.</exception>
    private static Rune Next(string pattern, ref int position, int escape, out bool wildcard)
    {
        var rune = Rune.GetRuneAt(pattern, position);
        position += rune.Utf16SequenceLength;
        if (rune.Value != escape)
        {
            wildcard = rune.Value is '%' or '_';
            return rune;
        }

        if (position == pattern.Length)
        {
            throw new FormatException("Expected a literal following the escape character.");
        }

        wildcard = false;
        rune = Rune.GetRuneAt(pattern, position);
        position += rune.Utf16SequenceLength;
        return rune;
    }

    /// <summary>Consumes one matching Unicode scalar.</summary>
    /// <param name="text">Input string.</param>
    /// <param name="index">Input offset.</param>
    /// <param name="expected">Pattern scalar.</param>
    /// <param name="wildcard">Whether to match any character.</param>
    /// <param name="insensitive">Whether to ignore case.</param>
    /// <returns>Whether one character matched.</returns>
    private static bool Consume(string text, ref int index, Rune expected, bool wildcard, bool insensitive)
    {
        if (index == text.Length)
        {
            return false;
        }

        var actual = Rune.GetRuneAt(text, index);
        if (!wildcard && !Same(expected, actual, insensitive))
        {
            return false;
        }

        index += actual.Utf16SequenceLength;
        return true;
    }

    /// <summary>Compares two scalar values.</summary>
    /// <param name="left">Expected value.</param>
    /// <param name="right">Input value.</param>
    /// <param name="insensitive">Whether to fold case.</param>
    /// <returns>Whether the values match.</returns>
    private static bool Same(Rune left, Rune right, bool insensitive) =>
        left == right || (insensitive && Rune.ToUpperInvariant(left) == Rune.ToUpperInvariant(right));
}
