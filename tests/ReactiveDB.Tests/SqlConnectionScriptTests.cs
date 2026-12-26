// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ordered SQL script criteria and parse boundaries.</summary>
public sealed class SqlConnectionScriptTests
{
    /// <summary>Expected pair length or second ordinal.</summary>
    private const int Pair = 2;

    /// <summary>SQLFRONT-11 resolves registrations in statement order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PreparedLifecycle()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        var results = await connection.ExecuteScriptAsync("PREPARE p(INTEGER) AS SELECT $1 + $1 AS x; EXECUTE p(21); DEALLOCATE PREPARE p;", token);
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].StatementOrdinal).IsEqualTo(Pair);
        await Assert.That(results[0].Rows[0]["x"]?.ToString()).IsEqualTo("42");
        var error = await Assert.That(async () => await connection.ExecuteScriptAsync("EXECUTE p(1)", token)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("Unknown prepared statement");
    }

    /// <summary>SQLFRONT-13 materializes both values before returning.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task VariableReset()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        var results = await connection.ExecuteScriptAsync("SET VARIABLE n = 7; SELECT getvariable('n') AS x; RESET VARIABLE n; SELECT getvariable('n') AS x;", token);
        await Assert.That(results.Count).IsEqualTo(Pair);
        await Assert.That(results[0].Rows[0]["x"]?.ToString()).IsEqualTo("7");
        await Assert.That(results[1].Rows[0]["x"]).IsNull();
        await Assert.That(async () => await connection.ExecuteScriptAsync("SELECT getvariable(1)", token)).Throws<FormatException>();
    }

    /// <summary>SQLFRONT-14 preserves quoted separators and ignores empty statements.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedQueries()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        var results = await connection.ExecuteScriptAsync("SELECT ';' AS x; SELECT 2 AS y;;", token);
        await Assert.That(results.Count).IsEqualTo(Pair);
        await Assert.That(results[0].Rows[0]["x"]).IsEqualTo(";");
        await Assert.That(results[1].Rows[0]["y"]?.ToString()).IsEqualTo("2");
        var error = await Assert.That(async () => await connection.ExecuteScriptAsync("SELECT 1; SELECT (", token)).Throws<FormatException>();
        await Assert.That(SqlDiagnostic.Get(error!)!.StatementOrdinal).IsEqualTo(Pair);
    }

    /// <summary>No mutation or session side effect precedes a syntax failure.</summary>
    /// <param name="tail">Malformed final statement.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT (")]
    [Arguments("SELECT )")]
    [Arguments("SELECT [1)")]
    [Arguments("SELECT FROM t")]
    [Arguments("SELECT 1 +")]
    [Arguments("SELECT 1 + * 2")]
    [Arguments("VALUES")]
    [Arguments("VALUES bad")]
    [Arguments("INSERT INTO t VALUES")]
    [Arguments("SELECT 1, ,2")]
    [Arguments("SELECT 1 FROM")]
    [Arguments("INVALID")]
    [Arguments("INSERT INTO")]
    [Arguments("EXECUTE")]
    [Arguments("SET VARIABLE n")]
    [Arguments("WITH broken")]
    [Arguments("BEGIN invalid")]
    public async Task ParseBeforeEffects(string tail)
    {
        var token = CancellationToken.None;
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        var text = $"SET VARIABLE n = 7; CREATE TABLE probe (id INT); /* ; */ {tail}";
        await Assert.That(async () => await connection.ExecuteScriptAsync(text, token)).Throws<FormatException>();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT getvariable('n')")).IsEqualTo("NULL");
    }

    /// <summary>Legacy atomic batches also parse before session commands.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AtomicBatchPreflight()
    {
        var database = new Database();
        await Assert.That(async () => await database.ExecuteBatchAsync("SET VARIABLE n = 9; INSERT INTO t VALUES (1 + )", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT getvariable('n')")).IsEqualTo("NULL");
    }

    /// <summary>Catalog binding is sequential and autocommit stops on the first execution failure.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SequentialBinding()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        var results = await connection.ExecuteScriptAsync(
            "CREATE TABLE t (id BIGINT PRIMARY KEY); SELECT * FROM t; INSERT INTO t VALUES (1) RETURNING id; SELECT * FROM t",
            token);
        await Assert.That(results[0].Rows.Count).IsEqualTo(0);
        await Assert.That(results[1].Rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(results[2].Rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(async () => await connection.ExecuteScriptAsync("INSERT INTO t VALUES (2); INSERT INTO t VALUES (1); DELETE FROM t", token)).Throws<InvalidOperationException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT id FROM t ORDER BY id")).IsEqualTo("1;2");
    }

    /// <summary>CTE bodies and typed prepared writes use their own result channels.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PreparedMutationAndCte()
    {
        await using var connection = new DatabaseConnection(new Database());
        var results = await connection.ExecuteScriptAsync(
            "CREATE TABLE t AS SELECT 1 AS id; PREPARE add_row AS INSERT INTO t VALUES ($1); EXECUTE add_row(2); WITH a AS (SELECT * FROM t), b AS (SELECT * FROM a) SELECT id FROM b ORDER BY id",
            CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Rows.Count).IsEqualTo(Pair);
    }

    /// <summary>Resolution failures preserve the private catalog and permit corrected commands.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BindingFailureKeepsFrame()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(async () => await connection.ExecuteScriptAsync("EXECUTE missing(1)", token)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteScriptAsync("BEGIN; CREATE TABLE t (id INT); PREPARE ins AS INSERT INTO t VALUES ($1)", token);
        await Assert.That(async () => await connection.ExecuteSqlAsync("EXECUTE ins()", token)).Throws<ArgumentException>();
        _ = await connection.ExecuteScriptAsync("EXECUTE ins(1); CREATE MACRO rows_of(x) AS TABLE SELECT x AS v", token);
        await Assert.That(async () => await connection.ExecuteSqlAsync("rows_of(1)", token)).Throws<FormatException>();
        await Assert.That((await connection.QuerySql("SELECT id FROM t", token).FirstAsync())["id"]).IsEqualTo(1);
        _ = await connection.ExecuteSqlAsync("COMMIT", token);
    }

    /// <summary>Parsing a file operation does not attempt to read an external file.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TransferPreflight()
    {
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(async () => await connection.ExecuteScriptAsync("COPY t FROM 'not-present.csv'; SELECT (", CancellationToken.None)).Throws<FormatException>();
    }
}
