// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The SQL of SQL Server.</summary>
internal static class SqlServerDialect
{
    /// <summary>Style of dates with the year first.</summary>
    private const string DateStyle = "121";

    /// <summary>Style of money with every decimal.</summary>
    private const string MoneyStyle = "2";

    /// <summary>Creates the dialect.</summary>
    /// <returns>The dialect.</returns>
    internal static ISqlDialect Create()
    {
        var rows = new SelectSyntax(SqlServerTables.Names.Relation, SqlServerTables.Names.Name, SqlServerLiteral.Format, Text, SqlPaging.Fetch)
        {
            Counter = "COUNT_BIG(*)",
            Wildcards = "%_[!",
            Comparable = Comparable,
            IsOrderable = static column => SqlServerTypes.IsComparable(column.Type) && SqlServerTypes.Shape(column.Type).Family is not TypeFamily.Binary,
            PageOrder = static table => SqlList.Map(table.RowKey, SqlServerTables.Names.Name),
        };
        var design = new RelationalDesign(
            SqlServerTables.Create,
            SqlServerTables.Alter,
            SqlServerObjects.CreateView,
            SqlServerObjects.AlterView,
            SqlServerObjects.Create,
            SqlServerObjects.Alter,
            SqlServerObjects.Drop)
        {
            Compare = SqlServerTables.Compare,
            Script = new("SET XACT_ABORT ON;\nBEGIN TRANSACTION", "COMMIT"),
            Recovery = ["IF @@TRANCOUNT > 0 ROLLBACK"],
            Describe = SqlServerTables.Describe,
        };
        const DialectFeatures features = DialectFeatures.Design
            | DialectFeatures.Schemas
            | DialectFeatures.ReferenceActions
            | DialectFeatures.Identity
            | DialectFeatures.ComputedColumns
            | DialectFeatures.NamedChecks
            | DialectFeatures.PartialIndexes
            | DialectFeatures.TransactionalDesign
            | DialectFeatures.QuotedNames
            | DialectFeatures.Sequences
            | DialectFeatures.Triggers
            | DialectFeatures.Routines
            | DialectFeatures.Comments;
        return new RelationalDialect(features, SqlServerTypes.Common, rows, design);
    }

    /// <summary>Converts a column to searchable text that ignores case. Dates are written year first.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The text expression, or null for binary values.</returns>
    private static string? Text(ColumnModel column)
    {
        var shape = SqlServerTypes.Shape(column.Type);
        if (shape.Family is TypeFamily.Binary)
        {
            return null;
        }

        var name = SqlServerTables.Names.Name(column.Name);
        var text = SqlServerTypes.Standard(column.Type).Name switch
        {
            "bit" => $"CASE {name} WHEN 1 THEN N'true' WHEN 0 THEN N'false' END",

            // The spaces that fill a text of a fixed length are not a part of its value.
            "char" or "nchar" => $"RTRIM({Convert(name)})",
            "money" or "smallmoney" => Convert(name, MoneyStyle),
            "datetimeoffset" => $"REPLACE(REPLACE({Convert(name, DateStyle)}, N' +', N'+'), N' -', N'-')",
            SqlServerTypes.Any => Variant(name),
            "geography" => SqlServerShape.Text(name, true),
            "geometry" => SqlServerShape.Text(name, false),
            _ => shape.Family is TypeFamily.Timestamp ? Convert(name, DateStyle) : Convert(name),
        };
        return $"{text} COLLATE Latin1_General_100_CI_AS";
    }

    /// <summary>Converts a column that keeps the type of each value to the text that is shown.</summary>
    /// <param name="name">Quoted column.</param>
    /// <returns>The expression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Variant(string name) => $"""
        CASE CONVERT(nvarchar(128), SQL_VARIANT_PROPERTY({name}, 'BaseType'))
        WHEN N'bit' THEN CASE WHEN {name} = CAST(1 AS bit) THEN N'true' ELSE N'false' END
        WHEN N'money' THEN CONVERT({SqlServerTypes.Text}, CONVERT(money, {name}), {MoneyStyle})
        WHEN N'smallmoney' THEN CONVERT({SqlServerTypes.Text}, CONVERT(money, {name}), {MoneyStyle})
        WHEN N'varbinary' THEN CONVERT({SqlServerTypes.Text}, CONVERT(varbinary(8000), {name}), 1)
        WHEN N'binary' THEN CONVERT({SqlServerTypes.Text}, CONVERT(varbinary(8000), {name}), 1)
        WHEN N'date' THEN {Convert(name)}
        WHEN N'time' THEN {Convert(name)}
        ELSE CASE WHEN CONVERT(nvarchar(128), SQL_VARIANT_PROPERTY({name}, 'BaseType')) LIKE N'%date%' THEN {Convert(name, DateStyle)} ELSE {Convert(name)} END
        END
        """.ReplaceLineEndings(" ");

    /// <summary>Converts a column to text.</summary>
    /// <param name="name">Quoted column.</param>
    /// <param name="style">Style of the text, or null for the usual one.</param>
    /// <returns>The expression.</returns>
    private static string Convert(string name, string? style = null) => $"CONVERT({SqlServerTypes.Text}, {name}{(style is null ? string.Empty : $", {style}")})";

    /// <summary>Compares values without an equality of their own as text, and pictures as bytes.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The expression and its type, or null when the column can be compared.</returns>
    private static (string Expression, string? Type)? Comparable(ColumnModel column)
    {
        if (SqlServerTypes.IsComparable(column.Type))
        {
            return null;
        }

        var name = SqlServerTables.Names.Name(column.Name);
        return SqlServerTypes.Standard(column.Type).Name switch
        {
            "image" => ($"CONVERT(varbinary(max), {name})", "varbinary(max)"),
            "geography" => (SqlServerShape.Text(name, true), SqlServerTypes.Text),
            "geometry" => (SqlServerShape.Text(name, false), SqlServerTypes.Text),
            _ => (Convert(name), SqlServerTypes.Text),
        };
    }
}
