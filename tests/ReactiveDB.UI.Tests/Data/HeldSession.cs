// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Another source whose requests about the structure can be stopped, so that a test acts while they run.</summary>
/// <param name="inner">The source that answers.</param>
internal sealed class HeldSession(IDataSession inner) : IDataSession, ISchemaCatalog
{
    /// <summary>Stopped requests by the name of their method.</summary>
    private readonly ConcurrentDictionary<string, RequestGate> _gates = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public string Name => inner.Name;

    /// <inheritdoc/>
    public string Adapter => inner.Adapter;

    /// <inheritdoc/>
    public string Location => inner.Location;

    /// <inheritdoc/>
    public bool CanImport => inner.CanImport;

    /// <inheritdoc/>
    public IObservable<long>? Changes => inner.Changes;

    /// <inheritdoc/>
    public string StarterSql => inner.StarterSql;

    /// <inheritdoc/>
    public ISqlDialect Dialect => inner.Dialect;

    /// <inheritdoc/>
    public IRowEditor? Editor => inner.Editor;

    /// <inheritdoc/>
    public ISchemaCatalog Catalog => this;

    /// <summary>Gets or sets what a worker waits for before it can use the columns of all tables, or null. The tables themselves are known before.</summary>
    internal ManualResetEventSlim? ColumnsRelease { get; set; }

    /// <summary>Gets the catalog that answers.</summary>
    private ISchemaCatalog Source => inner.Catalog!;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IQueryChannel OpenChannel() => new HeldChannel(inner.OpenChannel(), PassScriptAsync);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IRelationReader OpenReader() => new HeldReader(inner.OpenReader(), token => PassAsync(nameof(OpenReader), token));

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string SelectSql(CatalogItem relation) => inner.SelectSql(relation);

    /// <inheritdoc/>
    public async ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await PassAsync(nameof(ExecuteAsync), cancellationToken);
        return await inner.ExecuteAsync(sql, cancellationToken);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) =>
        inner.ImportAsync(table, rows, progress, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> StoreAsync(StoreRequest request, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) =>
        inner.StoreAsync(request, rows, progress, cancellationToken);

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await PassAsync(nameof(BrowseAsync), cancellationToken);
        await foreach (var item in inner.BrowseAsync(parent, cancellationToken))
        {
            yield return item;
        }
    }

    /// <inheritdoc/>
    async IAsyncEnumerable<CatalogItem> ISchemaCatalog.BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await PassAsync(nameof(BrowseAsync), cancellationToken);
        await foreach (var item in Source.BrowseAsync(parent, cancellationToken))
        {
            yield return item;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken)
    {
        await PassAsync(nameof(DescribeAsync), cancellationToken);
        return await inner.DescribeAsync(relation, cancellationToken);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyList<CatalogItem>> SearchAsync(string text, int limit, CancellationToken cancellationToken) => Source.SearchAsync(text, limit, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<TableModel>> DatabaseModelAsync(CatalogItem? scope, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        await PassAsync(nameof(DatabaseModelAsync), cancellationToken);
        var tables = await Source.DatabaseModelAsync(scope, progress, cancellationToken);
        if (ColumnsRelease is not { } release)
        {
            return tables;
        }

        var held = new TableModel[tables.Count];
        for (var index = 0; index < held.Length; index++)
        {
            held[index] = tables[index] with { Columns = new HeldColumns(tables[index].Columns, release) };
        }

        return held;
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<DependentModel>?> DependentsAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        await PassAsync(nameof(DependentsAsync), cancellationToken);
        return await Source.DependentsAsync(item, cancellationToken);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<SequenceDetails> SequenceAsync(CatalogItem sequence, CancellationToken cancellationToken) => Source.SequenceAsync(sequence, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<RoutineDetails> RoutineAsync(CatalogItem routine, CancellationToken cancellationToken) => Source.RoutineAsync(routine, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => inner.DisposeAsync();

    /// <summary>Stops every further request of one kind.</summary>
    /// <param name="request">Name of the method, or a part of the scripts that channels run.</param>
    /// <returns>The gate, which lets the requests pass again.</returns>
    internal RequestGate Hold(string request)
    {
        var gate = new RequestGate();
        _gates[request] = gate;
        return gate;
    }

    /// <summary>Waits while requests of one kind are stopped.</summary>
    /// <param name="request">Name of the method.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>Completion when the request can continue.</returns>
    private Task PassAsync(string request, CancellationToken cancellationToken) => _gates.TryGetValue(request, out var gate) ? gate.PassAsync(cancellationToken) : Task.CompletedTask;

    /// <summary>Waits while a script is stopped.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>Completion when the script can run.</returns>
    private Task PassScriptAsync(string sql, CancellationToken cancellationToken)
    {
        foreach (var (part, gate) in _gates)
        {
            if (sql.Contains(part, StringComparison.Ordinal))
            {
                return gate.PassAsync(cancellationToken);
            }
        }

        return Task.CompletedTask;
    }
}
