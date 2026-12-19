// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Provides copy-on-write isolation for heterogeneous catalog entries.</summary>
internal interface ITableState : ISqlSource
{
    /// <summary>Gets the captured base row count, or null for a view.</summary>
    long? RowCount { get; }

    /// <summary>Gets SQL-visible column names in declaration order.</summary>
    IEnumerable<string> ColumnNames { get; }

    /// <summary>Gets a value indicating whether SQL can construct new rows.</summary>
    bool CanInsert { get; }

    /// <summary>Estimates rows encoded by a checkpoint or tracked journal.</summary>
    /// <param name="journal">Whether tracked changes determine the payload.</param>
    /// <returns>Number of rows or changed keys requiring serialization.</returns>
    int SerializationWork(bool journal);

    /// <summary>Creates a private view over the current immutable index.</summary>
    /// <param name="trackChanges">Track affected primary keys for journal writes.</param>
    /// <returns>An independently writable table.</returns>
    ITableState Fork(bool trackChanges);

    /// <summary>Copies staged state without discarding changes already tracked for publication.</summary>
    /// <returns>An independently writable copy.</returns>
    ITableState ForkStaged();

    /// <summary>Applies a statement to this transaction-local table.</summary>
    /// <param name="command">Parsed SQL write.</param>
    /// <param name="context">Source catalog for inserts.</param>
    /// <param name="output">Optional projected rows.</param>
    /// <param name="token">Cancellation before publication.</param>
    /// <returns>Number of affected rows.</returns>
    ValueTask<long> ExecuteAsync(Match command, SqlWriteContext context, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token);
}
