// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;

namespace ReactiveDB.UI.Tests.Data.Hub;

/// <summary>A file, a relational database and a ReactiveDB database with tables that belong together.</summary>
internal sealed class HubSources : IAsyncDisposable
{
    /// <summary>Number of orders.</summary>
    internal const long OrderRows = 3;

    /// <summary>Creates the table of the relational database.</summary>
    private const string OrdersSql =
        "CREATE TABLE orders(id INTEGER PRIMARY KEY, customer_id INTEGER, amount DECIMAL(10,2), placed TIMESTAMP, note VARCHAR(50), paid BOOLEAN)";

    /// <summary>Folder of the files.</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Relational database.</summary>
    private readonly ServerScope _scope;

    /// <summary>Tables by name.</summary>
    private readonly Dictionary<string, (IDataSession Source, CatalogItem Item)> _tables = [];

    /// <summary>Open files.</summary>
    private readonly List<IDataSession> _files = [];

    /// <summary>Initializes a new instance of the <see cref="HubSources"/> class.</summary>
    /// <param name="scope">Relational database.</param>
    private HubSources(ServerScope scope) => _scope = scope;

    /// <summary>Gets the relational database.</summary>
    internal ProviderSession Relational => _scope.Session;

    /// <summary>Gets the orders as text. MySQL has no logical type.</summary>
    internal string OrderText => _scope.Dialect == ProviderDialect.MySql
        ? "1|2026-01-02 03:04:05|it's|1;2|2026-01-03|NULL|0;3|2026-01-04|é|1"
        : "1|2026-01-02 03:04:05|it's|true;2|2026-01-03|NULL|false;3|2026-01-04|é|true";

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        foreach (var file in _files)
        {
            await file.DisposeAsync();
        }

        await _scope.DisposeAsync();
        _directory.Dispose();
    }

    /// <summary>Creates the sources with their rows.</summary>
    /// <param name="adapter">Relational source.</param>
    /// <returns>The sources.</returns>
    internal static async Task<HubSources> CreateAsync(string adapter)
    {
        var sources = new HubSources(await Servers.OpenAsync(adapter));
        try
        {
            await sources.FillAsync(adapter);
            return sources;
        }
        catch
        {
            await sources.DisposeAsync();
            throw;
        }
    }

    /// <summary>Finds a combined table.</summary>
    /// <param name="hub">Combined sources.</param>
    /// <param name="name">Name.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidOperationException">The table is not combined.</exception>
    internal static HubTable Table(HubSession hub, string name) => hub.Find(name) ?? throw new InvalidOperationException($"{name} is not combined.");

    /// <summary>Selects tables and combines them.</summary>
    /// <param name="names">Tables, or none for the usual ones.</param>
    /// <returns>Combined sources.</returns>
    internal async Task<HubSession> CombineAsync(params string[] names)
    {
        var choices = new List<HubChoice>();
        foreach (var name in names.Length == 0 ? ["customers", "orders", "regions"] : names)
        {
            choices.Add(Choice(name, name));
        }

        var hub = new HubSession("combined");
        await hub.SelectAsync(choices, CancellationToken.None);
        return hub;
    }

    /// <summary>Selects a table under a name.</summary>
    /// <param name="table">Table without the extension of a file.</param>
    /// <param name="name">Name in queries.</param>
    /// <returns>The selection.</returns>
    internal HubChoice Choice(string table, string name) => new(_tables[table].Source, _tables[table].Item, name);

    /// <summary>Creates a large table in the relational database.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <returns>Completion after the rows are stored.</returns>
    internal async Task AddLargeAsync(int rows)
    {
        _ = await SessionReader.TextAsync(Relational, "CREATE TABLE large(id INTEGER PRIMARY KEY, name VARCHAR(50))");
        _ = await Relational.ImportAsync("large_copy", new(["id", "name"], [typeof(int), typeof(string)], StoreRows.NumberedAsync(rows)), new Progress<long>(), CancellationToken.None);
        _ = await SessionReader.TextAsync(Relational, "INSERT INTO large SELECT id, name FROM large_copy");
        await FindAsync(Relational, null);
    }

    /// <summary>Creates the tables and files.</summary>
    /// <param name="adapter">Relational source.</param>
    /// <returns>Completion after all of them are open.</returns>
    private async Task FillAsync(string adapter)
    {
        var (yes, no) = adapter is Servers.Sqlite ? ("1", "0") : ("true", "false");
        _ = await SessionReader.TextAsync(Relational, ServerSql.For(adapter, OrdersSql));
        var rows = $"""
            INSERT INTO orders VALUES
                (1, 1, 10.5, '2026-01-02 03:04:05', 'it''s', {yes}),
                (2, 1, 5, '2026-01-03 00:00:00', NULL, {no}),
                (3, 2, 7, '2026-01-04 00:00:00', 'é', {yes})
            """;
        _ = await SessionReader.TextAsync(Relational, ServerSql.For(adapter, rows));
        var file = _directory.File("customers.csv");
        await File.WriteAllTextAsync(file, "id,name,region\n1,Ann,n\n2,Bob,s\n");
        var database = await SourceFactory.OpenDatabaseAsync(_directory.File("base.dbrx"), true, CancellationToken.None);
        _files.Add(database);
        _ = await SessionReader.TextAsync(database, "CREATE TABLE regions(code VARCHAR PRIMARY KEY, region VARCHAR); INSERT INTO regions VALUES ('n', 'North'), ('s', 'South')");
        _files.Add(await SourceFactory.OpenPathAsync(file, CancellationToken.None));
        foreach (var source in (IDataSession[])[.. _files, Relational])
        {
            await FindAsync(source, null);
        }
    }

    /// <summary>Remembers the tables of a source.</summary>
    /// <param name="source">Source.</param>
    /// <param name="parent">Entry that contains them.</param>
    /// <returns>Completion after the catalog was read.</returns>
    private async Task FindAsync(IDataSession source, CatalogItem? parent)
    {
        await foreach (var item in source.BrowseAsync(parent, CancellationToken.None))
        {
            if (item.IsRelation)
            {
                _tables[Path.GetFileNameWithoutExtension(item.Name)] = (source, item);
            }
            else if (item.Kind is CatalogKind.Schema && !item.IsReadOnly && (item.Name == _scope.Schema || source is not ProviderSession))
            {
                await FindAsync(source, item);
            }
        }
    }
}
