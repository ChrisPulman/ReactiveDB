// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Sources;

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>A small shop in any source, with the same rows everywhere.</summary>
internal sealed class GuideShop : IAsyncDisposable
{
    /// <summary>Tables and rows. The type of moments is replaced for each source.</summary>
    private const string Script = """
        CREATE TABLE cities (id INTEGER PRIMARY KEY, name VARCHAR(40) NOT NULL, country VARCHAR(40));
        CREATE TABLE sales (id INTEGER PRIMARY KEY, city_id INTEGER, sold MOMENT, day DATE, status VARCHAR(20), amount DECIMAL(10,2), quantity INTEGER,
            FOREIGN KEY (city_id) REFERENCES cities(id));
        INSERT INTO cities VALUES (1, 'Lisbon', 'Portugal'), (2, 'Prague', 'Czechia'), (3, 'Oslo', NULL);
        INSERT INTO sales VALUES
            (1, 1, '2024-01-05 08:30:00', '2024-01-05', 'paid', 10.00, 1),
            (2, 1, '2024-01-20 09:15:00', '2024-01-20', 'open', 20.50, 2),
            (3, 2, '2024-01-31 23:59:00', '2024-01-31', 'paid', 5.25, 4),
            (4, 1, '2024-03-02 08:45:00', '2024-03-02', 'paid', 40.00, 1),
            (5, 2, '2024-03-02 10:00:00', '2024-03-02', NULL, 8.00, 3),
            (6, 2, '2024-12-30 12:00:00', '2024-12-30', 'open', NULL, 5);
        CREATE TABLE notes (id INTEGER PRIMARY KEY, title VARCHAR(80), body VARCHAR(200), tags VARCHAR(80), doc DOCUMENT);
        INSERT INTO notes VALUES
            (1, 'Foxes', 'The quick brown fox jumps over the lazy dog.', 'animals, "fast"',
                '{"name":"Ann","age":31,"address":{"city":"Oslo"},"items":[{"sku":"a1","n":2},{"sku":"b2","n":1.5}],"tags":["x","y"]}'),
            (2, 'Contact', 'Write to ann@example.org or call 555 123.', 'people', '{"name":"Bo","age":25,"items":[],"zip code":"N-0150"}'),
            (3, 'Empty', NULL, NULL, NULL);
        CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR(40), boss_id INTEGER, FOREIGN KEY (boss_id) REFERENCES people(id));
        INSERT INTO people VALUES (1, 'Ann', NULL), (2, 'Bo', 1), (3, 'Cy', 1), (4, 'Di', 2);
        CREATE TABLE tickets (id INTEGER PRIMARY KEY, number INTEGER, batch VARCHAR(10), email VARCHAR(40));
        INSERT INTO tickets VALUES (1, 1, 'a', 'x@a.org'), (2, 2, 'a', 'x@a.org'), (3, 5, 'a', NULL), (4, 6, 'b', NULL), (5, 9, 'b', 'y@a.org'), (6, 9, 'b', 'y@a.org');
        CREATE TABLE places (id INTEGER PRIMARY KEY, name VARCHAR(40), latitude COORDINATE, longitude COORDINATE);
        INSERT INTO places VALUES (1, 'Oslo', 59.91, 10.75), (2, 'Bergen', 60.39, 5.32), (3, 'Drammen', 59.74, 10.2), (4, 'Lisbon', 38.72, -9.14);
        """;

    /// <summary>Type of moments in SQLite, MySQL and MariaDB.</summary>
    private const string DateTimeType = "DATETIME";

    /// <summary>Type of moments in ReactiveDB and PostgreSQL.</summary>
    private const string TimestampType = "TIMESTAMP";

    /// <summary>Type of large and small numbers on servers.</summary>
    private const string Precise = "DOUBLE PRECISION";

    /// <summary>Shapes and vectors, which only ReactiveDB has.</summary>
    private const string Shapes = """
        CREATE TABLE zones (id INTEGER PRIMARY KEY, name VARCHAR(40), area GEOMETRY);
        INSERT INTO zones VALUES (1, 'South Norway', 'POLYGON ((4 59, 12 59, 12 61, 4 61, 4 59))'), (2, 'Oslo region', 'POLYGON ((10 59.7, 11 59.7, 11 60, 10 60, 10 59.7))'),
            (3, 'Sea', 'POLYGON ((0 50, 1 50, 1 51, 0 51, 0 50))');
        CREATE TABLE routes (id INTEGER PRIMARY KEY, name VARCHAR(40), line GEOMETRY);
        INSERT INTO routes VALUES (1, 'East', 'LINESTRING (0 0, 10 0)'), (2, 'Bend', 'LINESTRING (0 0, 0 4, 4 4)'), (3, 'None', NULL);
        CREATE TABLE stops (id INTEGER PRIMARY KEY, name VARCHAR(40), place GEOMETRY);
        INSERT INTO stops VALUES (1, 'Oslo', 'POINT (10.75 59.91)'), (2, 'Drammen', 'POINT (10.2 59.74)'), (3, 'Lisbon', 'POINT (-9.14 38.72)');
        CREATE TABLE colors (id INTEGER PRIMARY KEY, name VARCHAR(40), look FLOAT[3]);
        INSERT INTO colors VALUES (1, 'red', [1, 0, 0]), (2, 'pink', [0.9, 0.1, 0]), (3, 'blue', [0, 0, 1]), (4, 'none', NULL);
        """;

    /// <summary>Server scope, or null for ReactiveDB.</summary>
    private readonly ServerScope? _scope;

    /// <summary>Initializes a new instance of the <see cref="GuideShop"/> class.</summary>
    /// <param name="session">Session with the tables.</param>
    /// <param name="scope">Server scope, or null.</param>
    /// <param name="database">Every definition.</param>
    private GuideShop(IDataSession session, ServerScope? scope, IReadOnlyList<TableModel> database)
    {
        Session = session;
        _scope = scope;
        Database = database;
        Source = GuideSource.Of(session)!;
    }

    /// <summary>Gets the session.</summary>
    internal IDataSession Session { get; }

    /// <summary>Gets the source for which SQL is written.</summary>
    internal GuideSource Source { get; }

    /// <summary>Gets the definition of every table.</summary>
    internal IReadOnlyList<TableModel> Database { get; private set; }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _scope?.DisposeAsync() ?? Session.DisposeAsync();

    /// <summary>Creates the shop.</summary>
    /// <param name="adapter">Name from <see cref="GuideSources.All"/>.</param>
    /// <param name="script">Other tables and rows, or null for the small shop.</param>
    /// <returns>The shop.</returns>
    internal static async Task<GuideShop> OpenAsync(string adapter, string? script = null)
    {
        var (moment, document, coordinate) = adapter switch
        {
            GuideSources.Native => (TimestampType, "JSON", "DOUBLE"),
            Servers.PostgreSql => (TimestampType, "JSONB", Precise),
            Servers.MySql => (DateTimeType, "JSON", Precise),
            Servers.SqlServer => ("DATETIME2(0)", "NVARCHAR(MAX)", Precise),
            _ => (DateTimeType, "TEXT", Precise),
        };
        var scope = adapter is GuideSources.Native ? null : await Servers.OpenAsync(adapter);
        var shop = new GuideShop(scope?.Session ?? (IDataSession)new NativeSession(NativeStore.CreateMemory(null), "guides", "memory"), scope, []);
        var sql = (script ?? (scope is null ? $"{Script}\n{Shapes}" : Script))
            .Replace("MOMENT", moment, StringComparison.Ordinal)
            .Replace("DOCUMENT", document, StringComparison.Ordinal)
            .Replace("COORDINATE", coordinate, StringComparison.Ordinal);
        try
        {
            _ = await shop.Session.ExecuteAsync(ServerSql.For(adapter, sql), CancellationToken.None);
            await shop.ReloadAsync();
            return shop;
        }
        catch
        {
            await shop.DisposeAsync();
            throw;
        }
    }

    /// <summary>Creates the sample shop of the application, which only ReactiveDB can hold.</summary>
    /// <returns>The shop.</returns>
    internal static async Task<GuideShop> OpenSampleAsync()
    {
        var shop = new GuideShop(await SampleShop.CreateAsync(1, CancellationToken.None), null, []);
        await shop.ReloadAsync();
        return shop;
    }

    /// <summary>Stores the tables of the small shop as files of several formats and opens their folder.</summary>
    /// <param name="folder">Destination.</param>
    /// <returns>The shop, which cannot be changed.</returns>
    internal static async Task<GuideShop> OpenFilesAsync(string folder)
    {
        await using (var tables = new NativeSession(NativeStore.CreateMemory(folder), "guides", "memory"))
        {
            var sql = Script.Replace("MOMENT", TimestampType, StringComparison.Ordinal).Replace("DOCUMENT", "TEXT", StringComparison.Ordinal).Replace("COORDINATE", "DOUBLE", StringComparison.Ordinal);
            _ = await tables.ExecuteAsync(sql, CancellationToken.None);
            foreach (var file in new[] { "cities.parquet", "sales.csv", "notes.csv", "people.parquet", "tickets.json", "places.csv" })
            {
                _ = await tables.ExecuteAsync($"COPY {Path.GetFileNameWithoutExtension(file)} TO '{file}'", CancellationToken.None);
            }
        }

        var shop = new GuideShop(await FileSession.OpenAsync(folder, CancellationToken.None), null, []);
        await shop.ReloadAsync();
        return shop;
    }

    /// <summary>Opens a folder.</summary>
    /// <param name="folder">Folder.</param>
    /// <returns>The shop.</returns>
    internal static async Task<GuideShop> OpenFolderAsync(string folder)
    {
        var shop = new GuideShop(await FileSession.OpenAsync(folder, CancellationToken.None), null, []);
        await shop.ReloadAsync();
        return shop;
    }

    /// <summary>Stores tables in a database file and opens it for reading only.</summary>
    /// <param name="path">Path of the new file.</param>
    /// <param name="script">Tables and rows.</param>
    /// <returns>The shop, which cannot be changed.</returns>
    internal static async Task<GuideShop> OpenReadOnlyAsync(string path, string script)
    {
        await using (var tables = await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None))
        {
            _ = await tables.ExecuteAsync(script, CancellationToken.None);
        }

        var shop = new GuideShop(await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { IsReadOnly = true }, CancellationToken.None), null, []);
        await shop.ReloadAsync();
        return shop;
    }

    /// <summary>Reads the definitions again after a change.</summary>
    /// <returns>Completion of the read.</returns>
    internal async Task ReloadAsync()
    {
        if (_scope is null)
        {
            Database = await GuideTables.ReadAsync(Session, CancellationToken.None);
            return;
        }

        var scope = Session.Dialect == SqlDialects.Sqlite ? null : new CatalogItem(CatalogKind.Schema, _scope.Schema);
        Database = await Session.Catalog!.DatabaseModelAsync(scope, null, CancellationToken.None);
    }

    /// <summary>Finds a table of a question.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="alias">Name within the question, or null for the table name.</param>
    /// <returns>The table.</returns>
    internal QuestionTable Table(string name, string? alias = null)
    {
        var item = Model(name).Item;
        return new(alias ?? name, item.Name, item.Schema, item.Database);
    }

    /// <summary>Finds a definition.</summary>
    /// <param name="name">Table name.</param>
    /// <returns>The definition.</returns>
    /// <exception cref="ArgumentException">The table does not exist.</exception>
    internal TableModel Model(string name)
    {
        foreach (var model in Database)
        {
            if (model.Item.Name == name)
            {
                return model;
            }
        }

        throw new ArgumentException($"There is no table {name}.");
    }

    /// <summary>Writes the SQL of a question.</summary>
    /// <param name="question">Question.</param>
    /// <param name="isView">Whether the query becomes a view.</param>
    /// <returns>The query.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Write(Question question, bool isView = false)
    {
        var tables = new Dictionary<string, TableModel>(StringComparer.Ordinal);
        foreach (var table in question.Tables)
        {
            tables.Add(table.Alias, RelationHints.Model(table, Database)!);
        }

        return QuestionSql.Write(Source, question, tables, isView);
    }

    /// <summary>Answers a question.</summary>
    /// <param name="question">Question.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars. Dates have no time when it is midnight.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<string> AskAsync(Question question) => RunAsync(Write(question));

    /// <summary>Runs a query.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars. Dates have no time when it is midnight.</returns>
    /// <exception cref="InvalidOperationException">The source refused the query. The message contains it.</exception>
    internal async Task<string> RunAsync(string sql)
    {
        try
        {
            var text = await SessionReader.TextAsync(Session, sql);
            return text.Replace(" 00:00:00", string.Empty, StringComparison.Ordinal).Replace("T00:00:00", string.Empty, StringComparison.Ordinal);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"{error.Message}\n{sql}", error);
        }
    }
}
