// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Tells simple defaults from expressions, which many sources accept only in parentheses.</summary>
internal static class SqlDefault
{
    /// <summary>Words that stand for a fixed value.</summary>
    private static readonly string[] Constants = ["NULL", "TRUE", "FALSE"];

    /// <summary>Words that stand for the current date or time.</summary>
    private static readonly string[] Clock = ["CURRENT_TIMESTAMP", "CURRENT_DATE", "CURRENT_TIME", "NOW", "LOCALTIMESTAMP", "LOCALTIME"];

    /// <summary>Reports whether a default is one fixed value.</summary>
    /// <param name="value">Default.</param>
    /// <returns>Whether it is a number, text, binary literal or constant.</returns>
    internal static bool IsConstant(string value)
    {
        if (IsWord(value, Constants) || IsNumber(value))
        {
            return true;
        }

        var tokens = new SqlTokens(value);
        _ = tokens.MoveNext();

        // A letter before the quote marks binary or national text.
        if (tokens.Kind is SqlTokenKind.Word && tokens.Current.Length == 1)
        {
            _ = tokens.MoveNext();
        }

        return tokens.Kind is SqlTokenKind.Text && tokens.IsLast;
    }

    /// <summary>Removes the letter that marks a text as national in SQL Server, which other sources do not know.</summary>
    /// <param name="value">Default.</param>
    /// <returns>The plain text, or the same default.</returns>
    internal static string WithoutNational(string value) => value is ['N' or 'n', '\'', .., '\''] ? value[1..] : value;

    /// <summary>Reports whether a default is the current date or time.</summary>
    /// <param name="value">Default.</param>
    /// <returns>Whether it starts with a clock function.</returns>
    internal static bool IsClock(string value)
    {
        var tokens = new SqlTokens(value);
        return tokens.MoveNext() && IsWord(tokens.Current.ToString(), Clock);
    }

    /// <summary>Writes a default, with parentheses around an expression.</summary>
    /// <param name="value">Default.</param>
    /// <returns>The SQL value.</returns>
    internal static string Write(string value)
    {
        var text = value.Trim();
        return IsConstant(text) || IsClock(text) || IsEnclosed(text) ? text : $"({text})";
    }

    /// <summary>Reports whether one pair of parentheses encloses an expression.</summary>
    /// <param name="value">Expression.</param>
    /// <returns>Whether nothing follows the pair.</returns>
    internal static bool IsEnclosed(string value)
    {
        var tokens = new SqlTokens(value);
        if (!tokens.MoveNext() || !tokens.Is("("))
        {
            return false;
        }

        var isInside = true;
        while (isInside)
        {
            isInside = tokens.MoveNext() && !(tokens.Depth == 0 && tokens.Is(")"));
        }

        return tokens.IsLast;
    }

    /// <summary>Recognizes a plain number.</summary>
    /// <param name="value">Default.</param>
    /// <returns>Whether it has only a sign, digits, a decimal point and an exponent.</returns>
    private static bool IsNumber(string value)
    {
        var digits = value.AsSpan().TrimStart("+-");
        return !digits.IsEmpty && char.IsAsciiDigit(digits[0]) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }

    /// <summary>Compares a value with several words.</summary>
    /// <param name="value">Value.</param>
    /// <param name="words">Words.</param>
    /// <returns>Whether it is one of them.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsWord(string value, string[] words) => Array.Exists(words, word => word.Equals(value, StringComparison.OrdinalIgnoreCase));
}
