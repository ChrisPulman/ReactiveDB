// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list inference and validation across SQL writes and typed sources.</summary>
public sealed class ListTableTests
{
    /// <summary>First depth beyond the persistent list limit.</summary>
    private const int Excessive = 33;

    /// <summary>Checks the schema and values derived from list aggregation and nested literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreateFromLists()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE grouped AS SELECT LIST(i) AS numbers FROM range(2) t(i)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE nested AS SELECT [[],[1,2.25]] AS amounts, [] AS empty_items", token);
        var row = await db.Current.QuerySql("SELECT numbers[2] AS n FROM grouped", token).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(1L);
        const string columnType = "column_type";
        var info = await db.Current.QuerySql("DESCRIBE grouped", token).SingleAsync();
        await Assert.That(info[columnType]).IsEqualTo("BIGINT[]");
        var fields = await db.Current.QuerySql("DESCRIBE nested", token).ToArrayAsync();
        await Assert.That(fields[0][columnType]).IsEqualTo("DECIMAL(28,2)[][]");
        await Assert.That(fields[1][columnType]).IsEqualTo("INTEGER[]");
        const decimal amount = 2.25M;
        var saved = await db.Current.QuerySql("SELECT amounts[2][2] AS amount FROM nested", token).SingleAsync();
        await Assert.That(saved["amount"]).IsEqualTo(amount);
    }

    /// <summary>Preserves default expressions across changes to the element type and column name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListDefaults()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, tags VARCHAR[] DEFAULT ['a, b', ']', NULL] NOT NULL, amounts INT[][] DEFAULT [[]])", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t (id) VALUES (1)", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t ALTER COLUMN amounts TYPE BIGINT[][]", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t ALTER COLUMN amounts SET DEFAULT [[1]]", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t RENAME COLUMN tags TO labels", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t (id) VALUES (2)", token);
        var rows = await db.Current.QuerySql("SELECT labels[2] AS tag, amounts[1][1] AS n FROM t ORDER BY id", token).ToArrayAsync();
        await Assert.That(rows[0]["n"]).IsNull();
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1]["tag"]).IsEqualTo("]");
    }

    /// <summary>Checks that an invalid element rolls back the whole statement.</summary>
    /// <param name="value">List expression with an invalid shape or value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1")]
    [Arguments("[[2]]")]
    [Arguments("[1,'bad']")]
    public async Task InvalidInsert(string value)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (samples INT[] NOT NULL)", CancellationToken.None);
        var before = db.Current;
        var sql = $"INSERT INTO readings VALUES ([1]),({value})";
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Bounds inferred and explicitly declared dimensions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaximumNesting()
    {
        var db = new Database();
        var brackets = string.Concat(Enumerable.Repeat("[]", Excessive));
        var literal = $"{new string('[', Excessive)}1{new string(']', Excessive)}";
        var typed = $"CREATE TABLE t (n INTEGER{brackets})";
        var inferred = $"CREATE TABLE t AS SELECT {literal} AS n";
        await Assert.That(async () => await db.ExecuteSqlAsync(typed, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync(inferred, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Copies mapped binary values by value and rejects unsupported dynamic storage types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MappedBlob()
    {
        var db = new Database();
        var bytes = new byte[1];
        var definition = new TableDefinition<int, int>("rawdata", static id => id)
            .WithColumn("payload", _ => bytes)
            .WithColumn("unsupported", static _ => TimeSpan.Zero);
        _ = await db.WriteAsync(
            async (tx, token) =>
            {
                _ = await tx.Create(definition).InsertAsync([1], token);
            },
            CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT TRY_CAST(payload AS INTEGER[]) AS vals FROM rawdata", CancellationToken.None).SingleAsync();
        await Assert.That(row["vals"]).IsNull();
        const string copy = "CREATE TABLE copy AS SELECT payload FROM rawdata";
        _ = await db.ExecuteSqlAsync(copy, CancellationToken.None);
        bytes[0] = 1;
        var saved = await db.Current.QuerySql("SELECT payload FROM copy", CancellationToken.None).SingleAsync();
        var blob = (Blob)saved["payload"]!;
        await Assert.That(blob.Bytes[0]).IsEqualTo((byte)0);
        const string invalid = "CREATE TABLE unknowns AS SELECT unsupported FROM rawdata";
        await Assert.That(async () => await db.ExecuteSqlAsync(invalid, CancellationToken.None)).Throws<FormatException>();
    }
}
