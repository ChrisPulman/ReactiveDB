// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Projects a shared store through one borrower's private SQL namespace.</summary>
/// <param name="session">Reusable storage transport.</param>
internal sealed class PooledCatalog(PooledSession session) : ISqlReturningExecutor
{
    /// <summary>Private temporary relations from the last successful statement.</summary>
    private ImmutableDictionary<string, ITableState> _temporary = ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Private temporary macro definitions.</summary>
    private ImmutableDictionary<string, SqlMacro> _macros = SqlDefinitions.Empty.TemporaryMacros;

    /// <summary>Dependencies involving the borrower's temporary relations.</summary>
    private ImmutableArray<SqlRelation> _relations = [];

    /// <summary>Gets the borrower's random stream and SQL settings.</summary>
    internal SqlConnectionRandom State { get; } = new();

    /// <summary>Gets the latest shared state with private temporary objects and settings.</summary>
    internal DatabaseSnapshot Current
    {
        get
        {
            var shared = session.Current;
            if (shared.RandomState.Encrypted)
            {
                State.MarkEncrypted();
            }

            if (shared.RandomState.ProtectTemporary)
            {
                State.MarkProtected();
            }

            State.MemoryBudget = shared.RandomState.MemoryBudget;
            return new(shared.Version, (shared.HasTemporary ? Permanent(shared.Tables) : shared.Tables).SetItems(_temporary), shared.CommitId, State)
            {
                Changed = shared.Changed,
                Extensions = shared.Extensions,
                Sequences = shared.Sequences,
                Relations = FilterRelations(shared.Relations, false).AddRange(_relations),
                Definitions = shared.Definitions with { TemporaryMacros = _macros, HasTemporary = !_temporary.IsEmpty },
            };
        }
    }

    /// <summary>Gets the underlying handle's encryption policy.</summary>
    internal SqlConnectionRandom HostState => session.Current.RandomState;

    /// <summary>Gets the shared storage handle for checkpoint operations.</summary>
    internal ISqlReturningExecutor Store => session.Store;

    /// <inheritdoc/>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        sql = SqlComments.Prepare(sql, cancellationToken);
        var current = Current;
        if (await current.Extensions!.Dispatcher.TryExecuteAsync(sql, cancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        if ((!SqlSession.IsQueryVariable(sql) && current.TryApplySession(sql)) || SqlStatistics.TryAnalyze(sql, current, cancellationToken))
        {
            return 0;
        }

        long affected = 0;
        _ = await WriteAsync(async (staged, token) => affected = await staged.ExecuteSqlAsync(sql, token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return affected;
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows = [];
        _ = await WriteAsync(async (staged, token) => rows = await staged.ExecuteReturningAsync(sql, token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return rows;
    }

    /// <summary>Starts a statement with the current host grants and connection namespace.</summary>
    /// <param name="basis">Captured session snapshot.</param>
    /// <param name="path">Selected search path, or null for the one of the session.</param>
    /// <returns>Isolated transaction.</returns>
    internal DatabaseTransaction Begin(DatabaseSnapshot basis, string[]? path = null) =>
        Store is Database memory
            ? new(basis, false) { Files = memory.Files, RemoteFiles = memory.RemoteFiles, SelectedPath = path }
            : new(basis, true) { Files = ((DatabaseFile)Store).Files, RemoteFiles = ((DatabaseFile)Store).RemoteFiles, SelectedPath = path };

    /// <summary>Stages an authorized callback in the borrower's isolated catalog.</summary>
    /// <param name="write">Statement callback.</param>
    /// <param name="token">Publication cancellation.</param>
    /// <returns>The resulting shared version.</returns>
    internal async ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken token)
    {
        var staged = Begin(Current);
        var committed = false;
        try
        {
            await write(staged, token).ConfigureAwait(false);
            await CommitAsync(staged, token).ConfigureAwait(false);
            committed = true;
            return session.Current.Version;
        }
        finally
        {
            staged.Finish(committed);
        }
    }

    /// <summary>Publishes persistent changes while retaining temporary changes privately.</summary>
    /// <param name="staged">Borrower transaction.</param>
    /// <param name="token">Publication cancellation.</param>
    /// <returns>Completion of publication.</returns>
    /// <exception cref="InvalidOperationException">A newer shared version committed.</exception>
    internal async ValueTask CommitAsync(DatabaseTransaction staged, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var point = staged.CaptureSavepoint();
        var basis = staged.Basis;
        var originals = Permanent(point.Originals);
        var writes = new Dictionary<string, ITableState>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in point.Writes)
        {
            if (!SqlSchemaNames.IsTemporary(pair.Key))
            {
                writes.Add(pair.Key, pair.Value);
            }
        }

        var definitions = point.Definitions with { TemporaryMacros = SqlDefinitions.Empty.TemporaryMacros, HasTemporary = false };
        var before = basis.Definitions with { TemporaryMacros = SqlDefinitions.Empty.TemporaryMacros, HasTemporary = false };
        if (writes.Count != 0 || originals.Count != Permanent(basis.Tables).Count || !ReferenceEquals(point.Sequences, basis.Sequences) || definitions != before)
        {
            _ = await session.WriteAsync(
                (target, cancellation) =>
                {
                    cancellation.ThrowIfCancellationRequested();
                    RequireVersion(target.Basis.Version, basis.Version);
                    var host = target.Basis;
                    target.RestoreSavepoint(point with
                    {
                        Originals = originals.SetItems(FilterTables(host.Tables, true)),
                        Writes = writes,
                        Definitions = definitions with { TemporaryMacros = host.Definitions.TemporaryMacros, HasTemporary = host.HasTemporary },
                        Relations = FilterRelations(point.Relations, false).AddRange(FilterRelations(host.Relations, true)),
                    });
                    return ValueTask.CompletedTask;
                },
                token).ConfigureAwait(false);
        }
        else
        {
            RequireVersion(session.Current.Version, basis.Version);
        }

        var committed = staged.Freeze();
        _temporary = FilterTables(committed.Tables, true);
        _macros = committed.Definitions.TemporaryMacros;
        _relations = FilterRelations(committed.Relations, true);
    }

    /// <summary>Removes temporary relations from a catalog index.</summary>
    /// <param name="tables">Source index.</param>
    /// <returns>Persistent entries.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ImmutableDictionary<string, ITableState> Permanent(ImmutableDictionary<string, ITableState> tables) => FilterTables(tables, false);

    /// <summary>Selects entries in one persistence scope.</summary>
    /// <param name="tables">Catalog entries.</param>
    /// <param name="temporary">Whether to select temporary entries.</param>
    /// <returns>Filtered immutable catalog.</returns>
    private static ImmutableDictionary<string, ITableState> FilterTables(ImmutableDictionary<string, ITableState> tables, bool temporary)
    {
        var selected = tables;
        foreach (var key in tables.Keys)
        {
            if (SqlSchemaNames.IsTemporary(key) != temporary)
            {
                selected = selected.Remove(key);
            }
        }

        return selected;
    }

    /// <summary>Selects dependencies in one persistence scope.</summary>
    /// <param name="relations">Catalog dependencies.</param>
    /// <param name="temporary">Whether to select temporary dependencies.</param>
    /// <returns>Filtered dependency index.</returns>
    private static ImmutableArray<SqlRelation> FilterRelations(ImmutableArray<SqlRelation> relations, bool temporary)
    {
        var selected = ImmutableArray.CreateBuilder<SqlRelation>();
        foreach (var relation in relations)
        {
            if ((SqlSchemaNames.IsTemporary(relation.Child) || SqlSchemaNames.IsTemporary(relation.Parent)) == temporary)
            {
                selected.Add(relation);
            }
        }

        return selected.ToImmutable();
    }

    /// <summary>Rejects publication against a changed shared catalog.</summary>
    /// <param name="actual">Current shared version.</param>
    /// <param name="expected">Transaction base version.</param>
    /// <exception cref="InvalidOperationException">Versions differ.</exception>
    private static void RequireVersion(long actual, long expected)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException("Transaction conflict. A newer catalog version has committed.");
        }
    }
}
