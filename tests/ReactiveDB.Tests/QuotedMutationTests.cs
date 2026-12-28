// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Preserves quoted reserved names throughout mutation binding.</summary>
public sealed class QuotedMutationTests
{
    /// <summary>Column under test.</summary>
    private const string ColumnName = "order";

    /// <summary>Reserved primary key and ordinary payload.</summary>
    private const string Create = "CREATE TABLE items (\"order\" INT PRIMARY KEY, amount INT)";

    /// <summary>Replacement key returned by mutations.</summary>
    private const int Two = 2;

    /// <summary>Writes a reserved column through explicit lists, assignments and conflict targets.</summary>
    /// <param name="sql">Mutation using the quoted key.</param>
    /// <param name="expected">Expected stored payload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items (\"order\", amount) VALUES (1, 2)", 2)]
    [Arguments("INSERT INTO items (amount, \"order\") VALUES (2, 1)", 2)]
    [Arguments("INSERT INTO items VALUES (1, 1); UPDATE items SET \"order\" = 2, amount = 2", 2)]
    [Arguments("INSERT INTO items VALUES (1, 1); INSERT INTO items VALUES (1, 2) ON CONFLICT (\"order\") DO UPDATE SET amount = excluded.amount", 2)]
    [Arguments("INSERT INTO items VALUES (1, 1); INSERT INTO items VALUES (1, 2) ON CONFLICT (\"order\") DO NOTHING", 1)]
    [Arguments("INSERT INTO items VALUES (1, 1); INSERT INTO items VALUES (1, 2) ON CONFLICT (\"order\") DO UPDATE SET \"order\" = excluded.\"order\", amount = excluded.amount", 2)]
    public async Task WritesQuotedKey(string sql, int expected)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(Create, token);
        _ = await database.ExecuteBatchAsync(sql, token);

        var row = await database.Current.QuerySql("SELECT amount FROM items", token).SingleAsync(token);
        await Assert.That(row["amount"]).IsEqualTo(expected);
    }

    /// <summary>Returns the written reserved label and its bound value.</summary>
    /// <param name="sql">Mutation with a reserved projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items (\"order\", amount) VALUES (2, 2) RETURNING \"order\"")]
    [Arguments("UPDATE items SET \"order\" = 2 RETURNING \"order\"")]
    [Arguments("INSERT INTO items VALUES (2, 2) RETURNING order")]
    [Arguments("DELETE FROM items RETURNING \"order\" + 1 AS \"order\"")]
    [Arguments("INSERT INTO items VALUES (1, 2) ON CONFLICT (\"order\") DO UPDATE SET \"order\" = 2 RETURNING \"order\"")]
    public async Task ReturnsQuotedKey(string sql)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(Create, token);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1)", token);
        var rows = await database.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(string.Join(',', rows[0].Keys)).IsEqualTo(ColumnName);
        await Assert.That(rows[0][ColumnName]).IsEqualTo(Two);
    }

    /// <summary>Rejects unquoted reserved words and identifies the offending spelling.</summary>
    /// <param name="sql">Mutation with an unquoted reserved column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items (order, amount) VALUES (2, 2) RETURNING *")]
    [Arguments("UPDATE items SET order = 2 RETURNING *")]
    [Arguments("INSERT INTO items VALUES (1, 2) ON CONFLICT (order) DO NOTHING RETURNING *")]
    [Arguments("INSERT INTO items VALUES (1, 2) ON CONFLICT (\"order\") DO UPDATE SET order = 2 RETURNING *")]
    public async Task RejectsUnquotedKey(string sql)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(Create, token);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1)", token);
        var before = database.Current.Version;
        var error = await Assert.That(async () => await database.ExecuteReturningAsync(sql, token)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(ColumnName);
        await Assert.That(error.Message.Contains(SqlQuotedNames.Marker)).IsFalse();
        await Assert.That(database.Current.Version).IsEqualTo(before);
    }
}
