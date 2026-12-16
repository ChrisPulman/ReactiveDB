// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Combines a runtime SQL schema with the same immutable index used by typed tables.</summary>
/// <param name="layout">Column and constraint bindings.</param>
/// <param name="table">Index owning this version.</param>
internal sealed class SqlTable(SqlLayout layout, Table<object, SqlRecord> table) : ITableState
{
    /// <summary>Initializes a new instance of the <see cref="SqlTable"/> class.</summary>
    /// <param name="declaration">Column definitions.</param>
    internal SqlTable(string declaration)
        : this(new SqlLayout(declaration), new Table<object, SqlRecord>(static row => row.Key))
    {
    }

    /// <summary>Gets the declared SQL schema.</summary>
    internal SqlLayout Layout { get; } = layout;

    /// <summary>Gets the indexed data.</summary>
    internal Table<object, SqlRecord> Data { get; } = table;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ITableState ITableState.Fork(bool trackChanges) =>
        new SqlTable(Layout, (Table<object, SqlRecord>)((ITableState)Data).Fork(trackChanges));

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    SqlResult ITableState.Query(Match statement, CancellationToken cancellationToken) =>
        SqlExtensions.Bind(Data.ReadAsync(cancellationToken), statement, Layout.Selectors, cancellationToken) with { Origin = new(Layout, statement) };

    /// <inheritdoc/>
    ValueTask<long> ITableState.ExecuteAsync(Match command, DatabaseTransaction transaction, List<Row>? output, CancellationToken token)
    {
        var projection = output is null ? null : new SqlReturning<SqlRecord>(command, Layout.Selectors, output);
        var writer = new SqlWriter<object, SqlRecord>(Data, Layout.Selectors, static row => row.Key, Layout.Create, Layout.KeyColumns, projection, Layout.Defaults);
        return writer.ExecuteAsync(command, transaction, token);
    }
}
