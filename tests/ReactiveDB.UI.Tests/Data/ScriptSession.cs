// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>A source whose editors receive prepared outcomes.</summary>
/// <param name="answer">Creates the outcomes of a script.</param>
internal sealed class ScriptSession(Func<string, IEnumerable<StatementResult>> answer) : IDataSession
{
    /// <summary>Announces changes of the source.</summary>
    private readonly Signal<long> _changes = new();

    /// <inheritdoc/>
    public string Name => "script";

    /// <inheritdoc/>
    public string Adapter => "Test";

    /// <inheritdoc/>
    public string Location => "nowhere";

    /// <inheritdoc/>
    public bool CanImport => false;

    /// <inheritdoc/>
    public IObservable<long> Changes => _changes;

    /// <inheritdoc/>
    public string StarterSql => "SELECT 1";

    /// <inheritdoc/>
    public ISqlDialect Dialect { get; init; } = SqlDialects.Native;

    /// <inheritdoc/>
    public ISchemaCatalog? Catalog { get; init; }

    /// <summary>Gets the channels opened by editors.</summary>
    internal List<ScriptChannel> Channels { get; } = [];

    /// <summary>Gets the tables offered by the catalog.</summary>
    internal List<string> Tables { get; } = [];

    /// <inheritdoc/>
    public IQueryChannel OpenChannel()
    {
        var channel = new ScriptChannel(answer);
        Channels.Add(channel);
        return channel;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) =>
        Tables.ConvertAll(static table => new CatalogItem(CatalogKind.Column, table)).ToAsyncEnumerable();

    /// <inheritdoc/>
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public string SelectSql(CatalogItem relation) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _changes.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>Announces a change, as a commit of another writer does.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Change() => _changes.OnNext(1);
}
