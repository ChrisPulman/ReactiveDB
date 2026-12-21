// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks transaction and snapshot visibility of qualified macros.</summary>
public sealed class SqlMacroSchemaTransactionTests
{
    /// <summary>Qualified macro call.</summary>
    private const string Query = "SELECT s.adjust(2) AS value";

    /// <summary>Initial schema and macro.</summary>
    private const string Setup = "CREATE SCHEMA s; CREATE MACRO s.adjust(x) AS x + 1";

    /// <summary>Staged replacement is visible inside the transaction while published snapshots retain their definition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacementIsIsolatedUntilCommit()
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var original = database.Current;
        string? staged = null;
        string? published = null;
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("CREATE OR REPLACE MACRO s.adjust(x) AS x * 10", token);
                var row = await transaction.QuerySql(Query, token).SingleAsync(token);
                staged = row["value"]?.ToString();
                published = await ReadAsync(database.Current, Query);
            },
            CancellationToken.None);
        await Assert.That(staged).IsEqualTo("20");
        await Assert.That(published).IsEqualTo("3");
        await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("20");
        await Assert.That(await ReadAsync(original, Query)).IsEqualTo("3");
    }

    /// <summary>Transaction and savepoint rollback restore the qualified definition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackRestoresQualifiedMacro()
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        await SetupAsync(database, "BEGIN; CREATE OR REPLACE MACRO s.adjust(x) AS x * 10; ROLLBACK");
        await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("3");
        await SetupAsync(database, "BEGIN; SAVEPOINT retained; DROP MACRO s.adjust; CREATE MACRO s.adjust(x) AS x * 10; ROLLBACK TO retained; RELEASE retained; COMMIT");
        await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("3");
        await SetupAsync(database, "BEGIN; CREATE MACRO s.transient(x) AS x; ROLLBACK");
        _ = await Assert.That(async () => await ReadAsync(database.Current, "SELECT s.transient(2)")).Throws<Exception>();
    }

    /// <summary>Schema cascade removes its macro only from later snapshots.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CascadePreservesEarlierSnapshot()
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var original = database.Current;
        await SetupAsync(database, "BEGIN; DROP SCHEMA s CASCADE; COMMIT");
        _ = await Assert.That(async () => await ReadAsync(database.Current, Query)).Throws<Exception>();
        await Assert.That(await ReadAsync(original, Query)).IsEqualTo("3");
        await SetupAsync(database, "CREATE SCHEMA s; CREATE MACRO s.adjust(x) AS x * 10");
        await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("20");
        await Assert.That(await ReadAsync(original, Query)).IsEqualTo("3");
    }
}
