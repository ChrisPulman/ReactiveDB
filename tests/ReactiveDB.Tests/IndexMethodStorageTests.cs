// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.CatalogFormatGateTests;
using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the stored form, the format gate and the recovery of spatial, vector and collated indexes.</summary>
public sealed class IndexMethodStorageTests
{
    /// <summary>Checkpoint tag of a catalog with these indexes.</summary>
    private const string IndexCheckpoint = "ReactiveDB/Checkpoint9";

    /// <summary>Journal tag of a catalog with these indexes.</summary>
    private const string IndexJournal = "ReactiveDB/WAL8";

    /// <summary>Checkpoint tag of a catalog without these indexes.</summary>
    private const string PlainCheckpoint = "ReactiveDB/Checkpoint7";

    /// <summary>Journal tag of a catalog without these indexes.</summary>
    private const string PlainJournal = "ReactiveDB/WAL6";

    /// <summary>Spatial fixture query.</summary>
    private const string SpatialQuery = "SELECT id FROM t WHERE ST_Within(shape, ST_GeomFromText('POLYGON ((0 0, 9 0, 9 9, 0 9, 0 0))')) ORDER BY id";

    /// <summary>Vector fixture query.</summary>
    private const string VectorQuery = "SELECT id FROM t ORDER BY e <-> [1, 0] LIMIT 2 APPROXIMATE";

    /// <summary>Collated fixture query.</summary>
    private const string TextQuery = "SELECT id FROM t WHERE name COLLATE nocase = 'AB' ORDER BY id";

    /// <summary>State of each index.</summary>
    private const string Status = "SELECT concat(index_name, ' ', status) FROM reactivedb_index_methods() ORDER BY index_name";

    /// <summary>A table and three rows.</summary>
    private const string Setup =
        "CREATE TABLE t (id INTEGER PRIMARY KEY, shape GEOMETRY, e FLOAT[2], name VARCHAR); "
        + "INSERT INTO t VALUES (1, 'POINT (1 1)', [1, 0], 'ab'), (2, 'POINT (20 20)', [0, 1], 'AB'), (3, 'POINT (3 3)', [1, 0], 'b')";

    /// <summary>One index of each method.</summary>
    private const string Indexes = "CREATE INDEX s ON t USING RTREE (shape); CREATE INDEX v ON t USING HNSW (e); CREATE INDEX c ON t (name COLLATE nocase)";

    /// <summary>Journal replay and each checkpoint container restore the indexes, and only their files use the new versions.</summary>
    /// <param name="container">Checkpoint writer: replay only, plain, paged or generation 3.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecoveryRestoresIndexes(int container) => WithPathAsync(async path =>
    {
        const int plain = 1;
        const int paged = 2;
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(LoadSpatial, token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE first (id INTEGER)", token);
            _ = await database.ExecuteBatchAsync(Setup, token);
            await Assert.That(await LastSegmentAsync(path)).IsEqualTo(PlainJournal);
            _ = await database.ExecuteBatchAsync(Indexes, token);
            await Assert.That(await LastSegmentAsync(path)).IsEqualTo(IndexJournal);
            _ = await database.ExecuteBatchAsync("INSERT INTO t VALUES (4, 'POINT (4 4)', [1, 0], 'aB'); DELETE FROM t WHERE id = 1", token);
            switch (container)
            {
                case plain:
                {
                    await database.CheckpointAsync(token);
                    await Assert.That(await TagAsync(path)).IsEqualTo(IndexCheckpoint);
                    break;
                }

                case paged:
                {
                    await database.CheckpointPagedAsync(token);
                    break;
                }

                case > paged:
                {
                    await database.CheckpointFormat3Async(token);
                    break;
                }
            }
        }

        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await reopened.ExecuteSqlAsync(LoadSpatial, token);
            await Assert.That(await ReadAsync(reopened.Current, Status)).IsEqualTo("c ready,s built on first use,v built on first use");
            await CheckAsync(reopened.Current, "3,4", "3,4", "2,4");
            _ = await reopened.ExecuteBatchAsync("DROP INDEX s; DROP INDEX v; DROP INDEX c", token);
            await Assert.That(await LastSegmentAsync(path)).IsEqualTo(IndexJournal);
            _ = await reopened.ExecuteSqlAsync("DELETE FROM t WHERE id = 4", token);
            await Assert.That(await LastSegmentAsync(path)).IsEqualTo(PlainJournal);
            await reopened.CheckpointAsync(token);
        }

        await Assert.That(await TagAsync(path)).IsEqualTo(PlainCheckpoint);
        await using var dropped = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(dropped.Current, Status)).IsEmpty();
        await Assert.That(await ReadAsync(dropped.Current, "SELECT count(*) FROM t")).IsEqualTo("2");
    });

    /// <summary>An index of a temporary table does not change the file format.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TemporaryIndexesAreNotStored() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE first (id INTEGER)", token);
            _ = await database.ExecuteBatchAsync("CREATE TABLE p (id INTEGER); CREATE TEMP TABLE x (e FLOAT[2]); CREATE INDEX xi ON temp.x USING HNSW (e); INSERT INTO p VALUES (1)", token);
            await Assert.That(await LastSegmentAsync(path)).IsEqualTo(PlainJournal);
            await database.CheckpointAsync(token);
        }

        await Assert.That(await TagAsync(path)).IsEqualTo(PlainCheckpoint);
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, Status)).IsEmpty();
    });

    /// <summary>An index of another version is never read. The queries stay correct or name the rebuild statement, and REINDEX repairs the file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OutdatedIndexesRequireARebuild() => WithPathAsync(static async path =>
    {
        const string stored = "\"version\":\"";
        var token = CancellationToken.None;
        await SeedAsync(path);
        await RewriteAsync(path, stored, $"{stored}old-");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(LoadSpatial, token);
            await Assert.That(await ReadAsync(database.Current, Status)).IsEqualTo("c requires rebuild,s requires rebuild,v requires rebuild");
            await Assert.That(await PlanAsync(database.Current, SpatialQuery)).IsEqualTo(SequentialScan);
            await Assert.That(await PlanAsync(database.Current, SpatialQuery, "scan_rejected")).IsEqualTo("spatial index s (shape): requires REINDEX");
            await Assert.That(await PlanAsync(database.Current, TextQuery)).IsEqualTo(SequentialScan);
            await Assert.That(await PlanAsync(database.Current, TextQuery, "scan_rejected")).IsEqualTo("collated index c (name COLLATE nocase): requires REINDEX");
            await Assert.That(await ReadAsync(database.Current, SpatialQuery)).IsEqualTo("1,3");
            await Assert.That(await ReadAsync(database.Current, TextQuery)).IsEqualTo("1,2");
            var error = await Assert.That(async () => await ReadAsync(database.Current, VectorQuery)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("graph version old-1").And.Contains("REINDEX v");
            await Assert.That(await ReadAsync(database.Current, "SELECT id FROM t ORDER BY e <-> [1, 0], id LIMIT 2")).IsEqualTo("1,3");
            _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (4, 'POINT (4 4)', [5, 5], 'Ab')", token);
            await database.CheckpointAsync(token);
        }

        await using (var kept = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(kept.Current, Status)).IsEqualTo("c requires rebuild,s requires rebuild,v requires rebuild");
            _ = await kept.ExecuteBatchAsync("REINDEX s; REINDEX v; REINDEX c", token);
            await Assert.That(await ReadAsync(kept.Current, Status)).IsEqualTo("c ready,s ready,v ready");
        }

        await using var repaired = await DatabaseFile.OpenAsync(path, new(), token);
        _ = await repaired.ExecuteSqlAsync(LoadSpatial, token);
        await CheckAsync(repaired.Current, "1,3,4", "1,3", "1,2,4");
    });

    /// <summary>A damaged declaration or an incompatible stored value stops recovery.</summary>
    /// <param name="from">Stored text.</param>
    /// <param name="to">Damaged text.</param>
    /// <param name="message">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"$index\":1", "\"$index\":2", "Unsupported index declaration format")]
    [Arguments("\"$index\":1", "\"$index\":\"1\"", "Invalid stored index declaration")]
    [Arguments("\"name\":\"s\"", "\"name\":\"v\"", "Duplicate stored index 'v'")]
    [Arguments("\"name\":\"s\",", "", "Invalid stored index declaration")]
    [Arguments("\"name\":\"s\"", "\"name\":\"\"", "Missing index property 'name'")]
    [Arguments("\"method\":\"RTREE\"", "\"method\":\"GRID\"", "Unknown index method 'GRID'")]
    [Arguments("\"column\":\"shape\"", "\"column\":\"name\"", "requires a GEOMETRY column")]
    [Arguments("\"column\":\"shape\"", "\"column\":\"lost\"", "Unknown column 'lost'")]
    [Arguments("\"collation\":\"nocase\"", "\"collation\":\"none\"", "none")]
    [Arguments("\"metric\":\"l2\"", "\"metric\":\"l9\"", "metric requires")]
    [Arguments("\"m\":16", "\"m\":1", "m requires an integer")]
    [Arguments("\"recall\":0.95", "\"recall\":2", "recall requires")]
    [Arguments("[\"1\",\"0\"]", "[\"1\",null]", "requires finite single-precision components")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DamagedDeclarationsAreRejected(string from, string to, string message) => WithPathAsync(async path =>
    {
        await SeedAsync(path);
        await RewriteAsync(path, from, to);
        var error = await Assert.That(async () => { await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None); }).Throws<InvalidDataException>();
        await Assert.That(error!.Message).Contains(message);
    });

    /// <summary>An exported schema creates the same indexes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExportsContainTheDeclarations()
    {
        using var root = new TransferRoot();
        _ = await root.Database.ExecuteBatchAsync($"{Setup}; UPDATE t SET e = NULL; {Indexes}; EXPORT DATABASE 'copy'", CancellationToken.None);
        var target = root.Create();
        _ = await target.ExecuteSqlAsync("IMPORT DATABASE 'copy'", CancellationToken.None);
        const string listing = "SELECT sql FROM reactivedb_indexes() WHERE index_name IS NOT NULL ORDER BY index_name";
        await Assert.That(await ReadAsync(target.Current, listing)).IsEqualTo(await ReadAsync(root.Database.Current, listing));
        await Assert.That(await ReadAsync(target.Current, Status)).IsEqualTo("c ready,s ready,v ready");
    }

    /// <summary>Writes a checkpoint with one index of each method.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Completion.</returns>
    private static async Task SeedAsync(string path)
    {
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        _ = await database.ExecuteBatchAsync($"{Setup}; {Indexes}", CancellationToken.None);
        await database.CheckpointAsync(CancellationToken.None);
    }

    /// <summary>Checks the access paths and the rows of each query.</summary>
    /// <param name="snapshot">Snapshot.</param>
    /// <param name="spatial">Rows of the spatial query.</param>
    /// <param name="vector">Rows of the vector query.</param>
    /// <param name="text">Rows of the collated query.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot, string spatial, string vector, string text)
    {
        await Assert.That(await PlanAsync(snapshot, SpatialQuery)).IsEqualTo(SpatialScan);
        await Assert.That(await PlanAsync(snapshot, VectorQuery)).IsEqualTo(VectorScan);
        await Assert.That(await PlanAsync(snapshot, TextQuery)).IsEqualTo(CollatedScan);
        await Assert.That(await ReadAsync(snapshot, SpatialQuery)).IsEqualTo(spatial);
        await Assert.That(await ReadAsync(snapshot, VectorQuery)).IsEqualTo(vector);
        await Assert.That(await ReadAsync(snapshot, TextQuery)).IsEqualTo(text);
    }

    /// <summary>Reads the format of the newest journal segment.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Format tag.</returns>
    private static Task<string> LastSegmentAsync(string path)
    {
        var files = Directory.GetFiles($"{path}.wal", "*.wal");
        Array.Sort(files, StringComparer.Ordinal);
        return TagAsync(files[^1]);
    }
}
