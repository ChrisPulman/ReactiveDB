// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Writes the query that reads a whole relation in the order of <see cref="KeyValue"/>. Text is ordered by its bytes instead of a language,
/// because servers with other languages, versions or settings order the same text differently.
/// </summary>
internal static class OrderedSql
{
    /// <summary>Binary order of SQL Server.</summary>
    private const string ServerOrder = " COLLATE Latin1_General_100_BIN2";

    /// <summary>Order of text by its bytes in UTF-8. The server keeps the order of UTF-16 when a conversion only changes the binary order of a column, so another UTF-8 order comes first.</summary>
    private const string Utf8Order = " COLLATE Latin1_General_100_CI_AS_SC_UTF8) COLLATE Latin1_General_100_BIN2_UTF8";

    /// <summary>Returns a row when SQL Server can order text by its bytes in UTF-8, which is the order of code points. Versions before 2019 cannot.</summary>
    private const string Utf8Query = "SELECT 1 WHERE COLLATIONPROPERTY('Latin1_General_100_BIN2_UTF8', 'CodePage') IS NOT NULL";

    /// <summary>Kinds of values that every server orders in the same way.</summary>
    private static readonly ValueKind[] _plainKinds =
    [
        ValueKind.Boolean,
        ValueKind.Integer,
        ValueKind.Number,
        ValueKind.Real,
        ValueKind.Binary,
        ValueKind.Date,
        ValueKind.Time,
        ValueKind.Timestamp,
        ValueKind.Instant,
    ];

    /// <summary>Writes the query for a source.</summary>
    /// <param name="table">Relation.</param>
    /// <param name="key">Columns that identify a row.</param>
    /// <param name="dialect">Writes names.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <param name="any">Reports whether a query on the source returns a row.</param>
    /// <param name="cancellationToken">Stops the question.</param>
    /// <returns>A query that returns the columns of the table.</returns>
    internal static async Task<string> WriteAsync(
        TableModel table,
        IReadOnlyList<ColumnModel> key,
        ISqlDialect dialect,
        ProviderDialect? provider,
        Func<string, CancellationToken, ValueTask<bool>> any,
        CancellationToken cancellationToken)
    {
        // An older SQL Server puts the characters behind the first 65,536 before a few of the others. The comparison notices that.
        var isUtf8 = ReferenceEquals(provider, ProviderDialect.SqlServer) && await any(Utf8Query, cancellationToken).ConfigureAwait(false);
        return Write(table, key, dialect, provider, isUtf8);
    }

    /// <summary>Writes the query.</summary>
    /// <param name="table">Relation.</param>
    /// <param name="key">Columns that identify a row.</param>
    /// <param name="dialect">Writes names.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <param name="isUtf8">Whether a SQL Server can order text by its bytes in UTF-8.</param>
    /// <returns>A query that returns the columns of the table.</returns>
    internal static string Write(TableModel table, IReadOnlyList<ColumnModel> key, ISqlDialect dialect, ProviderDialect? provider, bool isUtf8 = false)
    {
        var sql = new StringBuilder("SELECT ");
        for (var index = 0; index < table.Columns.Count; index++)
        {
            _ = sql.Append(index == 0 ? string.Empty : ", ").Append(dialect.Column(table.Columns[index].Name));
        }

        _ = sql.Append(" FROM ").Append(dialect.Relation(table.Item)).Append(" ORDER BY ");
        for (var index = 0; index < key.Count; index++)
        {
            var order = Order(dialect.Column(key[index].Name), ColumnFormats.For(provider, key[index].Type).Kind, provider);
            _ = sql.Append(index == 0 ? string.Empty : ", ")
                .Append(isUtf8 && order.EndsWith(ServerOrder, StringComparison.Ordinal) ? $"CONVERT(varchar(8000), {order[..^ServerOrder.Length]}{Utf8Order}" : order);
        }

        return sql.ToString();
    }

    /// <summary>Writes the order of one key column. SQLite is always told the order, because its columns hold any type.</summary>
    /// <param name="column">Quoted name.</param>
    /// <param name="kind">Kind of values.</param>
    /// <param name="provider">Relational adapter, or null for ReactiveDB, which always orders text by code points.</param>
    /// <returns>An expression.</returns>
    private static string Order(string column, ValueKind kind, ProviderDialect? provider)
    {
        if (ReferenceEquals(provider, ProviderDialect.Sqlite))
        {
            return $"{column} COLLATE BINARY";
        }

        return provider is null || Array.IndexOf(_plainKinds, kind) >= 0 ? column : TextOrder(column, kind is ValueKind.Identifier, provider);
    }

    /// <summary>Writes the binary order of text.</summary>
    /// <param name="column">Quoted name.</param>
    /// <param name="isIdentifier">Whether the column holds UUID values.</param>
    /// <param name="provider">Relational adapter.</param>
    /// <returns>An expression.</returns>
    private static string TextOrder(string column, bool isIdentifier, ProviderDialect provider)
    {
        if (ReferenceEquals(provider, ProviderDialect.PostgreSql))
        {
            return isIdentifier ? column : $"{column}::text COLLATE \"C\"";
        }

        if (ReferenceEquals(provider, ProviderDialect.MySql))
        {
            // MariaDB orders UUID values by the time inside them.
            return $"CAST(CONVERT({(isIdentifier ? $"LOWER(CAST({column} AS CHAR(36)))" : column)} USING utf8mb4) AS BINARY)";
        }

        // SQL Server orders UUID values from their last bytes, and text of a code page by that code page.
        return $"{(isIdentifier ? $"LOWER(CONVERT(char(36), {column}))" : $"CONVERT(nvarchar(4000), {column})")}{ServerOrder}";
    }
}
