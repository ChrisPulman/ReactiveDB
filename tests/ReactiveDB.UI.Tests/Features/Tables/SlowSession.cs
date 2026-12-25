// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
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

    /// <summary>Gets the editor of the rows, or null for a source that only reads.</summary>
    public IRowEditor? Editor { get; init; }

    /// <summary>Gets or sets the function that describes the table.</summary>
    internal Func<Task<TableModel>> Describe { get; set; } = static () => Task.FromResult(Definition());

    /// <summary>Gets or sets the key of the first row. It grows when others delete rows at the start, and every read shows the present rows.</summary>
    internal int First { get; set; }

    /// <summary>Gets or sets the task that every page waits for.</summary>
    internal Task Wait { get; set; } = Task.CompletedTask;

    /// <summary>Gets or sets the task that counting the rows waits for.</summary>
    internal Task WaitCount { get; set; } = Task.CompletedTask;

    /// <summary>Gets or sets the task that the list of tables waits for.</summary>
    internal Task WaitList { get; set; } = Task.CompletedTask;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken) => new(Describe());

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IRelationReader OpenReader() => new GeneratedReader(total) { Wait = _ => Wait, WaitCount = WaitCount, First = () => First };

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await WaitList.WaitAsync(cancellationToken);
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

    /// <summary>Describes the table.</summary>
    /// <param name="more">Definition of a further column with its separator, or an empty string.</param>
    /// <returns>The definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TableModel Definition(string more = "") => TestTable.Create(Table, $"id INTEGER!;name VARCHAR{more}", "id");
}
