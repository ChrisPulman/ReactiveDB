// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises explicit DEFAULT values in SQL insertions.</summary>
public sealed class SqlInsertDefaultTests
{
    /// <summary>Shared generated key sequence.</summary>
    private const string CreateSequence = "CREATE SEQUENCE ids START 10 INCREMENT 2";

    /// <summary>Output identifier.</summary>
    private const string Id = "id";

    /// <summary>Output label.</summary>
    private const string Label = "label";

    /// <summary>Output quantity.</summary>
    private const string Quantity = "quantity";

    /// <summary>First generated key.</summary>
    private const long First = 10;

    /// <summary>Second generated key.</summary>
    private const long Second = 12;

    /// <summary>Third generated key.</summary>
    private const long Third = 14;

    /// <summary>Uses defaults against their target columns, including reordered columns and generated keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PerFieldDefaults()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateSequence, token);
        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE products (id BIGINT PRIMARY KEY DEFAULT nextval('ids'), label TEXT DEFAULT 'unnamed', quantity INT DEFAULT 7)",
            token);
        var rows = await db.ExecuteReturningAsync(
            "INSERT INTO products (quantity, label, id) VALUES (DEFAULT, 'DEFAULT', DEFAULT), (NULL, DEFAULT, DEFAULT), (3, NULL, DEFAULT) RETURNING id, label, quantity",
            token);
        const int count = 3;
        const int defaultQuantity = 7;
        await Assert.That(rows.Count).IsEqualTo(count);
        await Assert.That(rows[0][Id]).IsEqualTo(First);
        await Assert.That(rows[0][Label]).IsEqualTo("DEFAULT");
        await Assert.That(rows[0][Quantity]).IsEqualTo(defaultQuantity);
        await Assert.That(rows[1][Id]).IsEqualTo(Second);
        await Assert.That(rows[1][Label]).IsEqualTo("unnamed");
        await Assert.That(rows[1][Quantity]).IsNull();
        await Assert.That(rows[2][Id]).IsEqualTo(Third);
        await Assert.That(rows[2][Label]).IsNull();
        await Assert.That(rows[2][Quantity]).IsEqualTo(count);
    }

    /// <summary>Uses null for a column without a declared default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UndeclaredDefaultIsNull()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE notes (id INT PRIMARY KEY, label TEXT)", token);
        var rows = await db.ExecuteReturningAsync("INSERT INTO notes VALUES (1, DEFAULT) RETURNING label", token);
        await Assert.That(rows[0][Label]).IsNull();
    }

    /// <summary>Rejects DEFAULT in an independent VALUES query without a destination column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultRequiresAnInsertTarget()
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql("VALUES (DEFAULT)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>A caught constraint failure rolls back sequence consumption for every row in the statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedInsertRestoresGeneratedValues()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateSequence, token);
        _ = await db.ExecuteSqlAsync(
            "CREATE TABLE checked_items (id BIGINT PRIMARY KEY DEFAULT nextval('ids'), quantity INT CHECK (quantity > 0))",
            token);
        _ = await db.WriteAsync(
            static async (tx, cancellation) =>
            {
                await Assert.That(async () => await tx.ExecuteSqlAsync(
                    "INSERT INTO checked_items VALUES (DEFAULT, 1), (DEFAULT, -1)",
                    cancellation)).Throws<InvalidOperationException>();
                var rows = await tx.ExecuteReturningAsync("INSERT INTO checked_items VALUES (DEFAULT, 1) RETURNING id", cancellation);
                await Assert.That(rows[0][Id]).IsEqualTo(First);
            },
            token);
        var stored = await db.Current.QuerySql("SELECT id FROM checked_items", token).ToArrayAsync(token);
        await Assert.That(stored.Length).IsEqualTo(1);
        await Assert.That(stored[0][Id]).IsEqualTo(First);
    }
}
