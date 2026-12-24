// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares named table filtering with fetching rows through a secondary index.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rows selected = {Count}")]
public class SqliteNamedIndexBenchmarks
{
    /// <summary>First sensor in the last quarter of the fixture.</summary>
    private const long Sensor = 18;

    /// <summary>Last tick in each sensor group.</summary>
    private const long Last = 9;

    /// <summary>Provider-created image shared by both methods.</summary>
    private readonly byte[] _data = SqliteConstraintFixture.Data();

    /// <summary>Equivalent data with an expression index on the absolute values.</summary>
    private readonly byte[] _magnitude = SqliteMagnitudeFixture.Data();

    /// <summary>Gets or sets a value indicating whether to use indexed magnitudes of the nonnegative fixture values.</summary>
    [Params(false, true)]
    public bool Computed { get; set; }

    /// <summary>Gets or sets the requested number of ticks.</summary>
    [Params(1, 10)]
    public int Count { get; set; }

    /// <summary>Filters a complete scan of the owning table.</summary>
    /// <returns>Sum of the selected ticks.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> Scan()
    {
        await using var stream = new MemoryStream(Computed ? _magnitude : _data, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await VerifyAsync(snapshot.ReadNamedRowsAsync("events", CancellationToken.None), false);
    }

    /// <summary>Traverses the selected secondary interval and resolves its rowids.</summary>
    /// <returns>Sum of the selected ticks.</returns>
    [Benchmark]
    public async Task<long> Seek()
    {
        await using var stream = new MemoryStream(Computed ? _magnitude : _data, false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = snapshot.ReadNamedIndexRangeAsync(
            Computed ? SqliteMagnitudeFixture.IndexName : SqliteConstraintFixture.IndexName,
            [Sensor, Last],
            [Sensor, Last - Count + 1],
            CancellationToken.None);
        return await VerifyAsync(rows, true);
    }

    /// <summary>Checks the same result set in table or index order.</summary>
    /// <param name="rows">Named source stream.</param>
    /// <param name="bounded">Whether unrelated rows are invalid.</param>
    /// <returns>Sum of ticks.</returns>
    /// <exception cref="InvalidOperationException">The selected rows differ from the fixture.</exception>
    private async Task<long> VerifyAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, bool bounded)
    {
        var count = 0;
        var sum = 0L;
        await foreach (var row in rows)
        {
            if (row["sensor"] is Sensor && row["tick"] is long tick && tick > Last - Count)
            {
                var expected = bounded ? Last - count : Last - Count + 1 + count;
                if (tick != expected)
                {
                    throw new InvalidOperationException("Unexpected tick sequence.");
                }

                count++;
                sum += tick;
            }
            else if (bounded)
            {
                throw new InvalidOperationException("Unrelated secondary result.");
            }
        }

        if (count != Count)
        {
            throw new InvalidOperationException("Unexpected secondary result count.");
        }

        return sum;
    }
}
