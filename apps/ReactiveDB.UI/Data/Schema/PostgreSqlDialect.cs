// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The SQL of PostgreSQL.</summary>
internal static class PostgreSqlDialect
{
    /// <summary>Creates the dialect.</summary>
    /// <returns>The dialect.</returns>
    internal static ISqlDialect Create()
    {
        var rows = new SelectSyntax(PostgreSqlTables.Names.Relation, PostgreSqlTables.Names.Name, PostgreSqlLiteral.Format, Text, SqlPaging.Limit)
        {
            Like = "ILIKE",
            Comparable = Comparable,
            Shown = static column => IsReadable(column) ? null : AsText(column),
            Address = static table => table.Item.Kind is CatalogKind.Table ? "ctid" : null,
            PageOrder = static table => SqlList.Map(table.RowKey, PostgreSqlTables.Names.Name),
        };
        var design = new RelationalDesign(
            PostgreSqlTables.Create,
            PostgreSqlTables.Alter,
            PostgreSqlObjects.CreateView,
            PostgreSqlObjects.AlterView,
            PostgreSqlObjects.Create,
            PostgreSqlObjects.Alter,
            PostgreSqlObjects.Drop) { Compare = PostgreSqlTables.Compare, Recovery = ["ROLLBACK"], Describe = PostgreSqlTables.Describe };
        const DialectFeatures features = DialectFeatures.Design
            | DialectFeatures.Schemas
            | DialectFeatures.ReferenceActions
            | DialectFeatures.Identity
            | DialectFeatures.IdentityChanges
            | DialectFeatures.ComputedColumns
            | DialectFeatures.ComputedTypes
            | DialectFeatures.NamedChecks
            | DialectFeatures.PartialIndexes
            | DialectFeatures.TransactionalDesign
            | DialectFeatures.QuotedNames
            | DialectFeatures.Sequences
            | DialectFeatures.ExpressionIndexes
            | DialectFeatures.Triggers
            | DialectFeatures.Routines
            | DialectFeatures.Comments;
        return new RelationalDialect(features, PostgreSqlTypes.Common, rows, design);
    }

    /// <summary>Converts a column to searchable text.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The text expression, or null for binary values.</returns>
    private static string? Text(ColumnModel column)
    {
        var name = PostgreSqlTables.Names.Name(column.Name);
        return PostgreSqlTypes.Shape(column.Type).Family switch
        {
            TypeFamily.Binary => null,
            TypeFamily.Text => name,
            _ => AsText(column),
        };
    }

    /// <summary>Converts a column to the text of the server.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The expression.</returns>
    private static string AsText(ColumnModel column) => $"CAST({PostgreSqlTables.Names.Name(column.Name)} AS text)";

    /// <summary>Reports whether the driver reads a column as the server writes it.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether it does.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsReadable(ColumnModel column) => PostgreSqlTypes.IsReadable(column.Storage ?? column.Type);

    /// <summary>Compares values without an equality of their own as text.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The expression and its type, or null when the column can be compared.</returns>
    private static (string Expression, string? Type)? Comparable(ColumnModel column)
    {
        if (!PostgreSqlTypes.IsComparable(column.Type))
        {
            return (AsText(column), PostgreSqlTypes.Text);
        }

        // A plain name in ORDER BY means the text in the result. The conversion to its own type means the stored value.
        return IsReadable(column) ? null : ($"CAST({PostgreSqlTables.Names.Name(column.Name)} AS {column.Type})", column.Type);
    }
}
