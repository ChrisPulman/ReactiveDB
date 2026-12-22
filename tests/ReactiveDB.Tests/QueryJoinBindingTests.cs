// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid relation aliases and explicit shared key bindings.</summary>
public sealed class QueryJoinBindingTests
{
    /// <summary>Rejects incompatible declared keys without reading any rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IncompatibleUsingKeysAreRejected()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE a (id INTEGER[])", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE b (id INTEGER)", CancellationToken.None);
        await Assert.That(() => database.Current.QuerySql("SELECT * FROM a JOIN b USING (id)", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => database.Current.QuerySql("SELECT * FROM a NATURAL JOIN b", CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Duplicate relation aliases fail even when both inputs are empty.</summary>
    /// <param name="join">Join modifier.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("INNER")]
    [Arguments("LEFT")]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    public async Task DuplicateAliasesAreRejected(string join)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE a (id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE b (id INTEGER)", CancellationToken.None);
        await Assert.That(() => database.Current.QuerySql($"SELECT * FROM a duplicate {join} JOIN b DUPLICATE USING (id)", CancellationToken.None))
            .Throws<ArgumentException>();
    }

    /// <summary>A chained input cannot reuse an earlier case-insensitive alias.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ChainedAliasCannotShadowEarlierInput()
    {
        const string sql = "SELECT * FROM range(0) first_alias(id) CROSS JOIN range(0) middle_alias(id) JOIN range(0) FIRST_ALIAS(id) USING (id)";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Repeated shared keys are rejected independently of row availability.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DuplicateUsingKeysAreRejected()
    {
        const string sql = "SELECT * FROM range(0) a(id) JOIN range(0) b(id) USING (id, ID)";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();
    }
}
