// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The SQL of SQL Server.</summary>
internal static class SqlServerDialect
{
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
        var family = SqlServerTypes.Shape(column.Type).Family;
        var style = family is TypeFamily.Timestamp ? ", 121" : string.Empty;
        return family is TypeFamily.Binary
            ? null
            : $"CONVERT({SqlServerTypes.Text}, {SqlServerTables.Names.Name(column.Name)}{style}) COLLATE Latin1_General_100_CI_AS";
    }

    /// <summary>Compares values without an equality of their own as text.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The expression and its type, or null when the column can be compared.</returns>
    private static (string Expression, string? Type)? Comparable(ColumnModel column) => SqlServerTypes.IsComparable(column.Type)
        ? null
        : ($"CONVERT({SqlServerTypes.Text}, {SqlServerTables.Names.Name(column.Name)})", SqlServerTypes.Text);
}
