// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL whole-file binary reads and metadata.</summary>
public sealed class WholeBlobTests
{
    /// <summary>SQL binary content column.</summary>
    private const string Content = "content";

    /// <summary>SQL byte length column.</summary>
    private const string Size = "size";

    /// <summary>SQL root-relative file name column.</summary>
    private const string Filename = "filename";

    /// <summary>Binary payload containing NUL and invalid UTF-8.</summary>
    private static readonly byte[] Payload = Convert.FromHexString("00FFC32841");

    /// <summary>Reads arbitrary bytes with a portable path and retains an immutable result after file changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadBlob_PreservesBytesAndMetadata()
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("nested"));
        var path = root.Combine("nested/data.bin");
        var input = (byte[])Payload.Clone();
        await File.WriteAllBytesAsync(path, input);
        const string sql = "SELECT filename, content, size, last_modified FROM read_blob('nested/data.bin')";
        var row = await root.Database.QueryFilesSqlAsync(sql, new(Payload.Length), CancellationToken.None).SingleAsync();
        await Assert.That(row[Filename]).IsEqualTo("nested/data.bin");
        await Assert.That(row[Size]).IsEqualTo((long)Payload.Length);
        await Assert.That(row[Content]).IsTypeOf<Blob>();
        var blob = (Blob)row[Content]!;
        await Assert.That(blob.Bytes.SequenceEqual(Payload)).IsTrue();
        await Assert.That(row["last_modified"]).IsTypeOf<DateTimeOffset>();
        await Assert.That(((DateTimeOffset)row["last_modified"]!).Offset).IsEqualTo(TimeSpan.Zero);

        input[0] = 1;
        await File.WriteAllBytesAsync(path, input);
        var copy = blob.Bytes.ToArray();
        copy[0] = 1;
        await Assert.That(blob.Bytes.SequenceEqual(Payload)).IsTrue();
        var reread = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
        await Assert.That(((Blob)reread[Content]!).Bytes.SequenceEqual(input)).IsTrue();
        await Assert.That(blob.Bytes.SequenceEqual(Payload)).IsTrue();
    }

    /// <summary>An empty file is a present empty blob even when the byte limit is zero.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyFile_ReturnsEmptyBlob()
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine("empty.bin"), []);
        const string sql = "SELECT filename, content, size FROM read_blob('empty.bin')";
        var row = await root.Database.QueryFilesSqlAsync(sql, new(0), CancellationToken.None).SingleAsync();
        await Assert.That(row[Filename]).IsEqualTo("empty.bin");
        await Assert.That(row[Size]).IsEqualTo(0L);
        await Assert.That(row[Content]).IsTypeOf<Blob>();
        await Assert.That(((Blob)row[Content]!).Bytes.Length).IsEqualTo(0);
    }
}
