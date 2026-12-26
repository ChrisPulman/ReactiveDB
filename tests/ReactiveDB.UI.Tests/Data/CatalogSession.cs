// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>A source whose list of tables is supplied by a test. It answers no query.</summary>
/// <param name="read">Returns every table, fails, or waits.</param>
internal sealed class CatalogSession(Func<Task<IReadOnlyList<TableModel>>> read) : IDataSession, ISchemaCatalog
{
    /// <inheritdoc/>
    public string Name => "catalog";

    /// <inheritdoc/>
    public string Adapter => "Test";

    /// <inheritdoc/>
    public string Location => "nowhere";

    /// <inheritdoc/>
    public bool CanImport => false;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <inheritdoc/>
    public ISqlDialect Dialect => SqlDialects.Native;

    /// <inheritdoc/>
    public ISchemaCatalog Catalog => this;

    /// <summary>Gets the schemas of the source.</summary>
    internal IReadOnlyList<CatalogItem> Schemas { get; init; } = [];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyList<TableModel>> DatabaseModelAsync(CatalogItem? scope, IProgress<long>? progress, CancellationToken cancellationToken) => new(read());

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) => Schemas.ToAsyncEnumerable();

    /// <inheritdoc/>
    public ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<CatalogItem>> SearchAsync(string text, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<DependentModel>?> DependentsAsync(CatalogItem item, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask<SequenceDetails> SequenceAsync(CatalogItem sequence, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask<RoutineDetails> RoutineAsync(CatalogItem routine, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken) => throw new NotSupportedException("This source answers no query.");

    /// <inheritdoc/>
    public string SelectSql(CatalogItem relation) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Describes a table with one column.</summary>
    /// <param name="name">Name.</param>
    /// <param name="rows">Number of rows.</param>
    /// <returns>The table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TableModel Table(string name, long rows) => new(new(CatalogKind.Table, name, "main"), [new("id", "INTEGER")], [], [], [], []) { Rows = rows };
}
