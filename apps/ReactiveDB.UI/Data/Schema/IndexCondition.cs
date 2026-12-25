// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A condition of an index that several engines understand: one column that is missing, present, or a whole number.</summary>
/// <param name="Column">Column name.</param>
/// <param name="IsMissing">Whether the index holds the rows without a value.</param>
/// <param name="Number">Number that the column has to have, or null.</param>
internal sealed record IndexCondition(string Column, bool IsMissing, long? Number)
{
    /// <summary>Position of the comparison after the column.</summary>
    private const int Operator = 1;

    /// <summary>Position of the first word after the comparison.</summary>
    private const int Operand = 2;

    /// <summary>Words of <c>column IS NULL</c>, and the least that a condition has.</summary>
    private const int MissingLength = 3;

    /// <summary>Words of <c>column IS NOT NULL</c>.</summary>
    private const int PresentLength = 4;

    /// <summary>Words and signs of <c>column = '-1'::integer</c>, the way in which PostgreSQL writes a negative number.</summary>
    private const int TypedLength = 6;

    /// <summary>Reads a condition in the spelling of any engine.</summary>
    /// <param name="filter">Condition, or null.</param>
    /// <returns>The condition, or null when it is another one or none.</returns>
    internal static IndexCondition? Parse(string? filter)
    {
        var tokens = StoredToken.Read(filter ?? string.Empty);
        _ = tokens.RemoveAll(static token => token.IsSymbol(StoredToken.Open) || token.IsSymbol(StoredToken.Close));
        if (tokens.Count < MissingLength || !tokens[0].IsName)
        {
            return null;
        }

        return tokens[Operator].IsSymbol("=") ? ReadNumber(tokens) : ReadMissing(tokens);
    }

    /// <summary>Writes the condition.</summary>
    /// <param name="column">SQL name of the column.</param>
    /// <returns>The condition without WHERE.</returns>
    internal string Write(string column)
    {
        if (Number is { } number)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{column} = {number}");
        }

        return IsMissing ? $"{column} IS NULL" : $"{column} IS NOT NULL";
    }

    /// <summary>Reads a comparison with NULL.</summary>
    /// <param name="tokens">Words and signs without parentheses.</param>
    /// <returns>The condition, or null when it is another one.</returns>
    private static IndexCondition? ReadMissing(List<StoredToken> tokens)
    {
        var isComparison = tokens[Operator].Is("IS") && tokens[^1].Is("NULL");
        return tokens.Count switch
        {
            MissingLength when isComparison => new(tokens[0].Text, true, null),
            PresentLength when isComparison && tokens[Operand].Is("NOT") => new(tokens[0].Text, false, null),
            _ => null,
        };
    }

    /// <summary>Reads a comparison with a whole number.</summary>
    /// <param name="tokens">Words and signs without parentheses.</param>
    /// <returns>The condition, or null when something else follows the equals sign.</returns>
    private static IndexCondition? ReadNumber(List<StoredToken> tokens)
    {
        var operand = tokens[Operand];
        var text = (tokens.Count, operand.Kind) switch
        {
            (TypedLength, StoredTokenKind.Literal) when IsWhole(tokens[^1]) => operand.Text.Trim('\''),
            (MissingLength, not StoredTokenKind.Literal) => operand.Text,
            (PresentLength, StoredTokenKind.Symbol) => operand.Text + tokens[^1].Text,
            _ => string.Empty,
        };
        return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? new(tokens[0].Text, false, number) : null;
    }

    /// <summary>Reports whether a word names a type of whole numbers.</summary>
    /// <param name="token">Word.</param>
    /// <returns>Whether PostgreSQL writes it after a whole number.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsWhole(StoredToken token) => token.Is("INTEGER") || token.Is("BIGINT") || token.Is("SMALLINT");
}
