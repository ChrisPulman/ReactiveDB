// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The SQL of MySQL and MariaDB.</summary>
internal static class MySqlDialect
{
    /// <summary>Limit that returns every row.</summary>
    private const string AllRows = "18446744073709551615";

    /// <summary>Creates the dialect.</summary>
    /// <returns>The dialect.</returns>
    internal static ISqlDialect Create()
    {
        var rows = new SelectSyntax(MySqlTables.Names.Relation, MySqlTables.Names.Name, MySqlLiteral.Format, Text, SqlPaging.LimitFirst(AllRows))
        {
            Comparable = Comparable,
            IsOrderable = static column => !MySqlTypes.IsShape(column.Type),
            PageOrder = static table => SqlList.Map(table.RowKey, MySqlTables.Names.Name),
        };
        var design = new RelationalDesign(
            MySqlTables.Create,
            static (before, after) => new MySqlChange(before, after).Write(),
            MySqlObjects.CreateView,
            MySqlObjects.AlterView,
            MySqlObjects.Create,
            MySqlObjects.Alter,
            MySqlObjects.Drop) { Compare = static (before, after) => new(before, after, MySqlTables.Rules), Describe = MySqlTables.Describe };
        const DialectFeatures features = DialectFeatures.Design
            | DialectFeatures.Schemas
            | DialectFeatures.ReferenceActions
            | DialectFeatures.Identity
            | DialectFeatures.IdentityChanges
            | DialectFeatures.ComputedColumns
            | DialectFeatures.ComputedTypes
            | DialectFeatures.NamedChecks
            | DialectFeatures.QuotedNames
            | DialectFeatures.ColumnOrder
            | DialectFeatures.ExpressionIndexes
            | DialectFeatures.Triggers
            | DialectFeatures.Routines
            | DialectFeatures.Comments;
        return new RelationalDialect(features, MySqlTypes.Common, rows, design);
    }

    /// <summary>Converts a column to searchable text that ignores case.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The text expression, or null for binary values.</returns>
    private static string? Text(ColumnModel column) => MySqlTypes.IsShape(column.Type) || MySqlTypes.Shape(column.Type).Family is TypeFamily.Binary
        ? null
        : $"CONVERT({MySqlTables.Names.Name(column.Name)} USING utf8mb4) COLLATE utf8mb4_general_ci";

    /// <summary>Compares documents as text.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The expression and its type, or null when the column can be compared.</returns>
    private static (string Expression, string? Type)? Comparable(ColumnModel column) => MySqlTypes.Shape(column.Type).Family is TypeFamily.Json
        ? ($"CAST({MySqlTables.Names.Name(column.Name)} AS CHAR)", MySqlTypes.Text)
        : null;
}
