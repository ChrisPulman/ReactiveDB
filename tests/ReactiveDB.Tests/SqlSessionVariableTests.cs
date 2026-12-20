// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed handle variable lifetime and SQL integration.</summary>
public sealed class SqlSessionVariableTests
{
    /// <summary>Stored column name.</summary>
    private const string Label = "label";

    /// <summary>Value kept in the stored row.</summary>
    private const string Persisted = "persisted row";

    /// <summary>Variable shared by the examples.</summary>
    private const string Answer = "answer";

    /// <summary>Projection alias.</summary>
    private const string Value = "value";

    /// <summary>Clear the variable.</summary>
    private const string Reset = "RESET VARIABLE answer";

    /// <summary>Assignments preserve scalar types and can read earlier variables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedAssignmentsAndReset()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET VARIABLE answer = 40 + 2", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET VARIABLE next = getvariable('ANSWER') + 1", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET VARIABLE label = 'hello'", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET VARIABLE flag = TRUE", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET VARIABLE empty = NULL", CancellationToken.None);
        const string sql = "SELECT getvariable('next') AS n, getvariable('label') AS s, getvariable('flag') AS b, getvariable('empty') AS z";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const long expected = 43L;
        await Assert.That(Convert.ToInt64(rows[0]["n"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
        await Assert.That(rows[0]["s"]).IsEqualTo("hello");
        await Assert.That((bool)rows[0]["b"]!).IsTrue();
        await Assert.That(rows[0]["z"]).IsNull();
        _ = await database.ExecuteSqlAsync(Reset, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Reset, CancellationToken.None);
        await Assert.That(await Read(database.Current, Answer)).IsNull();
        await Assert.That(await Read(database.Current, "missing")).IsNull();
    }

    /// <summary>Session changes stay on their handle and survive transaction rollback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsolationAndRollback()
    {
        var first = new Database();
        var second = new Database();
        _ = await first.ExecuteSqlAsync("SET VARIABLE answer = 'before'", CancellationToken.None);
        await Assert.That(await Read(second.Current, Answer)).IsNull();
        await Assert.That(async () => await first.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("SET VARIABLE answer = 'after'", token);
                var rows = await transaction.QuerySql("SELECT getvariable('answer') AS value", token).ToArrayAsync(token);
                await Assert.That(rows[0][Value]).IsEqualTo("after");
                throw new InvalidOperationException("abort");
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await Read(first.Current, Answer)).IsEqualTo("after");
        _ = await first.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync(Reset, token);
            },
            CancellationToken.None);
        await Assert.That(await Read(first.Current, Answer)).IsNull();
    }

    /// <summary>Getvariable rejects nonstring names during evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNonstringNames()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Reset, CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("DEALLOCATE unknown", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.Current.QuerySql("SELECT getvariable()", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await database.Current.QuerySql("SELECT getvariable(42)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var rows = await database.Current.QuerySql("SELECT getvariable(NULL) AS value", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Value]).IsNull();
    }

    /// <summary>Writes can consume variable values without persisting the session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesAndFileReopen()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "variables.dbrx");
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("SET VARIABLE answer = 'persisted row'", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("CREATE TABLE values_table (id INTEGER PRIMARY KEY, label VARCHAR)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO values_table VALUES (1, getvariable('answer'))", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("PREPARE get_label AS SELECT label FROM values_table WHERE id = ?", CancellationToken.None);
                var lookup = await database.Current.QuerySql("EXECUTE get_label(1)", CancellationToken.None).SingleAsync();
                await Assert.That(lookup[Label]).IsEqualTo(Persisted);
                var rows = await database.Current.QuerySql("SELECT label FROM values_table", CancellationToken.None).ToArrayAsync();
                await Assert.That(rows[0][Label]).IsEqualTo(Persisted);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(() => reopened.Current.QuerySql("EXECUTE get_label(1)", CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(await Read(reopened.Current, Answer)).IsNull();
            var persisted = await reopened.Current.QuerySql("SELECT label FROM values_table", CancellationToken.None).ToArrayAsync();
            await Assert.That(persisted[0][Label]).IsEqualTo(Persisted);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Exercises session access from standalone values and writes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutationBindings()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("SET VARIABLE x = 1", CancellationToken.None);
        var data = await db.Current.QuerySql("VALUES (getvariable('x'))", CancellationToken.None).SingleAsync();
        await Assert.That(data["col0"]).IsEqualTo(1);
        _ = await db.ExecuteSqlAsync("CREATE TABLE sensor (reading INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO sensor VALUES (0)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("UPDATE sensor SET reading = getvariable('x')", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT reading FROM sensor", CancellationToken.None).SingleAsync();
        await Assert.That(row["reading"]).IsEqualTo(1);
    }

    /// <summary>Reads one variable from a catalog snapshot.</summary>
    /// <param name="snapshot">Handle snapshot.</param>
    /// <param name="name">Test-controlled variable name.</param>
    /// <returns>Typed value.</returns>
    private static async Task<object?> Read(DatabaseSnapshot snapshot, string name)
    {
        var rows = await snapshot.QuerySql($"SELECT getvariable('{name}') AS value", CancellationToken.None).ToArrayAsync();
        return rows[0][Value];
    }
}
