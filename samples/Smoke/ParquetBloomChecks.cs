// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks Bloom writing, physical probing and SQL pruning through public package APIs.</summary>
internal static class ParquetBloomChecks
{
    /// <summary>Column shared by writer, probe and SQL reader.</summary>
    private const string Column = "x";

    /// <summary>Absent value strictly between the group's minimum and maximum.</summary>
    private const int Absent = 42;

    /// <summary>Maximum stored value.</summary>
    private const int Maximum = 1000;

    /// <summary>Writes one group and verifies Bloom-only exclusion while retaining present values.</summary>
    /// <returns>Whether all public writer, probe and scan checks succeed.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int filterBytes = 1024;
        const int groupRows = 2;
        IReadOnlyDictionary<string, object?>[] rows =
        [new Dictionary<string, object?> { [Column] = 1 }, new Dictionary<string, object?> { [Column] = Maximum }];
        ParquetField[] fields = [ParquetField.Scalar(Column, typeof(int))];
        await using var stream = new MemoryStream();
        var writeOptions = new ParquetWriteOptions { RowGroupSize = groupRows, BloomFilterBytes = filterBytes };
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, writeOptions, CancellationToken.None);
        var bytes = stream.ToArray();
        var physical = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(physical, Absent);
        stream.Position = 0;
        var absent = await Parquet.ProbeBloomFiltersAsync(stream, [Column], physical, CancellationToken.None);
        BinaryPrimitives.WriteInt32LittleEndian(physical, 1);
        stream.Position = 0;
        var present = await Parquet.ProbeBloomFiltersAsync(stream, [Column], physical, CancellationToken.None);
        if (absent.Count != 1 || absent[0] != false || present.Count != 1 || present[0] != true)
        {
            return false;
        }

        var pruned = await ScanAsync(bytes, Absent, true);
        var unpruned = await ScanAsync(bytes, Absent, false);
        var retained = await ScanAsync(bytes, 1, true);
        return pruned == (1, 1, 0, 0) && unpruned == (1, 0, 0, 0) && retained == (1, 0, 1, 1);
    }

    /// <summary>Records group decisions and consumes the equality-filtered output.</summary>
    /// <param name="bytes">Written Parquet container.</param>
    /// <param name="value">Equality operand.</param>
    /// <param name="bloom">Whether Bloom pruning is enabled.</param>
    /// <returns>Visited groups, skipped groups, output rows and value sum.</returns>
    private static async Task<(int Visited, int Skipped, int Count, int Sum)> ScanAsync(byte[] bytes, int value, bool bloom)
    {
        var visited = 0;
        var skipped = 0;
        void Visit(int _, bool skip)
        {
            visited++;
            if (skip)
            {
                skipped++;
            }
        }

        var options = new ParquetScanOptions { EnableBloomFilterPruning = bloom, RowGroupVisited = Visit };
        await using var stream = new MemoryStream(bytes, writable: false);
        var count = 0;
        var sum = 0;
        await foreach (var row in stream.QueryParquetAsync($"SELECT x FROM read_parquet('input') WHERE x = {value}", null, options, CancellationToken.None))
        {
            count++;
            sum += (int)row[Column]!;
        }

        return (visited, skipped, count, sum);
    }
}
