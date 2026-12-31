// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks file transfer, columnar and extension contracts that act on the same statement or database file.</summary>
public sealed class MergedContractsTests
{
    /// <summary>Rows in every source.</summary>
    private const long RowCount = 3;

    /// <summary>Column that receives the physical file row number.</summary>
    private const string PositionColumn = "position";

    /// <summary>Extension that owns the stored object.</summary>
    private const string ExtensionName = "alpha";

    /// <summary>Partitioned Parquet output applies the page controls to every returned file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturnedPartitionsUsePageControls()
    {
        const int versionTwoKind = 3;
        const int partitions = 2;
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, k VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1,'east'), (2,'east'), (3,'west')");
        var files = await root.Database.ExecuteReturningAsync(
            "COPY src TO 'parts' (FORMAT parquet, COMPRESSION gzip, COMPRESSION_LEVEL 9, PAGE_SIZE 1, PAGE_VERSION 2, PARTITION_BY (k), RETURN_FILES true)",
            CancellationToken.None);
        await Assert.That(files.Count).IsEqualTo(partitions);
        var total = 0L;
        foreach (var row in files)
        {
            total += (long)row["count"]!;
            var file = await File.ReadAllBytesAsync((string)row["filename"]!);
            var offset = (int)(await ParquetSplitFixture.ChunksAsync(file))[0].DataPageOffset;
            await Assert.That((int)ParquetCompact.Read(file, ref offset)[1]).IsEqualTo(versionTwoKind);
        }

        await Assert.That(total).IsEqualTo(RowCount);
        var options = new FileQueryOptions(1) { ParquetScan = new ParquetScanOptions { FileRowNumber = PositionColumn } };
        var rows = await root.Database.QueryFilesSqlAsync(
            "SELECT id, k, position FROM read_parquet('parts/**/*.parquet', hive_partitioning=true) WHERE k = 'east' ORDER BY id",
            options,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(partitions);
        await Assert.That(rows[0][PositionColumn]).IsEqualTo(0L);
        await Assert.That(rows[1][PositionColumn]).IsEqualTo(1L);
    }

    /// <summary>A COPY with rejected records is recovered from the storage format that carries extension objects.</summary>
    /// <param name="checkpoint">Whether a checkpoint replaces the journal before reopening.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CopyIsRecoveredWithExtensionObjects(bool checkpoint)
    {
        const string model = "models/main";
        const string objects = "SELECT * FROM information_schema.extension_objects";
        byte[] payload = [1, 2, 3];
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("in.csv"), "id\n1\nbad\n2\n3\n");
        var path = root.Combine("data.dbrx");
        await using (var database = await OpenAsync(path))
        {
            database.FileTransferRoot = root.Path;
            _ = await database.ExecuteSqlAsync("LOAD alpha", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)", CancellationToken.None);
            _ = await database.WriteAsync(
                (transaction, _) =>
                {
                    transaction.WriteExtensionObject(ExtensionName, model, payload);
                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);
            await Assert.That(await database.ExecuteSqlAsync("COPY t FROM 'in.csv' (IGNORE_ERRORS, STORE_REJECTS)", CancellationToken.None)).IsEqualTo(RowCount);
            await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT error_code FROM reactivedb_rejects()"))
                .IsEquivalentTo(["error_code=String:CSV_CONVERSION;"]);
            if (checkpoint)
            {
                await database.CheckpointAsync(CancellationToken.None);
            }
        }

        await using var reopened = await OpenAsync(path);
        await Assert.That(await TransferRoot.RowsAsync(reopened.Current, "SELECT id FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;", "id=Int32:2;", "id=Int32:3;"]);
        await Assert.That(await ExtensionFixture.TextAsync(reopened.Current, objects)).IsEqualTo("alpha,models/main,1,3,False");
        _ = await reopened.ExecuteSqlAsync("LOAD alpha", CancellationToken.None);
        await Assert.That(reopened.Current.ReadExtensionObject(ExtensionName, model)!.Payload.ToArray()).IsEquivalentTo(payload);
    }

    /// <summary>Opens a database file with the extension that owns the object.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Open database.</returns>
    private static ValueTask<DatabaseFile> OpenAsync(string path)
    {
        var extension = new ApplicationExtension(ExtensionName, ExtensionFixture.Version, [], static (_, _) => ValueTask.FromResult(new ApplicationExtensionServices())) { StorageVersion = 1 };
        return DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { Extensions = new ApplicationExtensionManifest().Register(extension) }, CancellationToken.None);
    }
}
