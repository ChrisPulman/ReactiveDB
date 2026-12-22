// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole-file metadata, projection declarations and column order.</summary>
public sealed class WholeFileMetadataTests
{
    /// <summary>Last modification metadata column.</summary>
    private const string Modified = "last_modified";

    /// <summary>File size metadata column.</summary>
    private const string Size = "size";

    /// <summary>Filename metadata column.</summary>
    private const string Filename = "filename";

    /// <summary>Content column.</summary>
    private const string Content = "content";

    /// <summary>Checks metadata against the actual opened file and preserves star order.</summary>
    /// <param name="reader">Whole-file reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task MetadataMatchesFileHandle(string reader)
    {
        using var root = new TransferRoot();
        var path = root.Combine("sample.txt");
        await File.WriteAllBytesAsync(path, "héllo"u8.ToArray());
        await using var handle = File.OpenRead(path);
        var expectedTimestamp = new DateTimeOffset(File.GetLastWriteTimeUtc(handle.SafeFileHandle));
        var row = await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('sample.txt')", CancellationToken.None).SingleAsync();
        string[] expectedOrder = [Filename, Content, Size, Modified];
        await Assert.That(row.Count).IsEqualTo(expectedOrder.Length);
        var position = 0;
        foreach (var key in row.Keys)
        {
            await Assert.That(key).IsEqualTo(expectedOrder[position]);
            position++;
        }

        await Assert.That(row[Filename]).IsEqualTo("sample.txt");
        await Assert.That(row[Size]).IsEqualTo(handle.Length);
        var timestamp = (DateTimeOffset)row[Modified]!;
        await Assert.That(timestamp.Offset).IsEqualTo(TimeSpan.Zero);
        await Assert.That(timestamp).IsEqualTo(expectedTimestamp);
        await Assert.That(row[Content]!.GetType()).IsEqualTo(reader == "read_text" ? typeof(string) : typeof(Blob));
    }

    /// <summary>Exposes stable SQL types and zero-row aggregate metadata.</summary>
    /// <param name="reader">Whole-file reader.</param>
    /// <param name="contentType">Expected SQL content declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_text", "VARCHAR")]
    [Arguments("read_blob", "BLOB")]
    public async Task ProjectionTypesAndEmptyAggregates(string reader, string contentType)
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine("empty.txt"), []);
        var sql = $"SELECT typeof(filename) AS f, typeof(content) AS c, typeof(size) AS s, typeof(last_modified) AS m FROM {reader}('empty.txt')";
        var row = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["f"]).IsEqualTo("VARCHAR");
        await Assert.That(row["c"]).IsEqualTo(contentType);
        await Assert.That(row["s"]).IsEqualTo("BIGINT");
        await Assert.That(row["m"]).IsEqualTo("TIMESTAMP WITH TIME ZONE");
        var empty = await root.Database.QueryFilesSqlAsync(
            $"SELECT COUNT(*) AS n, SUM(size) AS total, MAX(last_modified) AS latest FROM {reader}('empty.txt') WHERE FALSE",
            CancellationToken.None).SingleAsync();
        await Assert.That(empty["n"]).IsEqualTo(0L);
        await Assert.That(empty["total"]).IsNull();
        await Assert.That(empty["latest"]).IsNull();
    }
}
