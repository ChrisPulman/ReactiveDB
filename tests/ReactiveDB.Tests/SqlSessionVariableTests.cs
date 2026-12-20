// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed handle variable lifetime and SQL integration.</summary>
public sealed class SqlSessionVariableTests
{
    /// <summary>Assignments preserve scalar types and can read earlier variables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedAssignmentsAndReset()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("SET VARIABLE answer = 40 + 2", CancellationToken.None);
        await database.ExecuteSqlAsync("SET VARIABLE next = getvariable('ANSWER') + 1", CancellationToken.None);
        await database.ExecuteSqlAsync("SET VARIABLE label = 'hello'", CancellationToken.None);
        await database.ExecuteSqlAsync("SET VARIABLE flag = TRUE", CancellationToken.None);
        await database.ExecuteSqlAsync("SET VARIABLE empty = NULL", CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT getvariable('next') AS n, getvariable('label') AS s, getvariable('flag') AS b, getvariable('empty') AS z", CancellationToken.None).ToArrayAsync();
        await Assert.That(Convert.ToInt64(rows[0]["n"])).IsEqualTo(43L);
        await Assert.That(rows[0]["s"]).IsEqualTo("hello");
        await Assert.That(rows[0]["b"]).IsEqualTo(true);
        await Assert.That(rows[0]["z"]).IsNull();
        await database.ExecuteSqlAsync("RESET VARIABLE answer", CancellationToken.None);
        await database.ExecuteSqlAsync("RESET VARIABLE answer", CancellationToken.None);
        await Assert.That(await Read(database.Current, "answer")).IsNull();
        await Assert.That(await Read(database.Current, "missing")).IsNull();
    }

    /// <summary>Session changes stay on their handle and survive transaction rollback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsolationAndRollback()
    {
        var first = new Database();
        var second = new Database();
        await first.ExecuteSqlAsync("SET VARIABLE answer = 'before'", CancellationToken.None);
        await Assert.That(await Read(second.Current, "answer")).IsNull();
        await Assert.That(async () => await first.WriteAsync(async (transaction, token) =>
        {
            await transaction.ExecuteSqlAsync("SET VARIABLE answer = 'after'", token);
            var rows = await transaction.QuerySql("SELECT getvariable('answer') AS value", token).ToArrayAsync();
            await Assert.That(rows[0]["value"]).IsEqualTo("after");
            throw new InvalidOperationException("abort");
        }, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await Read(first.Current, "answer")).IsEqualTo("after");
        await first.WriteAsync(async (transaction, token) =>
        {
            await transaction.ExecuteSqlAsync("RESET VARIABLE answer", token);
        }, CancellationToken.None);
        await Assert.That(await Read(first.Current, "answer")).IsNull();
    }

    /// <summary>Getvariable rejects nonstring names during evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNonstringNames()
    {
        var database = new Database();
        await Assert.That(async () => await database.Current.QuerySql("SELECT getvariable(42)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var rows = await database.Current.QuerySql("SELECT getvariable(NULL) AS value", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["value"]).IsNull();
    }

    /// <summary>Writes can consume variable values without persisting the session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesAndFileReopen()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "variables.dbrx");
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await database.ExecuteSqlAsync("SET VARIABLE answer = 'persisted row'", CancellationToken.None);
                await database.ExecuteSqlAsync("CREATE TABLE values_table (id INTEGER PRIMARY KEY, label VARCHAR)", CancellationToken.None);
                await database.ExecuteSqlAsync("INSERT INTO values_table VALUES (1, getvariable('answer'))", CancellationToken.None);
                var rows = await database.Current.QuerySql("SELECT label FROM values_table", CancellationToken.None).ToArrayAsync();
                await Assert.That(rows[0]["label"]).IsEqualTo("persisted row");
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await Read(reopened.Current, "answer")).IsNull();
            var persisted = await reopened.Current.QuerySql("SELECT label FROM values_table", CancellationToken.None).ToArrayAsync();
            await Assert.That(persisted[0]["label"]).IsEqualTo("persisted row");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Reads one variable from a catalog snapshot.</summary>
    /// <param name="snapshot">Handle snapshot.</param>
    /// <param name="name">Test-controlled variable name.</param>
    /// <returns>Typed value.</returns>
    private static async Task<object?> Read(DatabaseSnapshot snapshot, string name)
    {
        var rows = await snapshot.QuerySql($"SELECT getvariable('{name}') AS value", CancellationToken.None).ToArrayAsync();
        return rows[0]["value"];
    }
}
