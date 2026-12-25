// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Tests the readers of every kind of source.</summary>
public sealed class ReaderTests
{
    /// <summary>Name of the file with many rows.</summary>
    private const string LargeFile = "big.csv";

    /// <summary>Rows of the small tables.</summary>
    private const int Rows = 1000;

    /// <summary>Rows of a page in these tests.</summary>
    private const int Page = 100;

    /// <summary>Key and requested order of the server tests, separated by a semicolon.</summary>
    private static readonly string[] KeysAndOrders = ["id;", "id;-id", "part,id;", "part,id;-part,id", "code,id;code", "id;note", "id;-code"];

    /// <summary>Lists the orders for every adapter available on this computer.</summary>
    /// <returns>Adapter name, key and order.</returns>
    public static IEnumerable<(string Adapter, string Key, string Sort)> Orders()
    {
        foreach (var adapter in RelationalSource.Names())
        {
            foreach (var order in KeysAndOrders)
            {
                var parts = order.Split(';');
                yield return (adapter, parts[0], parts[1]);
            }
        }
    }

    /// <summary>A million stored rows are paged from one snapshot, and the count needs no scan.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NativePagesUseOneSnapshot()
    {
        const int Large = 1_000_000;
        const int Position = 543_210;
        await using var source = await NativeSource.OpenAsync(
            false,
            "CREATE TABLE big (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO big SELECT i, 'name ' || i FROM range(1000000) AS t(i)");
        var table = TestTable.Create("big", "name VARCHAR;id INTEGER!", "id", "main");
        await using var pages = new TablePages(() => new NativeRelationReader(_ => source.Current, SqlDialects.Native), TestTable.Query(table));
        await Eventually.HoldsAsync(() => pages.Status.Value.IsExact);
        await Assert.That(pages.Count).IsEqualTo(Large);
        _ = await source.ExecuteAsync("DELETE FROM big WHERE id < 1000");
        await Eventually.HoldsAsync(() => pages.Row(Position) is not null);
        await Assert.That(TestRows.Text(pages.Row(Position))).IsEqualTo("name 543210|543210");
        pages.Show(TestTable.Query(table, "-id"));
        await Eventually.HoldsAsync(() => pages.Row(0) is [_, Large - 1]);
        pages.Refresh();
        await Eventually.HoldsAsync(() => pages.Count == Large - Rows);
    }

    /// <summary>Attached relations are read from the state that their database had when they were first read.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NativeReaderPinsAttachedDatabases()
    {
        await using var source = await NativeSource.OpenAsync(false, "CREATE TABLE other (id INTEGER PRIMARY KEY); INSERT INTO other VALUES (1), (2), (3)");
        await using var primary = await NativeSource.OpenAsync(false, "CREATE TABLE here (id INTEGER)");
        await using var reader = new NativeRelationReader(name => name is null ? primary.Current : source.Current, SqlDialects.Native);
        var table = TestTable.Create("other", "id INTEGER!", "id");
        var query = TestTable.Query(table with { Item = table.Item with { Database = "side" } });
        await Assert.That(TestRows.Column(await reader.ReadAsync(query, 1, 1, CancellationToken.None), 0)).IsEqualTo("2");
        _ = await source.ExecuteAsync("DELETE FROM other WHERE id = 2");
        await Assert.That(await reader.CountAsync(query, CancellationToken.None)).IsEqualTo("abc".Length);
        await Assert.That(TestRows.Column(await reader.ReadAsync(query, 1, 1, CancellationToken.None), 0)).IsEqualTo("2");
    }

    /// <summary>Consecutive pages in both directions return every row once, for simple, composite and descending orders.</summary>
    /// <param name="adapter">Relational adapter.</param>
    /// <param name="key">Key columns.</param>
    /// <param name="sort">Requested order.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(nameof(Orders))]
    public async Task ServerPagesFollowKey(string adapter, string key, string sort)
    {
        await using var source = await RelationalSource.OpenAsync(adapter);
        _ = await source.ExecuteAsync("CREATE TABLE @@items (id INT NOT NULL, part INT NOT NULL, code VARCHAR(20) NOT NULL, note VARCHAR(20))");
        _ = await source.ExecuteAsync($"INSERT INTO @@items VALUES {TestRows.Generate(Rows, ",", static id => $"({id}, 0, 'c', 'n')")}");
        _ = await source.ExecuteAsync("UPDATE @@items SET part = (id - id % 7) / 7, code = CASE id % 3 WHEN 0 THEN 'Zero' WHEN 1 THEN 'one' ELSE 'it''s' END");
        _ = await source.ExecuteAsync("UPDATE @@items SET note = NULL WHERE id % 5 < 2");
        var query = TestTable.Query(TestTable.Create("items", "id INT!;note VARCHAR(20);part INT!;code VARCHAR(20)!", key, source.Schema), sort);
        await using var whole = new ServerRelationReader(source.Database, source.Dialect, ProviderCell.Read);
        var expected = await whole.ReadAsync(query, 0, Rows, CancellationToken.None);
        await using var forward = new ServerRelationReader(source.Database, source.Dialect, ProviderCell.Read);
        await using var backward = new ServerRelationReader(source.Database, source.Dialect, ProviderCell.Read);
        for (var offset = 0; offset < Rows; offset += Page)
        {
            var rows = await forward.ReadAsync(query, offset, Page, CancellationToken.None);
            await Assert.That(TestRows.Column(rows, 0)).IsEqualTo(TestRows.Column(expected[offset..(offset + Page)], 0));
        }

        for (var offset = Rows - Page; offset >= 0; offset -= Page)
        {
            var rows = await backward.ReadAsync(query, offset, Page, CancellationToken.None);
            await Assert.That(TestRows.Column(rows, 0)).IsEqualTo(TestRows.Column(expected[offset..(offset + Page)], 0));
        }

        await Assert.That(await whole.CountAsync(query, CancellationToken.None)).IsEqualTo(Rows);
        await Assert.That(await forward.ReadAsync(query, Rows, Page, CancellationToken.None)).IsEmpty();
    }

    /// <summary>A page before a known one starts from its offset again when earlier rows were deleted.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ServerPagesSurviveDeletedRows()
    {
        await using var source = await RelationalSource.OpenAsync("SQLite");
        _ = await source.ExecuteAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)");
        _ = await source.ExecuteAsync($"INSERT INTO items VALUES {TestRows.Generate(Rows, ",", static id => $"({id})")}");
        var query = TestTable.Query(TestTable.Create("items", "id INTEGER!", "id"));
        await using var reader = new ServerRelationReader(source.Database, source.Dialect, ProviderCell.Read);
        _ = await reader.ReadAsync(query, Page, Page, CancellationToken.None);
        _ = await source.ExecuteAsync("DELETE FROM items WHERE id < 50");
        var rows = await reader.ReadAsync(query, 0, Page, CancellationToken.None);
        await Assert.That(rows.Length).IsEqualTo(Page);
        await Assert.That(TestRows.Text(rows[0])).IsEqualTo("50");
    }

    /// <summary>A file is read once for pages that follow each other, short steps back use kept rows, and long ones start again.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FilePagesShareOnePass()
    {
        const int Large = 100_000;
        const int Far = 60_000;
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File(LargeFile), $"id,name\n{TestRows.Generate(Large, "\n", static id => $"{id},name {id}")}\n");
        await using var session = await FileSession.OpenAsync(directory.File(LargeFile), CancellationToken.None);
        var statements = new List<string>();
        await using var reader = new FileRelationReader(RunAsync, session.Dialect);
        var query = TestTable.Query(TestTable.Create(LargeFile, "name VARCHAR;id BIGINT", string.Empty));
        for (var offset = 0; offset < Far; offset += Rows)
        {
            await Assert.That(await FirstAsync(query, offset)).IsEqualTo(string.Create(CultureInfo.InvariantCulture, $"name {offset}|{offset}"));
        }

        await Assert.That(await FirstAsync(query, Far - Rows - Rows)).IsEqualTo("name 58000|58000");
        await Assert.That(statements.Count).IsEqualTo(1);
        await Assert.That(await FirstAsync(query, 0)).IsEqualTo("name 0|0");
        await Assert.That(statements.Count).IsEqualTo(statements.LastIndexOf(statements[0]) + 1);
        await Assert.That(await reader.ReadAsync(query, Large, Page, CancellationToken.None)).IsEmpty();
        await Assert.That(await reader.CountAsync(query, CancellationToken.None)).IsEqualTo(Large);
        await Assert.That(statements.Exists(static sql => sql.Contains("COUNT", StringComparison.Ordinal))).IsFalse();
        var sorted = TestTable.Query(query.Table, "-id");
        await Assert.That(await FirstAsync(sorted, Rows)).IsEqualTo("name 98999|98999");
        var before = statements.Count;
        await Assert.That(await FirstAsync(sorted, Rows - Page)).IsEqualTo("name 99099|99099");
        await Assert.That(statements.Count).IsEqualTo(before);

        async Task<string> FirstAsync(TableQuery from, int offset) => TestRows.Text((await reader.ReadAsync(from, offset, Page, CancellationToken.None))[0]);

        ValueTask<ExecutionResult> RunAsync(string sql, CancellationToken cancellationToken)
        {
            statements.Add(sql);
            return session.ExecuteAsync(sql, cancellationToken);
        }
    }

    /// <summary>A cancelled file page keeps the pass, and the next page continues it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FilePassSurvivesCancellation()
    {
        var gate = new Gate();
        var started = 0;
        var reader = new FileRelationReader(
            (_, _) =>
            {
                started++;
                var names = new ColumnNames();
                names.Set(["id"]);
                return ValueTask.FromResult<ExecutionResult>(new(new(names, NumbersAsync()), 0, 1));
            },
            SqlDialects.Native);
        var query = TestTable.Query(TestTable.Create("slow", "id INTEGER", string.Empty));
        await Assert.That((await reader.ReadAsync(query, 0, Page, CancellationToken.None)).Length).IsEqualTo(Page);
        using var stop = new CancellationTokenSource();
        var waiting = reader.ReadAsync(query, Page, Page, stop.Token).AsTask();
        await stop.CancelAsync();
        await Assert.That(async () => await waiting).Throws<OperationCanceledException>();
        gate.Open();
        await Assert.That((await reader.ReadAsync(query, Page, Page, CancellationToken.None))[0][0]).IsEqualTo(Page);
        await Assert.That(started).IsEqualTo(1);
        await reader.DisposeAsync();
        await Assert.That(async () => await reader.ReadAsync(query, 0, 1, CancellationToken.None)).Throws<ObjectDisposedException>();

        async IAsyncEnumerable<object?[]> NumbersAsync()
        {
            for (var id = 0; id < Rows; id++)
            {
                await (id == Page ? gate.Opened : Task.CompletedTask);
                yield return [id];
            }
        }
    }
}
