// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Checks types, defaults and conditions that were typed before they become part of a statement.</summary>
internal static class TypedSql
{
    /// <summary>Words that are values of their own in the default of a text.</summary>
    private static readonly FrozenSet<string> Values = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        [
            "NULL", "TRUE", "FALSE", "CURRENT_CATALOG", "CURRENT_DATE", "CURRENT_ROLE", "CURRENT_SCHEMA", "CURRENT_TIME", "CURRENT_TIMESTAMP", "CURRENT_USER",
            "LOCALTIME", "LOCALTIMESTAMP", "SESSION_USER", "SYSTEM_USER", "USER",
        ]);

    /// <summary>Checks everything that is new in a table.</summary>
    /// <param name="stored">Stored table, or null for a new one.</param>
    /// <param name="requested">Table to store.</param>
    /// <exception cref="ArgumentException">A part would end its statement or swallow what follows.</exception>
    internal static void Check(TableModel? stored, TableModel requested)
    {
        foreach (var column in requested.Columns)
        {
            CheckColumn(column.Original is { } original ? stored?.Column(original) : null, column);
        }

        foreach (var check in Added(stored?.Checks, requested.Checks))
        {
            Require.That(IsWhole(check.Expression), Problem("condition", check.Expression));
        }

        foreach (var index in Added(stored?.Indexes, requested.Indexes))
        {
            CheckIndex(requested, index);
        }
    }

    /// <summary>Selects the parts that are not stored yet.</summary>
    /// <typeparam name="T">Kind of part.</typeparam>
    /// <param name="stored">Stored parts, or null for a new table.</param>
    /// <param name="requested">Parts to store.</param>
    /// <returns>The new and changed parts.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static List<T> Added<T>(IReadOnlyList<T>? stored, IReadOnlyList<T> requested) => DesignEdits.Without(requested, part => SqlList.Contains(stored ?? [], part));

    /// <summary>Checks the texts of an index.</summary>
    /// <param name="table">Its table.</param>
    /// <param name="index">Index.</param>
    private static void CheckIndex(TableModel table, IndexModel index)
    {
        foreach (var part in index.Parts)
        {
            var expression = IndexPart.Parse(part).Expression;
            Require.That(table.Column(expression) is not null || IsWhole(expression), Problem($"expression of {index.Name}", part));
        }

        Require.That(IsWhole(index.Filter), Problem($"condition of {index.Name}", index.Filter));
    }

    /// <summary>Checks the texts of one column.</summary>
    /// <param name="stored">Stored column, or null.</param>
    /// <param name="column">Column.</param>
    private static void CheckColumn(ColumnModel? stored, ColumnModel column)
    {
        if ((column.Type, column.IsIdentity) != (stored?.Type, stored?.IsIdentity))
        {
            CheckType(column);
        }

        Require.That(column.Computed == stored?.Computed || IsWhole(column.Computed), Problem($"formula of {column.Name}", column.Computed));
        if (column.Default is { } value && value != stored?.Default)
        {
            CheckDefault(column, value);
        }
    }

    /// <summary>Checks a type.</summary>
    /// <param name="column">Column.</param>
    private static void CheckType(ColumnModel column)
    {
        Require.That(IsWhole(column.Type) && !HasSeveral(column.Type), Problem($"type of {column.Name}", column.Type));
        Require.That(
            !column.IsIdentity || DesignEdits.CanNumber(column.Type),
            $"{column.Name} cannot count its rows with the type {column.Type}. Choose a whole number type, or turn off the automatic numbers.");
    }

    /// <summary>Checks a default.</summary>
    /// <param name="column">Column.</param>
    /// <param name="value">Default.</param>
    private static void CheckDefault(ColumnModel column, string value)
    {
        Require.That(IsWhole(value), Problem($"default of {column.Name}", value));
        Require.That(
            TypeMeaning.Shape(column.Type).Family is not TypeFamily.Text || !IsBareText(value),
            $"The default of {column.Name} is a text, which needs single quotes: {SqlName.Literal(value.Trim())}.");
    }

    /// <summary>Writes what is wrong with a text.</summary>
    /// <param name="name">What the text is.</param>
    /// <param name="text">Text.</param>
    /// <returns>The sentence.</returns>
    private static string Problem(string name, string? text) =>
        $"Check the {name}: {text}. Close every bracket and quote, and leave out semicolons and comments at the end.";

    /// <summary>Reports whether a text stays inside the brackets around it.</summary>
    /// <param name="text">Text, or null.</param>
    /// <returns>Whether the brackets close after its last character.</returns>
    private static bool IsWhole(string? text)
    {
        // Some sources write a quote inside a text with a backslash. They check such a text on their own.
        if (string.IsNullOrEmpty(text) || text.Contains('\\'))
        {
            return true;
        }

        var tokens = new SqlTokens($"({text})");
        while (tokens.MoveNext() && !tokens.Is(";"))
        {
            if (tokens.Depth == 0 && tokens.Is(")"))
            {
                return tokens.IsLast;
            }
        }

        return false;
    }

    /// <summary>Reports whether a type has a comma outside brackets, which would start another column.</summary>
    /// <param name="type">Type.</param>
    /// <returns>Whether it has.</returns>
    private static bool HasSeveral(string type)
    {
        var tokens = new SqlTokens(type);
        while (tokens.MoveNext())
        {
            if (tokens.Depth == 0 && tokens.Is(","))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a default is a text without quotes.</summary>
    /// <param name="value">Default.</param>
    /// <returns>Whether it consists of words only, and is not a known value.</returns>
    private static bool IsBareText(string value)
    {
        var tokens = new SqlTokens(value);
        var words = 0;
        while (tokens.MoveNext())
        {
            if (tokens.Kind is not SqlTokenKind.Word || char.IsAsciiDigit(tokens.Current[0]))
            {
                return false;
            }

            words++;
        }

        return words > 1 || (words == 1 && !Values.Contains(value.Trim()));
    }
}
