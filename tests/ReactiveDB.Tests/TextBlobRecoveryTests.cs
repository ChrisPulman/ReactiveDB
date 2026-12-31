// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks exact text and binary content after recovery (STRINGS-18).</summary>
public sealed class TextBlobRecoveryTests
{
    /// <summary>Number of different byte values.</summary>
    private const int ByteValues = 256;

    /// <summary>Text with a zero character, quotes, controls, combining marks, joined emoji, noncharacters and astral boundaries.</summary>
    private static readonly string[] Texts =
    [
        string.Empty, "\0", "a\0b", "'\"\\/\b\f\n\r\t\u001f\u007f\u0085", "e\u0301 \u00e9", "\u2028\u2029\ufeff", "\ue000\ufffd\uffff",
        "\U00010000\U0010ffff", "\U0001f469\u200d\U0001f4bb", "\u05d0\u0627\u4e2d <&>",
    ];

    /// <summary>Journal replay and checkpoint recovery return the exact bytes of text and binary values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoversExactBytes()
    {
        using var root = new TransferRoot();
        var path = root.Combine("content.dbrx");
        var token = CancellationToken.None;
        var blobs = CreateBlobs();
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE content (id INTEGER PRIMARY KEY, txt VARCHAR, bin BLOB)", token);
            var insert = SqlParameters.Prepare("INSERT INTO content VALUES (?, ?, unhex(?))");
            for (var id = 0; id < Texts.Length; id++)
            {
                _ = await insert.Bind(id, Texts[id], Convert.ToHexString(blobs[id])).ExecuteAsync(file, token);
            }

            _ = await file.ExecuteSqlAsync("INSERT INTO content VALUES (-1, NULL, NULL)", token);
            await CheckAsync(file.Current, blobs);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await CheckAsync(replayed.Current, blobs);
            await replayed.CheckpointAsync(token);
        }

        await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
        await CheckAsync(recovered.Current, blobs);
    }

    /// <summary>A stored binary value does not change when the caller reuses the source buffer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredBytesDoNotShareCallerBuffer()
    {
        var token = CancellationToken.None;
        byte[] buffer = [0, 1, byte.MaxValue];
        var source = new TableDefinition<int, int>("source", static key => key).WithColumn("id", static key => key).WithColumn("bin", _ => buffer);
        var database = new Database();
        _ = await database.WriteAsync(async (transaction, cancellation) => _ = await transaction.Create(source).InsertAsync([1], cancellation), token);
        _ = await database.ExecuteSqlAsync("CREATE TABLE stored (id INTEGER PRIMARY KEY, bin BLOB)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO stored SELECT id, bin FROM source", token);
        Array.Clear(buffer);
        var row = await database.Current.QuerySql("SELECT hex(bin) AS digits FROM stored", token).SingleAsync(token);
        await Assert.That(row["digits"]).IsEqualTo("0001FF");
    }

    /// <summary>Creates an empty value, every byte value in both orders, and growing values with leading zeros.</summary>
    /// <returns>One value for each text.</returns>
    private static byte[][] CreateBlobs()
    {
        var blobs = new byte[Texts.Length][];
        for (var id = 0; id < blobs.Length; id++)
        {
            blobs[id] = new byte[id * ByteValues];
            for (var index = 0; index < blobs[id].Length; index++)
            {
                blobs[id][index] = (byte)(int.IsEvenInteger(id) ? index : byte.MaxValue - index);
            }
        }

        return blobs;
    }

    /// <summary>Compares UTF-8 bytes and binary values with the source values.</summary>
    /// <param name="snapshot">Live or recovered data.</param>
    /// <param name="blobs">Source binary values.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot, byte[][] blobs)
    {
        var rows = await snapshot.QuerySql("SELECT txt, bin, hex(encode(txt)) AS utf, octet_length(bin) AS size FROM content ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Texts.Length + 1);
        await Assert.That(rows[0]["txt"]).IsNull();
        await Assert.That(rows[0]["bin"]).IsNull();
        for (var id = 0; id < Texts.Length; id++)
        {
            var row = rows[id + 1];
            await Assert.That(string.Equals((string?)row["txt"], Texts[id], StringComparison.Ordinal)).IsTrue();
            await Assert.That(row["utf"]).IsEqualTo(Convert.ToHexString(Encoding.UTF8.GetBytes(Texts[id])));
            await Assert.That(Convert.ToHexString(((Blob)row["bin"]!).Bytes)).IsEqualTo(Convert.ToHexString(blobs[id]));
            await Assert.That(row["size"]).IsEqualTo((long)blobs[id].Length);
        }
    }
}
