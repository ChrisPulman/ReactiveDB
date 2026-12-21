// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Reserializes inert SQLite defaults into lossless typed destination literals.</summary>
internal static class SqliteImportDefault
{
    /// <summary>Builds a safe default clause when the source value fits the destination type exactly.</summary>
    /// <param name="column">Source column metadata.</param>
    /// <param name="type">Destination scalar declaration.</param>
    /// <returns>A default clause, or an empty string for absent or unsupported defaults.</returns>
    internal static string Clause(SqliteColumnInfo column, string type)
    {
        if (column.DefaultSql is null)
        {
            return string.Empty;
        }

        object? value;
        try
        {
            value = SqliteDdlDefault.Read(column.DefaultSql, column.Affinity);
        }
        catch (NotSupportedException)
        {
            return string.Empty;
        }

        var literal = value is null ? "NULL" : Literal(value, type);
        return literal is null ? string.Empty : $" DEFAULT {literal}";
    }

    /// <summary>Serializes only values whose destination conversion preserves their exact value.</summary>
    /// <param name="value">Evaluated physical value.</param>
    /// <param name="type">Destination scalar declaration.</param>
    /// <returns>Safe literal text, or null when unsupported.</returns>
    private static string? Literal(object value, string type) => type switch
    {
        "BIGINT" when value is long integer => integer.ToString(CultureInfo.InvariantCulture),
        "DOUBLE" => Real(value),
        "VARCHAR" when value is string text => Quote(text),
        "BLOB" when value is byte[] bytes => Quote(new Blob(bytes).ToString()),
        _ => null
    };

    /// <summary>Serializes real values through a round-trip string accepted by the destination converter.</summary>
    /// <param name="value">Physical numeric value.</param>
    /// <returns>Quoted round-trip text, or null for a lossy conversion.</returns>
    private static string? Real(object value)
    {
        if (value is long integer)
        {
            return (Int128)(double)integer == integer ? Quote(((double)integer).ToString("R", CultureInfo.InvariantCulture)) : null;
        }

        return value is double real && double.IsFinite(real) ? Quote(real.ToString("R", CultureInfo.InvariantCulture)) : null;
    }

    /// <summary>Escapes a string using SQL doubled quote syntax.</summary>
    /// <param name="text">Literal value.</param>
    /// <returns>One quoted SQL literal.</returns>
    private static string Quote(string text) => $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";
}
