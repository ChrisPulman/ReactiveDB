// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks that the values of an answer arrive complete and with their types.</summary>
public sealed class LinkAnswerTests
{
    /// <summary>Name of the shared query.</summary>
    private const string Name = "values";

    /// <summary>Numbers keep the type of their column, so that whole values do not turn a column with prices into integers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsNumberTypes()
    {
        const string sql = "SELECT 2::DOUBLE AS price, 3::DECIMAL(10, 0) AS amount, 4::INTEGER AS id, 1.5::FLOAT AS factor, 5::HUGEINT AS large";
        var row = await FirstAsync(sql);
        await Assert.That(string.Join(' ', Array.ConvertAll(row, static value => value!.GetType().Name))).IsEqualTo("Double Decimal Int64 Single Int128");
    }

    /// <summary>Calculated columns of a view have no declared type, and their numbers keep it as well.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsNumberTypesOfViews()
    {
        const string script = "CREATE TABLE items (id INTEGER, price DOUBLE); INSERT INTO items VALUES (1, 2); CREATE VIEW prices AS SELECT id + 1 AS id, price * 2 AS price FROM items;";
        var row = await FirstAsync("SELECT * FROM prices", script);
        await Assert.That(row[1]).IsTypeOf<double>();
    }

    /// <summary>Texts in other alphabets need no more space than in the database, so that an answer holds as many rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SendsOtherAlphabets()
    {
        const int rows = 4000;
        const string text = "SELECT repeat('Größe Ж 数', 10) AS text FROM range(4000)";
        await using var session = SourceFactory.CreateMemory(1);
        var answer = await LinkRunner.RunAsync(session, new(Name, text, false) { Rows = rows }, CancellationToken.None);
        await Assert.That(answer.Rows).IsEqualTo(rows);
    }

    /// <summary>A database with many wide tables still lists its operations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsManyWideTables()
    {
        const int operations = 60;
        const int width = 1000;
        var columns = Array.ConvertAll([.. Enumerable.Range(0, width)], static index => new SharedColumn($"a_column_with_number_{index}", "VARCHAR"));
        var shared = Array.ConvertAll([.. Enumerable.Range(0, operations)], index => new SharedOperation($"table{index}.list", "SELECT 1 AS n", false) { Columns = columns });
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (_, identity) = fixture.Invite("Ada");
        fixture.Update(shared);
        await using var session = await fixture.ConnectAsync(identity);
        await Assert.That((await SessionReader.ItemsAsync(session, null)).Count).IsEqualTo(operations);
        await Assert.That(await SessionReader.TextAsync(session, shared[^1].Name)).IsEqualTo("1");
    }

    /// <summary>Runs a query on the server and reads its answer like a client.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="script">Script that prepares the database.</param>
    /// <returns>The first row.</returns>
    private static async Task<object?[]> FirstAsync(string sql, string script = "SELECT 1")
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        var columns = await LinkCheck.ColumnsAsync(session, sql, CancellationToken.None);
        var answer = await LinkRunner.RunAsync(session, new(Name, sql, false), CancellationToken.None);
        return await LinkResponse.Read(Name, answer.Data.ToArray(), columns, CancellationToken.None).Rows!.Rows.FirstAsync();
    }
}
