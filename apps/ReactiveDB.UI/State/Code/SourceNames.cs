// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Code.Functions;

namespace ReactiveDB.UI.State.Code;

/// <summary>Keeps the names of an open source for its editors. Reading never blocks an editor, which can use the last names meanwhile.</summary>
/// <param name="session">Source.</param>
internal sealed class SourceNames(IDataSession session)
{
    /// <summary>Names of every open source.</summary>
    private static readonly ConditionalWeakTable<IDataSession, SourceNames> Known = [];

    /// <summary>Time after which names are read again, because others can change the source too.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    /// <summary>Longest time for one reading.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    /// <summary>Protects the state.</summary>
    private readonly Lock _gate = new();

    /// <summary>Present or latest reading.</summary>
    private Task<CodeCatalog> _reading = Task.FromResult(CodeCatalog.Empty);

    /// <summary>Time of the latest reading.</summary>
    private long _read;

    /// <summary>Whether the names must be read again.</summary>
    private bool _isOld = true;

    /// <summary>Gets the names that were read last.</summary>
    internal CodeCatalog Latest { get; private set; } = CodeCatalog.Empty;

    /// <summary>Returns the names of a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The names, shared by every editor of the source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SourceNames Of(IDataSession session) => Known.GetValue(session, static key => new(key));

    /// <summary>Reads the names unless they are known and recent.</summary>
    /// <returns>The names. After a failure these are the ones that were read before.</returns>
    internal Task<CodeCatalog> ReadAsync()
    {
        lock (_gate)
        {
            var isRecent = Stopwatch.GetElapsedTime(_read) < Lifetime || !_reading.IsCompleted;
            if (_isOld || !isRecent)
            {
                _isOld = false;
                _read = Stopwatch.GetTimestamp();
                _reading = Task.Run(LoadAsync);
            }
        }

        return _reading;
    }

    /// <summary>Tells that a name of the source changed.</summary>
    internal void Refresh()
    {
        lock (_gate)
        {
            _isOld = true;
        }
    }

    /// <summary>Lists the schemas below an entry, and the databases below the source.</summary>
    /// <param name="catalog">Catalog of the source.</param>
    /// <param name="parent">Database, or null for the source.</param>
    /// <param name="schemas">Receives the schemas.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>Attached databases.</returns>
    private static async ValueTask<List<CatalogItem>> AddSchemasAsync(ISchemaCatalog catalog, CatalogItem? parent, List<CatalogItem> schemas, CancellationToken cancellationToken)
    {
        var databases = new List<CatalogItem>();
        await foreach (var item in catalog.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (item.Kind is CatalogKind.Schema)
            {
                schemas.Add(item);
            }
            else if (item.Kind is CatalogKind.Database)
            {
                databases.Add(item);
            }
        }

        return databases;
    }

    /// <summary>Reads names that are only a help. The source can be closed or out of reach, and the next reading tries again.</summary>
    /// <param name="read">Reads them.</param>
    /// <returns>Completion of the reading.</returns>
    private async Task TryAsync(Func<Task> read)
    {
        try
        {
            await read().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Trace.TraceInformation($"The names of {session.Name} were not read: {error.Message}");
        }
    }

    /// <summary>Reads every name.</summary>
    /// <returns>The names.</returns>
    private async Task<CodeCatalog> LoadAsync()
    {
        using var limit = new CancellationTokenSource(Patience);
        await TryAsync(async () => Latest = Latest with { Functions = await FunctionReader.ReadAsync(session, limit.Token).ConfigureAwait(false) }).ConfigureAwait(false);
        if (session.Catalog is { } catalog)
        {
            await TryAsync(async () => Latest = await LoadAsync(catalog, limit.Token).ConfigureAwait(false)).ConfigureAwait(false);
        }

        return Latest;
    }

    /// <summary>Reads every name of a catalog.</summary>
    /// <param name="catalog">Catalog of the source.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The names.</returns>
    private async ValueTask<CodeCatalog> LoadAsync(ISchemaCatalog catalog, CancellationToken cancellationToken)
    {
        var tables = new List<TableModel>(await catalog.DatabaseModelAsync(null, null, cancellationToken).ConfigureAwait(false));
        var schemas = new List<CatalogItem>();
        var databases = await AddSchemasAsync(catalog, null, schemas, cancellationToken).ConfigureAwait(false);

        // The other databases of a server are not part of the opened source and could be very large.
        if (session is ProviderSession && !ReferenceEquals(session.Dialect, SqlDialects.Sqlite))
        {
            return Latest with { Schemas = schemas, Tables = tables };
        }

        foreach (var database in databases)
        {
            tables.AddRange(await catalog.DatabaseModelAsync(database, null, cancellationToken).ConfigureAwait(false));
            _ = await AddSchemasAsync(catalog, database, schemas, cancellationToken).ConfigureAwait(false);
        }

        return Latest with { Schemas = schemas, Tables = tables };
    }
}
