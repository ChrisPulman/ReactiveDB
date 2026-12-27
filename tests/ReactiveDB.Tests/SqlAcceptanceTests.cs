// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks specification examples across binding, execution and diagnostics.</summary>
public sealed class SqlAcceptanceTests
{
    /// <summary>SEC-02 keeps parameter text out of the command stream and logs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParameterTextStaysPrivate()
    {
        const string marker = "private_marker";
        const string value = $"{marker}'); DELETE FROM items; --\n/* $1 */ ?";
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (name VARCHAR)", default);
        _ = await db.ExecuteSqlAsync("SET enable_logging=true", default);
        var insert = SqlParameters.Prepare("INSERT INTO items VALUES (?)");
        await Assert.That(await insert.Bind(value).ExecuteAsync(db)).IsEqualTo(1L);
        await Assert.That(() => insert.Bind(value, value)).Throws<ArgumentException>();
        var row = await db.Current.QuerySql("SELECT name FROM items", default).SingleAsync();
        await Assert.That(row["name"]).IsEqualTo(value);
        var logs = await db.Current.QuerySql("SELECT * FROM reactivedb_logs()", default).ToArrayAsync();
        await Assert.That(logs).IsNotEmpty();
        foreach (var entry in logs)
        {
            await Assert.That(string.Join(",", entry.Values)).DoesNotContain(marker);
        }
    }

    /// <summary>TYPES-06 promotes mixed signed and unsigned list types across empty set branches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyListBranches()
    {
        const string query = "SELECT [1::BIGINT] AS v WHERE false UNION ALL SELECT [1::UBIGINT] WHERE false";
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql($"DESCRIBE {query}", default).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo("HUGEINT[]");
        await Assert.That(async () => await snapshot.QuerySql("SELECT CAST(['bad'] AS HUGEINT[])", default).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>TYPES-11 reports the failed element only for the strict form.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidListChild()
    {
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql("SELECT TRY_CAST(['1','bad'] AS INTEGER[]) AS v", default).SingleAsync();
        await Assert.That(row["v"]).IsNull();
        await Assert.That(async () => await snapshot.QuerySql("SELECT CAST(['1','bad'] AS INTEGER[])", default).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert list element at $[2].");
    }

    /// <summary>EXTRA-01 and EXTRA-02 distinguish scalar offsets from bit positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CharacterAndBitPositions()
    {
        const long distance = 2;
        const int position = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT levenshtein('ab','ba'), damerau_levenshtein('ab','ba'), levenshtein('😀','😃')",
            [[distance, 1L, 1L]]);
        await GroupingAssertions.CheckAsync(
            "SELECT set_bit('001',0,1), bit_position('01', set_bit('001',0,1))",
            [[BitString.Parse("101"), position]]);
        var snapshot = new Database().Current;
        await Assert.That(async () => await snapshot.QuerySql("SELECT get_bit('101',3)", default).SingleAsync()).Throws<FormatException>();
        await Assert.That(async () => await snapshot.QuerySql("SELECT levenshtein(1,'a')", default).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>SEC-03 aborts a write on join exhaustion and immediately reuses the database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinFailureRollsBack()
    {
        const int budget = 32;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", default);
        using var account = new SqlQueryResources(budget, long.MaxValue);
        using var scope = new SqlStatementLimits.AccountScope(account);
        var error = await Assert.That(async () => await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);
                _ = await tx.ExecuteSqlAsync("SET query_memory_bytes = 32", token);
                const string sql = "SELECT COUNT(*) AS n FROM (VALUES (1),(1)) a(x) JOIN (VALUES (1),(1),(1)) b(y) ON a.x=b.y";
                _ = await tx.QuerySql(sql, token).ToArrayAsync(token);
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_memory_bytes");
        await SqlSpillFixture.ReleasedAsync(account);
        await Assert.That(await db.Current.QuerySql("SELECT id FROM items", default).ToArrayAsync()).IsEmpty();
    }

    /// <summary>STRINGS-16 distinguishes a separator argument from the trim flag.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilenameOverloads()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT parse_filename('/a/b.txt',true,'forward_slash'), parse_dirpath('/a/b.txt','forward_slash'), parse_filename('/a/','forward_slash')",
            [["b", "/a", string.Empty]]);
        var snapshot = new Database().Current;
        await Assert.That(async () => await snapshot.QuerySql("SELECT parse_filename('/a/',true,'forward_slash',false)", default).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>TYPES-05 describes the empty projection without reading a result row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyDecimalDeclaration()
    {
        const string query = "SELECT CAST(NULL AS DECIMAL(38,12)) AS v WHERE FALSE";
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql($"DESCRIBE {query}", default).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo("DECIMAL(38,12)");
        await Assert.That(await snapshot.QuerySql(query, default).ToArrayAsync()).IsEmpty();
        await Assert.That(async () => await snapshot.QuerySql("SELECT CAST(1 AS DECIMAL(2,3))", default).SingleAsync()).Throws<FormatException>();
    }
}
