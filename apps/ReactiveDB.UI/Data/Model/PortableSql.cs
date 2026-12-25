// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes simple conditions and calculations of one SQL dialect for another one. Anything that can mean something else there is refused.</summary>
internal static class PortableSql
{
    /// <summary>Symbol that starts a conversion when it is doubled.</summary>
    private const string Colon = ":";

    /// <summary>Symbol between the digits of a number, and between names.</summary>
    private const string Point = ".";

    /// <summary>Tokens of a conversion before its type.</summary>
    private const int CastLength = 2;

    /// <summary>Words of conditions that every source knows.</summary>
    private static readonly FrozenSet<string> Words = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ["and", "or", "not", "in", "is", "null", "between", "like"]);

    /// <summary>Functions that every source knows.</summary>
    private static readonly FrozenSet<string> Functions = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ["upper", "lower", "coalesce", "abs", "nullif"]);

    /// <summary>Words that follow the first word of a type name.</summary>
    private static readonly FrozenSet<string> TypeWords = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ["varying", "precision", "with", "without", "time", "zone"]);

    /// <summary>Symbols that mean the same everywhere. A slash is missing because some sources divide whole numbers without decimals.</summary>
    private static readonly HashSet<string> Symbols = ["(", ")", ",", "=", "<", ">", "+", "-", "*", Point];

    /// <summary>Converts an expression.</summary>
    /// <param name="expression">Expression of the source.</param>
    /// <param name="column">Finds the name of a column in the target, or null for another word.</param>
    /// <param name="isNational">Whether the target loses letters of other languages unless a text is marked as national.</param>
    /// <returns>The expression, or null when it is not portable.</returns>
    internal static string? Convert(string expression, Func<string, string?> column, bool isNational = false)
    {
        var tokens = Simplify(StoredToken.Read(expression));
        var text = new StringBuilder();
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var isCall = index + 1 < tokens.Count && tokens[index + 1].IsSymbol(StoredToken.Open);
            if (Write(token, isCall, column) is not { } word)
            {
                return null;
            }

            if (index != 0 && NeedsSpace(tokens[index - 1], token))
            {
                _ = text.Append(' ');
            }

            if (isNational && token.Kind is StoredTokenKind.Literal && !System.Text.Ascii.IsValid(word))
            {
                _ = text.Append('N');
            }

            _ = text.Append(word);
        }

        return SqlExpression.Unwrap(text.ToString());
    }

    /// <summary>Removes conversions from a value.</summary>
    /// <param name="value">Default of PostgreSQL such as <c>'a'::text</c>.</param>
    /// <returns>The value alone.</returns>
    internal static string WithoutCasts(string value)
    {
        var tokens = Simplify(StoredToken.Read(value));
        return tokens is [var only] ? value[only.Start..only.End] : value;
    }

    /// <summary>Removes conversions, and writes a comparison with a list in the ordinary way.</summary>
    /// <param name="tokens">Tokens of the source.</param>
    /// <returns>Remaining tokens.</returns>
    private static List<StoredToken> Simplify(List<StoredToken> tokens)
    {
        var result = new List<StoredToken>(tokens.Count);
        var index = 0;
        while (index < tokens.Count)
        {
            if (tokens[index].IsSymbol(Colon) && index + 1 < tokens.Count && tokens[index + 1].IsSymbol(Colon))
            {
                index = AfterType(tokens, index + CastLength);
                continue;
            }

            result.Add(tokens[index]);
            index++;
        }

        return Lists(result);
    }

    /// <summary>Finds the end of a type name.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <param name="start">First word of the type.</param>
    /// <returns>Position after the type.</returns>
    private static int AfterType(List<StoredToken> tokens, int start)
    {
        var index = start + 1;
        while (index < tokens.Count && tokens[index].Kind is StoredTokenKind.Word && TypeWords.Contains(tokens[index].Text))
        {
            index++;
        }

        if (index < tokens.Count && tokens[index].IsSymbol(StoredToken.Open))
        {
            index = StoredToken.Closing(tokens, index) + 1;
        }

        // The brackets of an array type look like a quoted name without characters.
        while (index < tokens.Count && tokens[index] is { Kind: StoredTokenKind.Quoted, Text.Length: 0 })
        {
            index++;
        }

        return index;
    }

    /// <summary>Replaces <c>= ANY (ARRAY[...])</c>, the form in which PostgreSQL stores <c>IN (...)</c>.</summary>
    /// <param name="tokens">Tokens without conversions.</param>
    /// <returns>Tokens with ordinary lists.</returns>
    private static List<StoredToken> Lists(List<StoredToken> tokens)
    {
        var result = new List<StoredToken>(tokens.Count);
        for (var index = 0; index < tokens.Count; index++)
        {
            if (!tokens[index].IsSymbol("=") || index + CastLength >= tokens.Count || !tokens[index + 1].Is("ANY"))
            {
                result.Add(tokens[index]);
                continue;
            }

            var close = StoredToken.Closing(tokens, index + CastLength);
            var list = tokens.GetRange(index + CastLength, close - index - 1).FindLast(static token => token.Kind is StoredTokenKind.Quoted);
            result.Add(tokens[index] with { Kind = StoredTokenKind.Word, Text = "IN" });
            result.Add(tokens[close] with { Kind = StoredTokenKind.Symbol, Text = StoredToken.Open });
            result.AddRange(Simplify(StoredToken.Read(list.Text ?? string.Empty)));
            result.Add(tokens[close]);
            index = close;
        }

        return result;
    }

    /// <summary>Writes one token for the target.</summary>
    /// <param name="token">Token.</param>
    /// <param name="isCall">Whether a parenthesis follows.</param>
    /// <param name="column">Finds the name of a column.</param>
    /// <returns>The text, or null when it is not portable.</returns>
    private static string? Write(StoredToken token, bool isCall, Func<string, string?> column)
    {
        switch (token.Kind)
        {
            case StoredTokenKind.Literal:
            {
                return token.Text.Contains('\\', StringComparison.Ordinal) ? null : token.Text;
            }

            case StoredTokenKind.Symbol:
            {
                return Symbols.Contains(token.Text) ? token.Text : null;
            }

            case StoredTokenKind.Quoted:
            {
                return column(token.Text);
            }

            default:
            {
                var isKnown = char.IsAsciiDigit(token.Text[0]) || (isCall ? Functions : Words).Contains(token.Text) || (isCall && Words.Contains(token.Text));
                return isKnown ? token.Text : column(token.Text);
            }
        }
    }

    /// <summary>Reports whether two tokens need a space between them.</summary>
    /// <param name="before">First token.</param>
    /// <param name="after">Second token.</param>
    /// <returns>Whether to write a space.</returns>
    private static bool NeedsSpace(StoredToken before, StoredToken after)
    {
        if (before.IsSymbol(StoredToken.Open) || before.IsSymbol(Point) || after.IsSymbol(StoredToken.Close) || after.IsSymbol(",") || after.IsSymbol(Point))
        {
            return false;
        }

        // Parts of one operator such as >= stay together.
        var isOperator = before.Kind is StoredTokenKind.Symbol && after.Kind is StoredTokenKind.Symbol && before.End == after.Start && !before.IsSymbol(StoredToken.Close);
        return after.IsSymbol(StoredToken.Open) ? !Functions.Contains(before.Text) : !isOperator;
    }
}
