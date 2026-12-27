// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks indexes that use the pinned locale rules.</summary>
public sealed class LocaleCollationIndexTests
{
    /// <summary>Words with one locale index.</summary>
    private const string Setup =
        "CREATE TABLE t (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO t VALUES (1, 'öl'), (2, 'OL'), (3, 'ol'), (4, 'ø'), (5, NULL); CREATE INDEX c ON t (name COLLATE $c)";

    /// <summary>Query that the index can answer.</summary>
    private const string Query = "SELECT id FROM t WHERE name COLLATE de.primary = 'OL' ORDER BY id";

    /// <summary>Index state.</summary>
    private const string Status = "SELECT index_version || ' ' || engine_version || ' ' || status FROM reactivedb_index_methods()";

    /// <summary>State of a current index.</summary>
    private const string Ready = "cldr-46 cldr-46 ready";

    /// <summary>The index gives the rows of the sequential scan and of the matching group.</summary>
    /// <param name="indexed">Collation of the index.</param>
    /// <param name="queried">Collation of the query.</param>
    /// <param name="scan">Expected access path.</param>
    /// <param name="expected">Expected identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("de.primary", "de.primary", CollatedScan, "1,2,3")]
    [Arguments("de_DE.nocase.noaccent", "DE.PRIMARY", CollatedScan, "1,2,3")]
    [Arguments("sv.primary", "sv.primary", CollatedScan, "2,3")]
    [Arguments("de.nocase", "de.nocase", CollatedScan, "2,3")]
    [Arguments("sv.primary", "de.primary", SequentialScan, "1,2,3")]
    [Arguments("nocase", "de.nocase", SequentialScan, "2,3")]
    public async Task EqualityMatchesTheGroup(string indexed, string queried, string scan, string expected)
    {
        var database = new Database();
        await SetupAsync(database, Setup.Replace("$c", indexed, StringComparison.Ordinal));
        var query = $"SELECT id FROM t WHERE name COLLATE {queried} = 'OL' ORDER BY id";
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(scan);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
        var group = $"SELECT count(*) AS n FROM t WHERE name IS NOT NULL GROUP BY name COLLATE {queried} ORDER BY n DESC LIMIT 1";
        await Assert.That(await ReadAsync(database.Current, group)).IsEqualTo($"{expected.Split(',').Length}");
        _ = await database.ExecuteSqlAsync("DROP INDEX c", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
    }

    /// <summary>An unsupported locale is rejected before an index exists.</summary>
    /// <param name="collation">Rejected collation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("xx_XX")]
    [Arguments("fr_CA")]
    [Arguments("de.primary.nocase")]
    public async Task UnsupportedLocalesAreRejected(string collation)
    {
        var database = new Database();
        _ = await Assert.That(async () => await SetupAsync(database, Setup.Replace("$c", collation, StringComparison.Ordinal))).Throws<FormatException>();
    }

    /// <summary>Other locale data marks the index. It is not read until REINDEX, from the checkpoint and from the journal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherDataRequiresARebuild() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteBatchAsync(Setup.Replace("$c", "de.primary", StringComparison.Ordinal), token);
            await database.CheckpointAsync(token);
        }

        await RewriteAsync(path, "cldr-46", "cldr-45");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(database.Current, Status)).IsEqualTo("cldr-45 cldr-46 requires rebuild");
            await Assert.That(await PlanAsync(database.Current, Query)).IsEqualTo(SequentialScan);
            await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("1,2,3");
            _ = await database.ExecuteSqlAsync("REINDEX c", token);
            await Assert.That(await ReadAsync(database.Current, Status)).IsEqualTo(Ready);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(replayed.Current, Status)).IsEqualTo(Ready);
            await Assert.That(await PlanAsync(replayed.Current, Query)).IsEqualTo(CollatedScan);
            await replayed.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await PlanAsync(reopened.Current, Query)).IsEqualTo(CollatedScan);
        await Assert.That(await ReadAsync(reopened.Current, Query)).IsEqualTo("1,2,3");
    });
}
