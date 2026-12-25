// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Parquet queries that end with a line break read only the data that they need.</summary>
public sealed class ParquetLineBreakTests
{
    /// <summary>Field that the queries select.</summary>
    private const string Reading = "reading";

    /// <summary>Field that the queries do not select.</summary>
    private const string Payload = "payload";

    /// <summary>Value in the second row group.</summary>
    private const int Second = 2;

    /// <summary>Whole-file limit, which Parquet streams do not use.</summary>
    private const int WholeFileLimit = 1_024;

    /// <summary>Skips the row group that cannot match.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StreamsSkipRowGroups() => ParquetScanFixture.CheckAsync("x = 42\n", "SR");

    /// <summary>Skips the row group of a file that cannot match.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesSkipRowGroups()
    {
        using var root = new TransferRoot();
        await using (var stream = File.Create(root.Combine("input.parquet")))
        {
            var schema = new Dictionary<string, Type> { [Reading] = typeof(int) };
            IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Reading] = 1 }, new Dictionary<string, object?> { [Reading] = Second }];
            await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, new ParquetWriteOptions { RowGroupSize = 1 }, CancellationToken.None);
        }

        var visits = new List<bool>();
        var options = new FileQueryOptions(WholeFileLimit) { ParquetScan = new ParquetScanOptions { RowGroupVisited = (_, skipped) => visits.Add(skipped) } };
        var row = await root.Database.QueryFilesSqlAsync("SELECT reading\nFROM read_parquet('input.parquet')\nWHERE reading = 1\n", options, CancellationToken.None).SingleAsync();
        await Assert.That(row[Reading]).IsEqualTo(1);
        await Assert.That(string.Join(',', visits)).IsEqualTo("False,True");
    }

    /// <summary>Does not read the other fields of a nested file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StreamsReadOnlySelectedFields()
    {
        ParquetField[] fields = [ParquetField.Struct("g", [ParquetField.Scalar(Reading, typeof(int)), ParquetField.Scalar(Payload, typeof(string))])];
        var group = new Dictionary<string, object?> { [Reading] = 1, [Payload] = "unused" };
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["g"] = group }];
        await using var source = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, CancellationToken.None);
        await using var guarded = await ParquetDeniedChunkStream.CreateAsync(source, Payload);
        var row = await Parquet.QueryParquetAsync(guarded, "SELECT g.reading FROM read_parquet('input')\n", CancellationToken.None).SingleAsync();
        await Assert.That(row["g.reading"]).IsEqualTo(1);
    }
}
