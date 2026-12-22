// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Exposes a bound application scan to the ordinary relational pipeline.</summary>
/// <param name="function">Captured table registration.</param>
/// <param name="arguments">Validated literal arguments.</param>
internal sealed class SqlApplicationTableSource(ApplicationTableFunction function, object?[] arguments) : ISqlSource
{
    /// <inheritdoc/>
    public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken)
    {
        var scan = SqlApplicationPushdown.Plan(statement, function, arguments);
        var selectors = new Dictionary<string, Func<object?[], object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in function.Columns)
        {
            var position = selectors.Count;
            var declaration = Type.GetTypeCode(column.Type) switch
            {
                TypeCode.Int32 => "INTEGER",
                TypeCode.Int64 => "BIGINT",
                TypeCode.Boolean => "BOOLEAN",
                TypeCode.Decimal => "DECIMAL",
                TypeCode.Double => "DOUBLE",
                _ => "VARCHAR",
            };
            selectors.Add(column.Name, SqlDeclaredReader<object?[]>.Bind(row => row[position], declaration));
        }

        return SqlExtensions.Bind(SqlApplicationRows.Read(function, scan, cancellationToken), statement, selectors, cancellationToken);
    }
}
