// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>A source whose catalog is supplied by a test.</summary>
/// <param name="name">Display name.</param>
/// <param name="browse">Returns the entries below an entry, or throws.</param>
internal sealed class FakeSession(string name, Func<CatalogItem?, IReadOnlyList<CatalogItem>> browse) : IDataSession
{
    /// <summary>Initializes a new instance of the <see cref="FakeSession"/> class without tables.</summary>
    /// <param name="name">Display name.</param>
    internal FakeSession(string name)
        : this(name, static _ => [])
    {
    }

    /// <inheritdoc/>
    public string Name => name;

    /// <inheritdoc/>
    public string Adapter { get; init; } = "Fake";

    /// <inheritdoc/>
    public string Location => $"/{name}";

    /// <inheritdoc/>
    public bool CanImport { get; init; }

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <summary>Gets or sets a gate that delays every request for entries.</summary>
    internal TaskCompletionSource? Gate { get; set; }

    /// <summary>Gets a value indicating whether a request does not stop when it is canceled, as some drivers do.</summary>
    internal bool IgnoresCancel { get; init; }

    /// <summary>Gets the SQL dialect, or null for a source without one.</summary>
    internal ISqlDialect? Language { get; init; }

    /// <inheritdoc/>
    ISqlDialect IDataSession.Dialect => Language ?? throw new NotSupportedException();

    /// <summary>Gets the problem that disposal ends with.</summary>
    internal Exception? Failure { get; init; }

    /// <summary>Gets a value indicating whether the session has been closed.</summary>
    internal bool IsDisposed { get; private set; }

    /// <summary>Gets the number of requests for entries.</summary>
    internal int Requests { get; private set; }

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Whoever counts the request can exchange the gate for the next one.
        var gate = Gate;
        Requests++;
        if (gate is not null)
        {
            await gate.Task.WaitAsync(IgnoresCancel ? CancellationToken.None : cancellationToken);
        }

        foreach (var item in browse(parent))
        {
            yield return item;
        }
    }

    /// <inheritdoc/>
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public string SelectSql(CatalogItem relation) => $"SELECT * FROM {relation.Name}";

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        return Failure is null ? ValueTask.CompletedTask : ValueTask.FromException(Failure);
    }
}
