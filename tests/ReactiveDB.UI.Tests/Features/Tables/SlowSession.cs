// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>A source with one table whose rows wait while a test wants them to.</summary>
/// <param name="total">Number of rows.</param>
internal sealed class SlowSession(int total) : IDataSession
{
    /// <summary>Name of the table.</summary>
    internal const string Table = "slow";

    /// <inheritdoc/>
    public string Name => "slow source";

    /// <inheritdoc/>
    public string Adapter => "Fake";

    /// <inheritdoc/>
    public string Location => "/slow";

    /// <inheritdoc/>
    public bool CanImport => false;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <inheritdoc/>
    public ISqlDialect Dialect => SqlDialects.Native;

    /// <summary>Gets or sets the task that every page waits for.</summary>
    internal Task Wait { get; set; } = Task.CompletedTask;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken) => ValueTask.FromResult(TestTable.Create(Table, "id INTEGER!;name VARCHAR", "id"));

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IRelationReader OpenReader() => new GeneratedReader(total) { Wait = _ => Wait };

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        yield break;
    }

    /// <inheritdoc/>
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public string SelectSql(CatalogItem relation) => $"SELECT * FROM {relation.Name}";

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
