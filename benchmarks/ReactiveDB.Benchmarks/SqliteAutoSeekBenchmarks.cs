// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Compression;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares an automatic index seek with filtering a complete index scan.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Expected row ID = {ExpectedRowId}")]
public class SqliteAutoSeekBenchmarks
{
    /// <summary>The automatic index for the fixture unique constraint.</summary>
    private const string IndexName = "sqlite_autoindex_automatic_1";

    /// <summary>The unique indexed value to find.</summary>
    private const string TargetKey = "one";

    /// <summary>The expected row identifier for the selected value.</summary>
    private const long ExpectedRowId = 1L;

    /// <summary>The expected number of matching records.</summary>
    private const int ExpectedCount = 1;

    /// <summary>The number of fields in each physical record.</summary>
    private const int FieldCount = 2;

    /// <summary>The indexed value position.</summary>
    private const int KeyPosition = 0;

    /// <summary>The row identifier position.</summary>
    private const int RowIdPosition = 1;

    /// <summary>The immutable database image.</summary>
    private byte[] _bytes = [];

    /// <summary>Loads the fixture and verifies both benchmark paths before measuring.</summary>
    /// <returns>The asynchronous setup operation.</returns>
    /// <exception cref="InvalidOperationException">A path returns an unexpected result.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        _bytes = Fixture();
        _ = await FullIndexScan();
        _ = await EqualitySeek();
    }

    /// <summary>Scans and filters the automatic index.</summary>
    /// <returns>The matching record count.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> FullIndexScan()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await CountAsync(snapshot.ReadIndexAsync(IndexName, CancellationToken.None), false);
    }

    /// <summary>Seeks directly to the selected automatic-index key.</summary>
    /// <returns>The matching record count.</returns>
    [Benchmark]
    public async Task<int> EqualitySeek()
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await CountAsync(snapshot.SeekIndexAsync(IndexName, [TargetKey], CancellationToken.None), true);
    }

    /// <summary>Consumes records and verifies the selected physical value and row identifier.</summary>
    /// <param name="rows">The physical index records.</param>
    /// <param name="seek">Whether all returned records must match the seek key.</param>
    /// <returns>The matching record count.</returns>
    /// <exception cref="InvalidOperationException">A returned record or matching count is unexpected.</exception>
    private static async Task<int> CountAsync(IAsyncEnumerable<IReadOnlyList<object?>> rows, bool seek)
    {
        var count = 0;
        await foreach (var row in rows)
        {
            if (row.Count != FieldCount)
            {
                throw new InvalidOperationException("Unexpected automatic index record shape.");
            }

            if (row[KeyPosition] is string key && string.Equals(key, TargetKey, StringComparison.Ordinal))
            {
                if (row[RowIdPosition] is not long id || id != ExpectedRowId)
                {
                    throw new InvalidOperationException("Unexpected automatic index row identifier.");
                }

                count++;
            }
            else if (seek)
            {
                throw new InvalidOperationException("Seek returned an unrelated key.");
            }
        }

        if (count != ExpectedCount)
        {
            throw new InvalidOperationException($"Expected {ExpectedCount} matching index records, received {count}.");
        }

        return count;
    }

    /// <summary>Expands the existing two-record automatic-index fixture.</summary>
    /// <returns>An independent database image.</returns>
    private static byte[] Fixture()
    {
        const string encoded =
            "G/8VAMTnW0v/n9nldyowwXaKrBOehHcDpLpvwhs6mjS1MaKq8oSsrLBnXHwJJ24JQokH/r3UrwUYvQ/wjwWWB9g2m8HL+9HCEQY4"
            + "x9FuOHNrwz4REuJonhJ6rpe51eryQun29H61cWqdfgUBEqNaA0gFPUFCAB4AEk87xdN3bR8A+R8AYv5HC+8hauAHtQ/teaF6cIuX"
            + "6Rb4W+Xu2+JteLQbafoTK2Zszej1bHZ53ejZbNJs6RJtnWe6VOb+5vi5+z/2uuODB1MyULducX25XK+lV2W8avprY+MLBg3C2Umv"
            + "ma21B4UI1a3BJhtrtuFKe5LlmxIpuLGIra7zTBdDwCc+0JszZsXo/RN7MPRinoEaHOTxgRqj+bxoZgAUdFOPr78d9Wy2BiD0KgAk"
            + "r8Df/MQrJGvGUvbGdseVb/ZCIbuipj3dC6lQyfhcSH+CPxG0RPayU3wGlRUAgt/Av/zWB8Z9ITrcRdWn6KieccDbp+BX8C+/yi/d"
            + "UHbQXVRFIDvi6tmeUBXH/rRb4AeuMEELr5Ek4Z+bJvxA3bjBVb8aXeuo48rqWVPLB9Fj5XVaXxIPvgGWXTNtVh7MAd9szsBDG/zI"
            + "JbTZJabpMFDXr7NgHLc9d9VT68odJZ9E7JF3fCD8YX7wIgqUuU6QzlizflK6vcKeuyoJcQWoWLzA3yQFEAFAGYTq3g1eqpKwMGLD"
            + "FL4ZMV8wXWH2BTrPGPHcT+QLC2NrRmf5xNiqeUCws64PMOvOAQ==";
        using var input = new MemoryStream(Convert.FromBase64String(encoded));
        using var decompressor = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        decompressor.CopyTo(output);
        return output.ToArray();
    }
}
