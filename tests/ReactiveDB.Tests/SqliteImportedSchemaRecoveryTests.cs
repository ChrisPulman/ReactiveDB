// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks imported defaults and unique indexes through durable recovery.</summary>
public sealed class SqliteImportedSchemaRecoveryTests
{
    /// <summary>Literal defaults and explicit unique indexes remain active after both recovery paths.</summary>
    /// <param name="checkpoint">Whether to checkpoint after migration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RecoversImportedDefaultsAndUniqueIndex(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("imported-schema.dbrx");
        var token = CancellationToken.None;
        await using (var stream = new MemoryStream(SourceBytes()))
        await using (var source = await SqliteSnapshot.OpenAsync(stream, true, token))
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await SqliteMigration.ImportTablesAsync(database, source, [], 1, token);
            await VerifyAsync(database, "2", "first_insert");
            if (checkpoint)
            {
                await database.CheckpointAsync(token);
            }
        }

        await using (var restored = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(restored, "3", "second_insert");
            await restored.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT code || ':' || status || ':' || quantity FROM items ORDER BY id"))
            .IsEqualTo("original:fresh:7,first_insert:fresh:7,second_insert:fresh:7");
        await VerifyAsync(reopened, "4", "third_insert");
    }

    /// <summary>Checks a defaulted insertion and rejection of a distinct primary key with a duplicate indexed value.</summary>
    /// <param name="database">Recovered destination.</param>
    /// <param name="id">Fresh primary key.</param>
    /// <param name="code">Fresh unique code.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database, string id, string code)
    {
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync($"INSERT INTO items(id, code) VALUES ({id}, '{code}')", token);
        await Assert.That(await ReadAsync(database.Current, $"SELECT status || ':' || quantity FROM items WHERE id = {id}"))
            .IsEqualTo("fresh:7");
        var version = database.Current.Version;
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO items(id, code) VALUES (99, 'original')", token))
            .Throws<InvalidOperationException>();
        await Assert.That(database.Current.Version).IsEqualTo(version);
    }

    /// <summary>Returns genuine SQLite bytes generated with Microsoft.Data.Sqlite 10.0.16 and 512-byte pages.</summary>
    /// <returns>A fresh SQLite image.</returns>
    /// <remarks>CREATE TABLE items(id INTEGER PRIMARY KEY, code TEXT NOT NULL, status TEXT DEFAULT 'fresh', quantity INTEGER DEFAULT 7);
    /// CREATE UNIQUE INDEX unique_code ON items(code); INSERT INTO items(id,code) VALUES(1,'original');
    /// SQLite verified the resulting row as (1, original, fresh, 7).</remarks>
    private static byte[] SourceBytes()
    {
        const string encoded = "G/8FAAYkGtPcfxkUEFiEASsCxW6qRs64WT9bP29fhZq9czZIprguCZKiyFUUUpCK/fh1m9kRQVeR1qHSF8iwnRytX7/jB7rNFgoR+vE4oAENAAAowAAAAAj9pKn+/jkBJSnkbTyWpqUyhVNhedU96dxdKxCWChpzYUrFVMCzuQpK/GCL6LLe6Qo7l5jDVWT3Yw9wsYjqLoRpbE7l14fsAuVwnctqcvV3S6M5ItuDUyA+yZ7gmMzO9LnIlvi/HF/JUptewQmI/DN9mm30i5FIWF48OEgy23xA7f/NfbFU7Tpi9QQ=";
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var brotli = new BrotliStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        brotli.CopyTo(result);
        return result.ToArray();
    }
}
