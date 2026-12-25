// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Features.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks which statements and names can be shared, and that a test keeps the data.</summary>
public sealed class LinkCheckTests
{
    /// <summary>Script of the shared table.</summary>
    private const string Items = "CREATE TABLE items (id INTEGER, name VARCHAR); INSERT INTO items VALUES (1, 'Pen'), (2, 'Ink'), (3, 'Cap');";

    /// <summary>Counts the rows of the shared table.</summary>
    private const string Count = "SELECT count(*) FROM items";

    /// <summary>Number of rows in the shared table.</summary>
    private const long Rows = 3;

    /// <summary>Longest wait for a suggested name.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>A command cannot end the transaction in which it is tested and run.</summary>
    /// <param name="sql">Command.</param>
    /// <param name="isAccepted">Whether it can be shared.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DELETE FROM items; COMMIT", false)]
    [Arguments("ROLLBACK; DELETE FROM items", false)]
    [Arguments("BEGIN; DELETE FROM items", false)]
    [Arguments("BEGIN; COMMIT; DELETE FROM items; COMMIT", false)]
    [Arguments("BEGIN; DELETE FROM items; ROLLBACK", false)]
    [Arguments("COMMIT", false)]
    [Arguments("BEGIN", false)]
    [Arguments("BEGIN; DELETE FROM items; COMMIT;", true)]
    [Arguments("START TRANSACTION; DELETE FROM items; END", true)]
    [Arguments("DELETE FROM items; DELETE FROM items", true)]
    [Arguments("DELETE FROM items", true)]
    public async Task AcceptsOnlyCompleteTransactions(string sql, bool isAccepted) => await Assert.That(LinkCheck.Sql(sql, true) is null).IsEqualTo(isAccepted);

    /// <summary>A test counts the changed rows and never keeps a change, even when the command tries to.</summary>
    /// <param name="sql">Command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DELETE FROM items; COMMIT")]
    [Arguments("DELETE FROM items; COMMIT; BEGIN; DELETE FROM items")]
    [Arguments("BEGIN; COMMIT; DELETE FROM items; COMMIT")]
    [Arguments("ROLLBACK; DELETE FROM items")]
    public async Task TestKeepsEveryRow(string sql)
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Items, CancellationToken.None);
        await Assert.That(() => LinkRunner.TryAsync(session, sql, CancellationToken.None)).ThrowsException();
        await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo($"{Rows}");
    }

    /// <summary>Every table gets a name that clients can ask for, also when it has a reserved name.</summary>
    /// <param name="table">Table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("reactivedb")]
    [Arguments("ReactiveDB")]
    [Arguments("___")]
    [Arguments("a b")]
    [Arguments("1st")]
    public async Task SuggestsAllowedNames(string table)
    {
        var name = await Task.Run(() => LinkCheck.Suggest(table, [])).WaitAsync(Limit);
        await Assert.That(LinkCheck.Name(name, null, [])).IsNull();
    }

    /// <summary>Tables can be shared whose names are key words of SQL, very long, or in another schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesEveryTable()
    {
        const int tables = 4;
        const string script = """
            CREATE TABLE order (select INTEGER, group VARCHAR);
            CREATE TABLE a_very_long_table_name_that_goes_on_and_on_and_on_and_on_and_on_and_on_until_it_is_longer (id INTEGER);
            CREATE SCHEMA sales;
            CREATE TABLE sales.user (id INTEGER);
            CREATE VIEW everything AS SELECT * FROM order;
            """;
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        var found = await ShareTables.ReadAsync(session, CancellationToken.None);
        await Assert.That(found.Count).IsEqualTo(tables);
        foreach (var (name, table) in found)
        {
            var columns = await LinkCheck.ColumnsAsync(session, session.SelectSql(table).TrimEnd().TrimEnd(';'), CancellationToken.None);
            await Assert.That(columns.Count).IsGreaterThan(0).Because(name);
        }
    }

    /// <summary>A comment at the end of a query does not hide what is added to find its types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesQueriesWithComments()
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync($"{Items} CREATE VIEW days AS SELECT id, date_trunc('month', DATE '2026-01-31') AS month FROM items;", CancellationToken.None);
        var columns = await LinkCheck.ColumnsAsync(session, "SELECT month FROM days -- one for each item", CancellationToken.None);
        await Assert.That(columns.Count).IsEqualTo(1);
        await Assert.That(columns[0].Type).IsNotEmpty();
    }
}
