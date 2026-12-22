// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable storage of exact values projected by whole-file readers.</summary>
public sealed class WholeFilePersistenceTests
{
    /// <summary>Text containing a BOM character, SQL quotes, Unicode and embedded null.</summary>
    private const string TextValue = "\uFEFFQuoted 'value' — café\0\r\n";

    /// <summary>Exact UTF-8 bytes, including the initial BOM.</summary>
    private static readonly byte[] TextBytes = "\uFEFFQuoted 'value' — café\0\r\n"u8.ToArray();

    /// <summary>Binary payload that is not valid UTF-8.</summary>
    private static readonly byte[] BinaryValue = [0, 255, 128, 39, 13, 10];

    /// <summary>Captured text and blobs remain independent of source files after replay and checkpoint.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WholeFileValuesSurviveSourceRemovalAndRecovery()
    {
        using var root = new TransferRoot();
        var textPath = root.Combine("source.txt");
        var blobPath = root.Combine("source.bin");
        var databasePath = root.Combine("whole-file.dbrx");
        var token = CancellationToken.None;
        await File.WriteAllBytesAsync(textPath, TextBytes, token);
        await File.WriteAllBytesAsync(blobPath, BinaryValue, token);
        await using (var database = await DatabaseFile.OpenAsync(databasePath, new(), token))
        {
            database.FileTransferRoot = root.Path;
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE stored_files (text_content VARCHAR, binary_content BLOB)", token);
            var text = await database.QueryFilesSqlAsync("SELECT content FROM read_text('source.txt')", token).SingleAsync();
            var blob = await database.QueryFilesSqlAsync("SELECT content FROM read_blob('source.bin')", token).SingleAsync();
            var payload = blob["content"];
            await Assert.That(payload is Blob).IsTrue();
            _ = await SqlParameters.Prepare("INSERT INTO stored_files VALUES (?, ?)").Bind(text["content"], payload).ExecuteAsync(database);
            await VerifyAsync(database);
        }

        File.Delete(textPath);
        File.Delete(blobPath);
        await using (var replayed = await DatabaseFile.OpenAsync(databasePath, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(databasePath, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Checks exact persisted text characters and opaque bytes without file access grants.</summary>
    /// <param name="database">Recovered database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        var row = await database.Current.QuerySql("SELECT text_content, binary_content FROM stored_files", CancellationToken.None).SingleAsync();
        await Assert.That(row["text_content"]).IsEqualTo(TextValue);
        var blob = (Blob)row["binary_content"]!;
        await Assert.That(blob.Bytes.SequenceEqual(BinaryValue)).IsTrue();
    }
}
