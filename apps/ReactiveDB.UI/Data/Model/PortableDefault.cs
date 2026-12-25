// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes the default of a column for another SQL dialect.</summary>
/// <param name="target">Dialect that needs the default.</param>
internal sealed class PortableDefault(ISqlDialect target)
{
    /// <summary>Function that takes the next number of a sequence.</summary>
    private const string NextValue = "nextval";

    /// <summary>Words of SQL Server that take the next number of a sequence.</summary>
    private const string NextNumber = "NEXT VALUE FOR";

    /// <summary>Clock functions of SQL Server.</summary>
    private static readonly string[] Clocks = ["getdate", "getutcdate", "sysdatetime", "sysutcdatetime", "sysdatetimeoffset"];

    /// <summary>Spellings of true.</summary>
    private static readonly string[] True = ["true", "t", "1", "b'1'"];

    /// <summary>Spellings of false.</summary>
    private static readonly string[] False = ["false", "f", "0", "b'0'"];

    /// <summary>Reports whether a default takes the next number of a sequence.</summary>
    /// <param name="value">Default, or null.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsNumbered(string? value) =>
        value?.TrimStart() is { } text && (text.StartsWith(NextValue, StringComparison.OrdinalIgnoreCase) || text.StartsWith(NextNumber, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reports whether the source numbers a column. A column that refers to another table needs a chosen value even when it could be numbered.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <returns>Whether a new row can leave the column out.</returns>
    internal static bool IsAutomatic(TableModel table, ColumnModel column)
    {
        foreach (var key in table.ForeignKeys)
        {
            if (NameList.Contains(key.Columns, column.Name))
            {
                return false;
            }
        }

        return column.IsIdentity || SequenceOf(column.Default) is not null;
    }

    /// <summary>Finds the sequence of a default.</summary>
    /// <param name="value">Default, or null.</param>
    /// <returns>Name of the sequence without its schema, or null.</returns>
    internal static string? SequenceOf(string? value)
    {
        if (!IsNumbered(value))
        {
            return null;
        }

        if (value!.TrimStart().StartsWith(NextNumber, StringComparison.OrdinalIgnoreCase))
        {
            return StoredToken.Read(value)[^1].Text;
        }

        var start = value.IndexOf('\'', StringComparison.Ordinal);
        var end = value.LastIndexOf('\'');
        return end <= start ? null : value[(start + 1)..end].Split('.')[^1].Trim('"');
    }

    /// <summary>Writes a default.</summary>
    /// <param name="value">Default of the source.</param>
    /// <param name="shape">Values of the column.</param>
    /// <param name="type">Type of the column in the target.</param>
    /// <returns>The default, or null when the target has none with the same meaning.</returns>
    internal string? Write(string value, TypeShape shape, string type)
    {
        var text = PortableSql.WithoutCasts(SqlExpression.Unwrap(value) ?? string.Empty);
        if (IsClock(text))
        {
            return Clock(shape.Family);
        }

        if (!SqlDefault.IsConstant(text) || text.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var content = Content(text);
        return shape.Family switch
        {
            TypeFamily.Boolean => Truth(content, type),
            TypeFamily.Integer or TypeFamily.Decimal or TypeFamily.Real => double.TryParse(content, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? content : null,
            TypeFamily.Binary => null,
            _ => target.Literal(content, type),
        };
    }

    /// <summary>Reports whether a default is the current time.</summary>
    /// <param name="text">Default.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsClock(string text) => SqlDefault.IsClock(text) || Array.Exists(Clocks, clock => text.StartsWith(clock, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads the value of a constant.</summary>
    /// <param name="text">Constant.</param>
    /// <returns>The text without quotes, or the constant itself.</returns>
    private static string Content(string text)
    {
        var plain = SqlDefault.WithoutNational(text);
        return plain is ['\'', .., '\''] ? plain[1..^1].Replace("''", "'", StringComparison.Ordinal) : text;
    }

    /// <summary>Compares a value with several spellings.</summary>
    /// <param name="value">Value.</param>
    /// <param name="spellings">Spellings.</param>
    /// <returns>Whether it is one of them.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Matches(string value, string[] spellings) => Array.Exists(spellings, spelling => spelling.Equals(value, StringComparison.OrdinalIgnoreCase));

    /// <summary>Writes true or false.</summary>
    /// <param name="content">Value in the source.</param>
    /// <param name="type">Type of the column in the target.</param>
    /// <returns>The default, or null when it is neither.</returns>
    private string? Truth(string content, string type)
    {
        if (Matches(content, True))
        {
            return target.Literal(true, type);
        }

        return Matches(content, False) ? target.Literal(false, type) : null;
    }

    /// <summary>Writes the current time.</summary>
    /// <param name="family">Kind of values.</param>
    /// <returns>The default, or null when the target has none.</returns>
    private string? Clock(TypeFamily family)
    {
        var isMySql = target == SqlDialects.MySql;
        return family switch
        {
            _ when target == SqlDialects.Native => null,
            TypeFamily.Timestamp or TypeFamily.Instant when isMySql => "CURRENT_TIMESTAMP(6)",
            TypeFamily.Timestamp or TypeFamily.Instant => "CURRENT_TIMESTAMP",
            TypeFamily.Date when isMySql => "(CURRENT_DATE)",
            TypeFamily.Date when target == SqlDialects.SqlServer => "CAST(CURRENT_TIMESTAMP AS date)",
            TypeFamily.Date => "CURRENT_DATE",
            _ => null,
        };
    }
}
