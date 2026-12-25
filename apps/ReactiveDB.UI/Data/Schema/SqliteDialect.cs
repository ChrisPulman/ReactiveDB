// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The SQL of SQLite.</summary>
internal static class SqliteDialect
{
    /// <summary>Digits that a double holds exactly.</summary>
    private const int DoubleDigits = 15;

    /// <summary>Date without a time.</summary>
    private const string DatePattern = "yyyy-MM-dd";

    /// <summary>Time of day.</summary>
    private const string TimePattern = "HH:mm:ss.FFFFFFF";

    /// <summary>Names of the hidden row number, of which a column can hide some.</summary>
    private static readonly string[] Addresses = ["rowid", "_rowid_", "oid"];

    /// <summary>Common types.</summary>
    private static readonly string[] Types =
    [
        "INTEGER", "TEXT", "REAL", "NUMERIC", "BLOB", "BOOLEAN", "DATE", "DATETIME", "TIME", "VARCHAR(255)", "DECIMAL(18,2)", "BIGINT", "DOUBLE", "JSON",
    ];

    /// <summary>Value syntax, which matches the way the provider stores values.</summary>
    private static readonly LiteralSyntax Values = new(
        static (text, _) => text.Contains('\0', StringComparison.Ordinal) ? $"CAST(X'{Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(text))}' AS TEXT)" : SqlName.Literal(text),
        static (value, _) => value ? "1" : "0",
        static (digits, _) => $"X'{digits}'",
        static (digits, _) => Exact(digits),
        static (number, _, _) => Real(number))
    {
        Date = static (value, _) => Quoted(value, DatePattern),
        Time = static (value, _) => Quoted(value, TimePattern),
        Timestamp = static (value, _) => Quoted(value, $"{DatePattern} {TimePattern}"),
        Instant = static (value, _) => Quoted(value, $"{DatePattern} {TimePattern}zzz"),
        Duration = static (value, _) => Quoted(value, "c"),
        Identifier = static (value, _) => SqlName.Literal(value.ToString().ToUpperInvariant()),
    };

    /// <summary>Creates the dialect.</summary>
    /// <returns>The dialect.</returns>
    internal static ISqlDialect Create()
    {
        var rows = new SelectSyntax(
            SqliteTables.Names.Relation,
            SqliteTables.Names.Name,
            static (value, type) => SqlLiteral.Write(Values, value, type),
            Text,
            SqlPaging.LimitFirst("-1")) { Address = Address };
        var design = new RelationalDesign(
            SqliteTables.Create,
            SqliteTables.Alter,
            SqliteObjects.CreateView,
            SqliteObjects.AlterView,
            SqliteObjects.Create,
            SqliteObjects.Alter,
            SqliteObjects.Drop) { Compare = SqliteTables.Compare, Recovery = ["ROLLBACK", "PRAGMA legacy_alter_table = OFF", "PRAGMA foreign_keys = ON"] };
        const DialectFeatures features = DialectFeatures.Design
            | DialectFeatures.ReferenceActions
            | DialectFeatures.Identity
            | DialectFeatures.IdentityChanges
            | DialectFeatures.ComputedColumns
            | DialectFeatures.ComputedTypes
            | DialectFeatures.NamedChecks
            | DialectFeatures.PartialIndexes
            | DialectFeatures.TransactionalDesign
            | DialectFeatures.QuotedNames
            | DialectFeatures.ColumnOrder
            | DialectFeatures.ExpressionIndexes
            | DialectFeatures.Triggers;
        return new RelationalDialect(features, Types, rows, design);
    }

    /// <summary>Writes an exact number. SQLite would round one with more digits, so it stays text, which it compares like a number.</summary>
    /// <param name="digits">Number.</param>
    /// <returns>The SQL literal.</returns>
    private static string Exact(string digits)
    {
        var isExact = long.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _)
            || digits.AsSpan().TrimStart("-0.").Length <= DoubleDigits;
        return isExact ? digits : SqlName.Literal(digits);
    }

    /// <summary>Writes an approximate number. SQLite has infinities but stores a missing value for anything that is not a number.</summary>
    /// <param name="number">Number.</param>
    /// <returns>The SQL literal.</returns>
    private static string Real(double number) => number switch
    {
        double.NaN => "NULL",
        double.PositiveInfinity => "9e999",
        double.NegativeInfinity => "-9e999",
        _ => number.ToString("R", CultureInfo.InvariantCulture) is var digits && digits.AsSpan().ContainsAny('E', '.') ? digits : $"{digits}.0",
    };

    /// <summary>Formats and quotes a value.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Format.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Quoted(IFormattable value, string format) => SqlName.Literal(SqlLiteral.Text(value, format));

    /// <summary>Converts a column to searchable text.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The text expression, or null for binary values.</returns>
    private static string? Text(ColumnModel column)
    {
        var type = column.Type;
        if (type.Contains("BLOB", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = SqliteTables.Names.Name(column.Name);
        return type.Contains("TEXT", StringComparison.OrdinalIgnoreCase) || type.Contains("CHAR", StringComparison.OrdinalIgnoreCase) ? name : $"CAST({name} AS TEXT)";
    }

    /// <summary>Names the row number of a table without a key.</summary>
    /// <param name="table">Relation.</param>
    /// <returns>The expression, or null when the relation has none.</returns>
    private static string? Address(TableModel table)
    {
        var names = SqlList.Map(table.Columns, static column => column.Name);
        return table.Item.Kind is CatalogKind.Table ? Array.Find(Addresses, address => !SqlList.Contains(names, address, StringComparer.OrdinalIgnoreCase)) : null;
    }
}
