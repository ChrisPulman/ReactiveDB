// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Compares collated index queries with the sequential scan.</summary>
public sealed class CollatedIndexSqlTests
{
    /// <summary>Text values with one collated index.</summary>
    private const string Setup =
        "CREATE TABLE t (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO t VALUES (1, 'ab'), (2, 'AB'), (3, 'b'), (4, NULL), (5, 'it''s'); CREATE INDEX c ON t (name COLLATE nocase)";

    /// <summary>The index answers an equality with the same collation only.</summary>
    /// <param name="filter">Filter.</param>
    /// <param name="scan">Expected access path.</param>
    /// <param name="expected">Expected identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("name COLLATE nocase = 'AB'", CollatedScan, "1,2")]
    [Arguments("name = 'Ab' COLLATE NOCASE", CollatedScan, "1,2")]
    [Arguments("t.name COLLATE nocase = 'IT''S' AND id > 1", CollatedScan, "5")]
    [Arguments("name COLLATE nocase = 'missing'", CollatedScan, "")]
    [Arguments("name = 'ab'", SequentialScan, "1")]
    [Arguments("name COLLATE nocase.noaccent = 'AB'", SequentialScan, "1,2")]
    [Arguments("name COLLATE nocase > 'AB' AND name COLLATE nocase < 'C'", SequentialScan, "3")]
    [Arguments("name COLLATE nocase = 'AB' OR id = 3", SequentialScan, "1,2,3")]
    public async Task EqualityMatchesTheSequentialScan(string filter, string scan, string expected)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var query = $"SELECT id FROM t WHERE {filter} ORDER BY id";
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(scan);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
        _ = await database.ExecuteSqlAsync("DROP INDEX c", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
    }

    /// <summary>Invalid collated comparisons keep their error.</summary>
    /// <param name="filter">Filter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("lost COLLATE nocase = 'AB'")]
    [Arguments("name COLLATE unknown_rule = 'AB'")]
    [Arguments("id COLLATE nocase = 'AB'")]
    public async Task InvalidComparisonsKeepTheirError(string filter)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        _ = await Assert.That(async () => await ReadAsync(database.Current, $"SELECT id FROM t WHERE {filter}")).Throws<Exception>();
    }

    /// <summary>Writes keep the groups and the entry count correct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesKeepTheGroups()
    {
        const string query = "SELECT id FROM t WHERE name COLLATE nocase = 'AB' ORDER BY id";
        const string count = "SELECT entry_count FROM reactivedb_index_methods()";
        var database = new Database();
        await SetupAsync(database, Setup);
        await SetupAsync(database, "UPDATE t SET name = 'Ab' WHERE id = 1; UPDATE t SET name = 'x' WHERE id = 2; UPDATE t SET name = 'aB' WHERE id = 4; UPDATE t SET name = NULL WHERE id = 3");
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(CollatedScan);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("1,4");
        await Assert.That(await ReadAsync(database.Current, count)).IsEqualTo("4");
        await SetupAsync(database, "DELETE FROM t");
        await Assert.That(await ReadAsync(database.Current, query)).IsEmpty();
        await Assert.That(await ReadAsync(database.Current, count)).IsEqualTo("0");
    }
}
