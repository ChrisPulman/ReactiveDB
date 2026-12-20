// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL over binary footer metadata.</summary>
public sealed class ParquetKeyValueMetadataQueryTests
{
    /// <summary>All metadata query.</summary>
    private const string AllMetadata = "SELECT * FROM parquet_kv_metadata('input')";

    /// <summary>Value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Hexadecimal value of the first entry.</summary>
    private const string FirstValue = "00FF80";

    /// <summary>Fixture entry count.</summary>
    private const int EntryCount = 3;

    /// <summary>Duplicate entries.</summary>
    private const int DuplicateCount = 2;

    /// <summary>Checks binary values, duplicate keys, projections, filtering and ordinal sorting.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task QueriesEntries()
    {
        await using var source = Fixture("593C18016B180300FF800018016B00180018000000");
        var rows = await Collect(source, AllMetadata);
        await Assert.That(rows.Count).IsEqualTo(EntryCount);
        await Assert.That(rows[0].Count).IsEqualTo(EntryCount);
        await Assert.That(rows[0]["file_name"]).IsEqualTo("input");
        await Assert.That(Convert.ToHexString((byte[])rows[0]["key"]!)).IsEqualTo("6B");
        await Assert.That(Convert.ToHexString((byte[])rows[0][ValueColumn]!)).IsEqualTo(FirstValue);
        await Assert.That(Convert.ToHexString((byte[])rows[1]["key"]!)).IsEqualTo("6B");
        await Assert.That(rows[1][ValueColumn]).IsNull();
        await Assert.That(((byte[])rows[2][ValueColumn]!).Length).IsEqualTo(0);
        var starOrdered = await Collect(source, $"{AllMetadata} ORDER BY ordinal");
        await Assert.That(starOrdered.Count).IsEqualTo(EntryCount);
        await Assert.That(Convert.ToHexString((byte[])starOrdered[0]["key"]!)).IsEqualTo("6B");
        await Assert.That(Convert.ToHexString((byte[])starOrdered[0][ValueColumn]!)).IsEqualTo(FirstValue);
        await Assert.That(Convert.ToHexString((byte[])starOrdered[1]["key"]!)).IsEqualTo("6B");
        await Assert.That(starOrdered[1][ValueColumn]).IsNull();
        var ordered = await Collect(source, "SELECT ordinal, key, value FROM parquet_kv_metadata('input') WHERE ordinal < 2 ORDER BY ordinal DESC");
        await Assert.That(ordered.Count).IsEqualTo(DuplicateCount);
        await Assert.That(ordered[0]["ordinal"]).IsEqualTo(1L);
        await Assert.That(ordered[0][ValueColumn]).IsNull();
        await Assert.That(ordered[1]["ordinal"]).IsEqualTo(0L);
        await Assert.That(Convert.ToHexString((byte[])ordered[1][ValueColumn]!)).IsEqualTo(FirstValue);
        await using (var iterator = source.QueryKeyValueMetadataAsync(AllMetadata, default).GetAsyncEnumerator())
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        }

        rows = await Collect(source, "SELECT file_name, value FROM parquet_kv_metadata('input') WHERE value IS NULL ORDER BY 1 DESC");
        await Assert.That(rows.Count).IsEqualTo(1);
        rows = await Collect(source, "SELECT file_name FROM parquet_kv_metadata('input') WHERE file_name = 'other'");
        await Assert.That(rows.Count).IsEqualTo(0);
        rows = await Collect(source, "SELECT 'parquet_kv_metadata(''input'')' AS text FROM parquet_kv_metadata('input') LIMIT 1");
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(source.CanRead).IsTrue();
        foreach (var hex in new[] { "00", "590C00" })
        {
            await using var empty = Fixture(hex);
            await Assert.That((await Collect(empty, AllMetadata)).Count).IsEqualTo(0);
        }

        await using var binary = Fixture("591C1801FF18000000");
        rows = await Collect(binary, "SELECT key FROM parquet_kv_metadata('input')");
        await Assert.That(Convert.ToHexString((byte[])rows[0]["key"]!)).IsEqualTo("FF");
    }

    /// <summary>Rejects invalid sources, SQL and footer fields; supports cancellation.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task RejectsInvalidInputs()
    {
        await using var source = Fixture("00");
        await Assert.That(static () => Parquet.QueryKeyValueMetadataAsync(null!, string.Empty, default)).Throws<ArgumentNullException>();
        await Assert.That(() => source.QueryKeyValueMetadataAsync(null!, default)).Throws<ArgumentNullException>();
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.That(() => closed.QueryKeyValueMetadataAsync(string.Empty, default)).Throws<ArgumentException>();
        await using var nonseekable = new System.IO.Compression.DeflateStream(source, System.IO.Compression.CompressionMode.Decompress, true);
        await Assert.That(() => nonseekable.QueryKeyValueMetadataAsync(string.Empty, default)).Throws<ArgumentException>();
        foreach (var sql in new[]
        {
            "SELECT * FROM input",
            "SELECT * FROM parquet_kv_metadata('other')",
            "SELECT 'parquet_kv_metadata(''input'')' FROM input",
            "SELECT * FROM \"parquet_kv_metadata('input')\"",
            "DELETE FROM parquet_kv_metadata('input')",
            "SELECT * FROM parquet_kv_metadata('input') JOIN other ON file_name = file_name",
        })
        {
            await Assert.ThrowsAsync<FormatException>(() => Collect(source, sql));
        }

        await Assert.ThrowsAsync<ArgumentException>(() => Collect(source, "SELECT missing FROM parquet_kv_metadata('input')"));

        foreach (var hex in new[] { "591C0000", "591C15000000", "591C18016B15000000" })
        {
            await using var invalid = Fixture(hex);
            await Assert.ThrowsAsync<FormatException>(() => Collect(invalid, AllMetadata));
        }

        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        await using var entries = Fixture("592C18016B0018016B0000");
        await using (var completed = entries.QueryKeyValueMetadataAsync(AllMetadata, first.Token).GetAsyncEnumerator(second.Token))
        {
            var count = 0;
            while (await completed.MoveNextAsync())
            {
                count++;
            }

            await Assert.That(count).IsEqualTo(DuplicateCount);
        }

        await using (var iterator = entries.QueryKeyValueMetadataAsync(AllMetadata, first.Token).GetAsyncEnumerator(second.Token))
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            await first.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await iterator.MoveNextAsync());
        }

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var row in source.QueryKeyValueMetadataAsync(AllMetadata, first.Token))
            {
                _ = row;
            }
        });
    }

    /// <summary>Materializes a query.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> Collect(Stream source, string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in source.QueryKeyValueMetadataAsync(sql, default))
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Creates a compact footer fixture.</summary>
    /// <param name="hex">Footer bytes.</param>
    /// <returns>File stream.</returns>
    private static MemoryStream Fixture(string hex)
    {
        var footer = Convert.FromHexString(hex);
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        stream.Write(size);
        stream.Write("PAR1"u8);
        return stream;
    }
}
