// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL storage diagnostics against real checkpoint files.</summary>
public sealed class SqlStorageFormatTests
{
    /// <summary>Checkpoint diagnostics describe the allocated file and survive reopening.</summary>
    /// <param name="format3">Whether to use generation three.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CheckpointDiagnosticsMatchPhysicalFile(bool format3) => WithPathAsync(async path =>
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteBatchAsync("CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (7)", CancellationToken.None);
            if (format3)
            {
                await database.CheckpointFormat3Async(CancellationToken.None);
            }
            else
            {
                await database.CheckpointPagedAsync(CancellationToken.None);
            }

            await VerifyAsync(database, path, format3);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await VerifyAsync(reopened, path, format3);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT i FROM t")).IsEqualTo("7");
    });

    /// <summary>Checks the database block report.</summary>
    /// <param name="database">Database to measure.</param>
    /// <param name="path">Checkpoint file.</param>
    /// <param name="format3">Whether the checkpoint uses format three.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database, string path, bool format3)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in database.Current.QuerySql("SELECT * FROM reactivedb_database_size()", CancellationToken.None))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(1);
        var result = rows[0];
        var length = new FileInfo(path).Length;
        long blockSize = format3 ? CheckpointPageFile.PageSize : CheckpointPages.PageSize;
        foreach (var column in new[] { "database_size", "block_size", "total_blocks", "used_blocks", "free_blocks", "wal_size" })
        {
            await Assert.That(result[column]).IsTypeOf<long>();
        }

        await Assert.That((long)result["database_size"]!).IsEqualTo(length);
        await Assert.That((long)result["block_size"]!).IsEqualTo(blockSize);
        await Assert.That((long)result["total_blocks"]!).IsEqualTo(length / blockSize);
        await Assert.That((long)result["used_blocks"]!).IsEqualTo(length / blockSize);
        await Assert.That((long)result["free_blocks"]!).IsEqualTo(0L);
        await Assert.That((long)result["wal_size"]!).IsEqualTo(0L);
        await foreach (var row in database.Current.QuerySql("PRAGMA metadata_info", CancellationToken.None))
        {
            await Assert.That(row["format"]).IsEqualTo(format3 ? "RDBRX003" : "RDBPAGE1");
        }
    }
}
