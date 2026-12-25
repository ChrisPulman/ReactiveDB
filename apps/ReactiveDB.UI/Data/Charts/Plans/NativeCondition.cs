// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Finds the columns through which ReactiveDB can look up the rows of a condition.</summary>
internal static class NativeCondition
{
    /// <summary>Number of tokens of a qualifier with its period.</summary>
    private const int QualifierLength = 2;

    /// <summary>Position of the first token after a column and its comparison.</summary>
    private const int ValueStart = 2;

    /// <summary>Symbols of a comparison.</summary>
    private static readonly string[] Comparisons = ["=", "<", ">", "!"];

    /// <summary>Symbols between and around fixed values.</summary>
    private static readonly string[] Punctuation = [",", ".", "+", "-", "(", ")"];

    /// <summary>Words that stand for a fixed value.</summary>
    private static readonly string[] Constants = ["TRUE", "FALSE", "NULL"];

    /// <summary>Finds the columns of a useful index.</summary>
    /// <param name="condition">Condition as SQL.</param>
    /// <param name="table">Table.</param>
    /// <returns>The columns, an empty list when no part looks for single values, or null when one part keeps the engine from using any index.</returns>
    internal static List<string>? Find(string condition, TableModel table)
    {
        var tokens = PlanTables.Read(condition);
        List<string> equal = [];
        List<string> listed = [];
        var start = 0;
        for (var index = 0; index <= tokens.Count; index++)
        {
            if (index < tokens.Count && !(tokens[index].Depth == 0 && tokens[index].Is("AND")))
            {
                continue;
            }

            if (!Add(tokens[start..index], table, equal, listed))
            {
                return null;
            }

            start = index + 1;
        }

        // An index with several columns answers only equal values, and a list needs an index of its own.
        if (equal.Count != 0)
        {
            return equal;
        }

        return listed.Count > 1 ? listed[..1] : listed;
    }

    /// <summary>Examines one part of the condition.</summary>
    /// <param name="part">Tokens between two AND.</param>
    /// <param name="table">Table.</param>
    /// <param name="equal">Receives a column that is compared with one value.</param>
    /// <param name="listed">Receives a column that is compared with a list.</param>
    /// <returns>Whether the engine understands the part.</returns>
    private static bool Add(List<PlanToken> part, TableModel table, List<string> equal, List<string> listed)
    {
        part = part.Count > QualifierLength && part[1].Is(".") ? part[QualifierLength..] : part;
        if (part.Count <= ValueStart || part[0].Kind is not SqlTokenKind.Word || table.Column(part[0].Text) is not { } column)
        {
            return false;
        }

        return part[1].Is("IS") ? part[^1].Is("NULL") : Compare(part, column, equal, listed);
    }

    /// <summary>Examines a comparison.</summary>
    /// <param name="part">Column, comparison and values.</param>
    /// <param name="column">Column.</param>
    /// <param name="equal">Receives a column that is compared with one value.</param>
    /// <param name="listed">Receives a column that is compared with a list.</param>
    /// <returns>Whether the engine understands the comparison.</returns>
    private static bool Compare(List<PlanToken> part, ColumnModel column, List<string> equal, List<string> listed)
    {
        var values = part.FindIndex(1, static token => !Array.Exists(Comparisons, token.Is));
        var isList = part[1].Is("IN");
        if (isList == (values > 1) || !AreValues(part[Math.Max(values, ValueStart)..], new ProfileColumn(column.Name, column.Type).Family))
        {
            return false;
        }

        if (isList)
        {
            AddOnce(listed, column.Name);
        }
        else if (part[1].Is("="))
        {
            AddOnce(equal, column.Name);
        }

        return true;
    }

    /// <summary>Adds a column that is not in the list.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="name">Column.</param>
    private static void AddOnce(List<string> columns, string name)
    {
        if (columns.Contains(name))
        {
            return;
        }

        columns.Add(name);
    }

    /// <summary>Determines whether tokens are fixed values that a column holds exactly.</summary>
    /// <param name="tokens">Tokens after the comparison.</param>
    /// <param name="family">Family of the column type.</param>
    /// <returns><see langword="false"/> for calculations, other columns, dates and binary fractions.</returns>
    private static bool AreValues(List<PlanToken> tokens, TypeFamily family) => tokens.Count != 0 && tokens.TrueForAll(token => token switch
    {
        { Kind: SqlTokenKind.Text } => family is TypeFamily.Text,
        { Kind: SqlTokenKind.Symbol } => Array.Exists(Punctuation, token.Is),
        { Kind: SqlTokenKind.Word } when char.IsAsciiDigit(token.Text[0]) => family is TypeFamily.Integer or TypeFamily.Decimal,
        { Kind: SqlTokenKind.Word } => Array.Exists(Constants, token.Is) && (family is TypeFamily.Boolean || token.Is("NULL")),
        _ => false,
    });
}
