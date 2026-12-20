// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks search path visibility across statement and transaction boundaries.</summary>
public sealed class SqlSearchPathVisibilityTests
{
    /// <summary>Projects the ordered path and membership together.</summary>
    private const string Query = "SELECT current_schemas(false) AS path, in_search_path('reactivedb', 'reporting') AS visible";

    /// <summary>Bound queries retain their path while later statements see session changes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BoundQueryRetainsPath()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA reporting", CancellationToken.None);
        var before = database.Current.QuerySql(Query, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("SET search_path = 'reporting,main'", CancellationToken.None);
        var after = database.Current.QuerySql(Query, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("RESET search_path", CancellationToken.None);
        var original = await before.SingleAsync();
        var changed = await after.SingleAsync();
        await Assert.That(((IReadOnlyList<object?>)original["path"]!)[0]).IsEqualTo("main");
        await Assert.That(original["visible"]).IsEqualTo(false);
        await Assert.That(((IReadOnlyList<object?>)changed["path"]!)[0]).IsEqualTo("reporting");
        await Assert.That(changed["visible"]).IsEqualTo(true);
        await Assert.That((await database.Current.QuerySql(Query, CancellationToken.None).SingleAsync())["visible"]).IsEqualTo(false);
    }

    /// <summary>Session settings survive failed writes and remain local to their database.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RollbackPreservesSessionAndIndependentDatabase()
    {
        var database = new Database();
        var independent = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA reporting", CancellationToken.None);
        await Assert.That(async () => await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("SET search_path = reporting", token);
                var row = await transaction.QuerySql(Query, token).SingleAsync(token);
                await Assert.That(row["visible"]).IsEqualTo(true);
                await Assert.That(((IReadOnlyList<object?>)row["path"]!)[0]).IsEqualTo("reporting");
                throw new InvalidOperationException("abort");
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That((await database.Current.QuerySql(Query, CancellationToken.None).SingleAsync())["visible"]).IsEqualTo(true);
        var other = await independent.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
        await Assert.That(other["visible"]).IsEqualTo(false);
        await Assert.That(((IReadOnlyList<object?>)other["path"]!)[0]).IsEqualTo("main");
    }

    /// <summary>Rolling back data to a savepoint does not roll back the handle search path.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SavepointPreservesSessionPath()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA reporting", CancellationToken.None);
        _ = await database.ExecuteBatchAsync(
            "BEGIN; SAVEPOINT original; SET search_path = reporting; ROLLBACK TO original; COMMIT",
            CancellationToken.None);
        var row = await database.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
        await Assert.That(row["visible"]).IsEqualTo(true);
        await Assert.That(((IReadOnlyList<object?>)row["path"]!)[0]).IsEqualTo("reporting");
    }
}
