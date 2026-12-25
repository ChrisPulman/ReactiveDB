// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Charts;

/// <summary>An empty database of any adapter, including ReactiveDB itself.</summary>
/// <param name="session">Open database.</param>
/// <param name="owner">Removes the database.</param>
/// <param name="schema">Schema of the test on a shared server, or null.</param>
internal sealed class ChartScope(IDataSession session, IAsyncDisposable owner, string? schema) : IAsyncDisposable
{
    /// <summary>Name of a database in memory.</summary>
    internal const string Engine = "ReactiveDB";

    /// <summary>Largest number of tables of other tests with the same name.</summary>
    private const int Neighbors = 100;

    /// <summary>Gets the open database.</summary>
    internal IDataSession Session { get; } = session;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => owner.DisposeAsync();

    /// <summary>Lists every available source.</summary>
    /// <returns>Adapter names.</returns>
    internal static IEnumerable<string> Sources()
    {
        yield return Engine;
        foreach (var adapter in Servers.All())
        {
            yield return adapter;
        }
    }

    /// <summary>Opens an empty database.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>The scope.</returns>
    internal static async Task<ChartScope> OpenAsync(string adapter)
    {
        if (adapter is Engine)
        {
            var memory = SourceFactory.CreateMemory(1);
            return new(memory, memory, null);
        }

        var scope = await Servers.OpenAsync(adapter);
        return new(scope.Session, scope, adapter is Servers.Sqlite ? null : scope.Schema);
    }

    /// <summary>Stores rows in a new table.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="columns">Names and types.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="row">Creates a row.</param>
    /// <returns>A task that completes when the rows are stored.</returns>
    internal async Task StoreAsync(string name, (string Name, Type Type)[] columns, int count, Func<int, object?[]> row)
    {
        var source = ChartRows.Of(Array.ConvertAll(columns, static column => column.Name), count, row);
        var rows = new RowShape(source.Names, Array.ConvertAll(columns, static column => column.Type), source.Rows(default));
        _ = await Session.ImportAsync(name, rows, new Progress<long>(), default);
    }

    /// <summary>Finds a table in the schema of the scope, because other tests use the same names on the same server.</summary>
    /// <param name="name">Table name.</param>
    /// <returns>Its entry in the catalog.</returns>
    /// <exception cref="InvalidOperationException">The table does not exist.</exception>
    internal async Task<CatalogItem> FindAsync(string name)
    {
        // Other tests use the same names in their own schemas at the same time.
        var found = await Session.Catalog!.SearchAsync(name, Neighbors, default);
        foreach (var item in found)
        {
            if (item.Name == name && (schema is null || item.Schema == schema))
            {
                return item;
            }
        }

        throw new InvalidOperationException($"The table {name} was not found.");
    }
}
