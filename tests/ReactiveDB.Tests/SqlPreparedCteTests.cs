// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks parameter ordering and snapshot binding for prepared common table expressions.</summary>
public sealed class SqlPreparedCteTests
{
    /// <summary>Template covering placeholders inside and outside a CTE.</summary>
    private const string Query = "WITH chosen AS (SELECT id FROM items WHERE id >= ?) SELECT id + ? AS result FROM chosen WHERE id <= ? ORDER BY id DESC";

    /// <summary>Initial data setup.</summary>
    private const string Schema = "CREATE TABLE items (id INTEGER)";

    /// <summary>Result column name.</summary>
    private const string Result = "result";

    /// <summary>First selected value after adding the outer offset.</summary>
    private const int Expected = 13;

    /// <summary>Outer arithmetic parameter.</summary>
    private const int Offset = 10;

    /// <summary>Upper range bound.</summary>
    private const int Upper = 3;

    /// <summary>Lower range bound.</summary>
    private const int Lower = 2;

    /// <summary>C# binding assigns positional values in lexical order across CTE and outer query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParameterApiPreservesCteAndOuterOrder()
    {
        var db = await CreateAsync();
        var prepared = SqlParameters.Prepare(Query);
        var rows = await prepared.Bind(Lower, Offset, Upper).Query(db.Current, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Lower);
        await Assert.That(Convert.ToInt32(rows[0][Result])).IsEqualTo(Expected);
        await Assert.That(Convert.ToInt32(rows[1][Result])).IsEqualTo(Offset + Lower);
    }

    /// <summary>SQL PREPARE and EXECUTE expose the same ordered parameter behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlPrepareExecutesWithCteParameters()
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync($"PREPARE cte_query AS {Query}", CancellationToken.None);
        var rows = await db.Current.QuerySql("EXECUTE cte_query(2, 10, 3)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Lower);
        await Assert.That(Convert.ToInt32(rows[0][Result])).IsEqualTo(Expected);
        await Assert.That(Convert.ToInt32(rows[1][Result])).IsEqualTo(Offset + Lower);
    }

    /// <summary>A prepared read uses the supplied immutable snapshot rather than a newer catalog state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParameterApiUsesSuppliedSnapshot()
    {
        var db = await CreateAsync();
        var snapshot = db.Current;
        var statement = SqlParameters.Prepare("WITH chosen AS (SELECT id FROM items WHERE id >= ?) SELECT id FROM chosen ORDER BY id");
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (4)", CancellationToken.None);
        var previous = await statement.Bind(Upper).Query(snapshot, CancellationToken.None).ToArrayAsync();
        var current = await statement.Bind(Upper).Query(db.Current, CancellationToken.None).ToArrayAsync();
        await Assert.That(previous.Length).IsEqualTo(1);
        await Assert.That(current.Length).IsEqualTo(Lower);
    }

    /// <summary>Preparation rejects a second statement and both binding surfaces reject missing arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleStatementsAndWrongArgumentsAreRejected()
    {
        await Assert.That(static () => SqlParameters.Prepare("WITH c AS (SELECT ? AS id) SELECT id FROM c; SELECT 1"))
            .Throws<FormatException>();
        var prepared = SqlParameters.Prepare(Query);
        await Assert.That(() => prepared.Bind(Lower, Offset)).Throws<ArgumentException>();
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync($"PREPARE cte_bad_args AS {Query}", CancellationToken.None);
        await Assert.That(async () => await db.Current.QuerySql("EXECUTE cte_bad_args(2, 10)", CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentException>();
        await Assert.That(async () => await db.Current.QuerySql("EXECUTE cte_bad_args(2, 10, 3, 4)", CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentException>();
    }

    /// <summary>Creates deterministic ordered input.</summary>
    /// <returns>Database containing three input records.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1), (2), (3)", CancellationToken.None);
        return db;
    }
}
