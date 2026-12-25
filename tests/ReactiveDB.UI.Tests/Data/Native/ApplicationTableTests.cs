// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Checks files whose tables were created by a .NET application.</summary>
public sealed class ApplicationTableTests
{
    /// <summary>Table of the application.</summary>
    private const string Table = "orders";

    /// <summary>Field that identifies an order.</summary>
    private const string Key = "Id";

    /// <summary>Orders after the changes of the application.</summary>
    private const string Orders = "1|East|13;3|East|10";

    /// <summary>Reads every order.</summary>
    private const string Query = "SELECT id, region, total FROM orders ORDER BY id";

    /// <summary>Orders stored first.</summary>
    private static readonly Order[] Rows = [new(1, "East", 12, ["a"]), new(2, "West", 8, null), new(3, "East", 10, null)];

    /// <summary>Single values stored first.</summary>
    private static readonly int[] Numbers = [1, 2, 3];

    /// <summary>Definition used by the application.</summary>
    private static readonly TableDefinition<int, Order> OrderTable = new TableDefinition<int, Order>(Table, static row => row.Id)
        .WithKeyColumn("id", static row => row.Id)
        .WithColumn("region", static row => row.Region)
        .WithColumn("amount", static row => row.Total)
        .WithRowFactory(static values => new((int)values["id"]!, (string)values["region"]!, (decimal)values["amount"]!, null));

    /// <summary>Table of single values used by the application.</summary>
    private static readonly TableDefinition<int, int> NumberTable = new TableDefinition<int, int>("numbers", static row => row).WithKeyColumn("n", static row => row);

    /// <summary>The key is asked for, repeated when it is not unique, and later changes in the log are applied to the right rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AsksForKey()
    {
        using var directory = new TemporaryDirectory();
        var path = await CreateAsync(directory);
        var questions = new List<UnknownTable>();
        await using var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { AskKey = AskAsync }, CancellationToken.None);
        await Assert.That(questions[0].Name).IsEqualTo(Table);
        await Assert.That(string.Join(',', questions[0].Fields)).IsEqualTo("Id,Region,Total,Tags");
        await Assert.That(questions[0].Suggested).IsEqualTo(Key);
        await Assert.That(questions[0].Problem).IsNull();
        await Assert.That(questions[^1].Problem).IsNotNull();
        await Assert.That(session.Store.ApplicationTables).Contains(new ApplicationTable(Table, Key));
        await Assert.That(await SessionReader.TextAsync(session, Query)).IsEqualTo(Orders);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT value FROM numbers ORDER BY value")).IsEqualTo("1;2;3");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT s.v, o.total FROM s JOIN orders o ON o.id = s.id")).IsEqualTo("x|13");

        Task<string?> AskAsync(UnknownTable table, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            questions.Add(table);
            return Task.FromResult<string?>(questions.Count == 1 ? "Region" : Key);
        }
    }

    /// <summary>Application tables are marked and read-only, while ordinary tables in the same file can change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProtectsApplicationTables()
    {
        using var directory = new TemporaryDirectory();
        var path = await CreateAsync(directory);
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions(), CancellationToken.None))
        {
            var items = await SessionReader.ItemsAsync(session, (await SessionReader.ItemsAsync(session, null))["main"]);
            await Assert.That(items[Table].Detail).IsEqualTo("Application table");
            await Assert.That(items[Table].IsReadOnly).IsTrue();
            await Assert.That(items["s"].IsReadOnly).IsFalse();
            foreach (var sql in new[] { "DELETE FROM orders", "UPDATE main.orders SET total = 0", "BEGIN; DROP TABLE orders; COMMIT", "PREPARE w AS DELETE FROM numbers" })
            {
                await Assert.That(() => session.ExecuteAsync(sql, CancellationToken.None).AsTask()).Throws<InvalidOperationException>().WithMessageContaining(".NET application");
            }

            await Assert.That(await SessionReader.TextAsync(session, "INSERT INTO s SELECT id + 10, region FROM orders")).IsEqualTo("affected 2");
            await NativeMaintenance.CheckpointAsync(session.Store, null, CancellationToken.None);
        }

        await using var file = await DatabaseFile.OpenAsync(path, Schema(), CancellationToken.None);
        await Assert.That(file.Current.Open(OrderTable).Current.Rows.Count).IsEqualTo(Orders.Split(';').Length);
    }

    /// <summary>A closed file is verified, backed up and restored without asking anything.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaintainsApplicationTables()
    {
        using var directory = new TemporaryDirectory();
        var path = await CreateAsync(directory);
        var report = await NativeMaintenance.VerifyAsync(path, null, CancellationToken.None);
        await Assert.That(report.Tables[0]).IsEqualTo(new("main", "numbers", Numbers.Length));
        await Assert.That(report.Rows).IsEqualTo(Numbers.Length + Rows.Length);
        var backup = directory.File("copy.dbrx.gz");
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions(), CancellationToken.None))
        {
            await NativeMaintenance.BackUpAsync(session.Store, backup, null, CancellationToken.None);
        }

        var restored = directory.File("restored.dbrx");
        await NativeMaintenance.RestoreAsync(backup, restored, null, CancellationToken.None);
        await using var copy = await SourceFactory.OpenDatabaseAsync(restored, new NativeOpenOptions(), CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(copy, Query)).IsEqualTo(Orders);
    }

    /// <summary>Creates the schema of the application.</summary>
    /// <returns>The schema.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DatabaseSchema Schema() => new DatabaseSchema().Register(OrderTable, OrderJson.Default.OrderArray).Register(NumberTable, OrderJson.Default.Int32Array);

    /// <summary>Creates a file as an application would, leaving an update and a deletion in the change log.</summary>
    /// <param name="directory">Its directory.</param>
    /// <returns>Its path.</returns>
    private static async Task<string> CreateAsync(TemporaryDirectory directory)
    {
        var path = directory.File("application.dbrx");
        await using var file = await DatabaseFile.OpenAsync(path, Schema(), CancellationToken.None);
        _ = await file.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Create(OrderTable).InsertAsync(Rows, token);
                _ = await transaction.Create(NumberTable).InsertAsync(Numbers, token);
            },
            CancellationToken.None);
        foreach (var sql in new[]
                 {
                     "CREATE TABLE s (id INTEGER PRIMARY KEY, v VARCHAR)", "INSERT INTO s VALUES (1, 'x')", "UPDATE orders SET amount = amount + 1 WHERE id = 1",
                     "DELETE FROM orders WHERE id = 2",
                 })
        {
            _ = await file.ExecuteSqlAsync(sql, CancellationToken.None);
        }

        return path;
    }
}
