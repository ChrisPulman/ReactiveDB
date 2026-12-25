// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes the columns of SQLite tables.</summary>
internal static class SqliteColumns
{
    /// <summary>Type of a column that receives row numbers.</summary>
    private const string RowNumber = "INTEGER";

    /// <summary>Words that end a type.</summary>
    private static readonly HashSet<string> Attributes = new(
        ["CONSTRAINT", "PRIMARY", "NOT", "NULL", "UNIQUE", "CHECK", "DEFAULT", "COLLATE", "REFERENCES", "GENERATED", "AS"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Types of tables that check the type of every value.</summary>
    private static readonly HashSet<string> StrictTypes = new(["INT", RowNumber, "REAL", "TEXT", "BLOB", "ANY"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Writes a column definition.</summary>
    /// <param name="column">Column.</param>
    /// <param name="stored">Attributes of the stored columns.</param>
    /// <param name="names">Quotes names.</param>
    /// <param name="identity">Primary key that numbers the rows, or null when this column does not.</param>
    /// <returns>The clause.</returns>
    internal static string Write(ColumnModel column, SqlDefinition stored, SqlNames names, KeyModel? identity)
    {
        var text = new StringBuilder(names.Name(column.Name));
        var original = column.Original ?? column.Name;
        if (Type(column, stored) is { Length: > 0 } type)
        {
            _ = text.Append(' ').Append(type);
        }

        if (identity is not null)
        {
            _ = text.Append(identity.Name is { Length: > 0 } name ? $" CONSTRAINT {names.Name(name)}" : string.Empty).Append(" PRIMARY KEY");
            _ = text.Append(stored.Has(original, "PRIMARY") && !stored.Has(original, "AUTOINCREMENT") ? string.Empty : " AUTOINCREMENT");
        }

        if (stored.After(original, "COLLATE") is { Length: > 0 } collation)
        {
            _ = text.Append(" COLLATE ").Append(collation);
        }

        return text.Append(column.Required ? " NOT NULL" : string.Empty).Append(Value(column, stored.Has(original, "STORED"))).ToString();
    }

    /// <summary>Finds the primary key of the column that numbers the rows.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The key, or null when no column does.</returns>
    /// <exception cref="ArgumentException">The numbered column is not a whole number that alone is the primary key.</exception>
    internal static KeyModel? Identity(TableModel table)
    {
        KeyModel? result = null;
        foreach (var column in table.Columns)
        {
            if (!column.IsIdentity)
            {
                continue;
            }

            foreach (var key in table.Keys)
            {
                result = key.IsPrimary && key.Columns.Count == 1 && SqliteTables.Rules.Names.Equals(key.Columns[0], column.Name) ? key : result;
            }

            Require.That(
                result is not null && column.Type.Trim().Equals(RowNumber, StringComparison.OrdinalIgnoreCase),
                $"SQLite numbers rows only in a primary key of the type {RowNumber}. Make {column.Name} the only column of the primary key.");
        }

        return result;
    }

    /// <summary>Compares two declared types.</summary>
    /// <param name="left">First type.</param>
    /// <param name="right">Second type.</param>
    /// <returns>Whether they differ only in spelling.</returns>
    internal static bool Same(string left, string right) =>
        TypeText.Parse(left, System.Collections.Frozen.FrozenDictionary<string, string>.Empty) == TypeText.Parse(right, System.Collections.Frozen.FrozenDictionary<string, string>.Empty);

    /// <summary>Writes how a column gets its value.</summary>
    /// <param name="column">Column.</param>
    /// <param name="isStored">Whether a computed value is stored with the row.</param>
    /// <returns>The clause, or an empty string.</returns>
    private static string Value(ColumnModel column, bool isStored)
    {
        if (!string.IsNullOrWhiteSpace(column.Computed))
        {
            return $" GENERATED ALWAYS AS ({column.Computed.Trim()}) {(isStored ? "STORED" : "VIRTUAL")}";
        }

        return string.IsNullOrWhiteSpace(column.Default) ? string.Empty : $" DEFAULT {SqlDefault.Write(column.Default)}";
    }

    /// <summary>Checks a declared type. SQLite accepts almost any words, so mistakes would go unnoticed.</summary>
    /// <param name="column">Column.</param>
    /// <param name="stored">Attributes and options of the stored table.</param>
    /// <returns>The type, or an empty string.</returns>
    /// <exception cref="ArgumentException">The text is not a type.</exception>
    private static string Type(ColumnModel column, SqlDefinition stored)
    {
        var type = column.Type.Trim();
        var tokens = new SqlTokens(type);
        var isValid = true;
        while (tokens.MoveNext())
        {
            isValid &= tokens.Kind is SqlTokenKind.Word ? !Attributes.Contains(tokens.Name) : tokens.Kind is SqlTokenKind.Name || tokens.Depth == 1 || tokens.Is("(") || tokens.Is(")");
        }

        Require.That(isValid && tokens.Depth == 0, $"{type} is not a type. Enter a type such as TEXT, INTEGER or VARCHAR(20) for {column.Name}.");
        Require.That(!stored.HasOption("STRICT") || StrictTypes.Contains(type), $"This table checks its types. Choose INTEGER, REAL, TEXT, BLOB or ANY for {column.Name}.");
        return type;
    }
}
