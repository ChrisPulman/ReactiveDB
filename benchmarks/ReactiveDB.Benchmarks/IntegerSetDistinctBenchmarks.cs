// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares integer batch key distinctness with nullable device ID row distinctness.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Integer batch device ID distinctness")]
public class IntegerSetDistinctBenchmarks
{
    /// <summary>The column containing the device ID used for distinctness.</summary>
    private readonly ReadOnlyMemory<int> _keyColumns = new[] { 0 };

    /// <summary>Prebuilt device ID and payload batches.</summary>
    private IAsyncEnumerable<IntegerSetBatch> _batches = null!;

    /// <summary>Equivalent prebuilt device ID and payload rows.</summary>
    private IAsyncEnumerable<(int? DeviceId, int Payload)> _rows = null!;

    /// <summary>Gets or sets the number of input rows.</summary>
    [Params(128, 4097)]
    public int Size { get; set; }

    /// <summary>Creates repeated nullable device IDs with different payloads.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int BitsPerWord = 64;
        const int DistinctDeviceIds = 17;
        const int DeviceIdNullInterval = 7;
        var deviceIds = new int[Size];
        var payloads = new int[Size];
        var validity = new ulong[(Size + BitsPerWord - 1) / BitsPerWord];
        var rows = new (int? DeviceId, int Payload)[Size];
        for (var index = 0; index < Size; index++)
        {
            deviceIds[index] = index % DistinctDeviceIds;
            payloads[index] = index;
            rows[index].Payload = payloads[index];
            if (index % DeviceIdNullInterval == 0)
            {
                continue;
            }

            validity[index / BitsPerWord] |= 1UL << (index % BitsPerWord);
            rows[index].DeviceId = deviceIds[index];
        }

        IntegerSetBatch[] batches = [new(new IntegerBatch(deviceIds, validity, null), new IntegerBatch(payloads, default, null))];
        _batches = batches.ToAsyncEnumerable();
        _rows = rows.ToAsyncEnumerable();
    }

    /// <summary>Counts rows emitted by batch distinctness on the device ID column.</summary>
    /// <returns>The number of resulting logical rows.</returns>
    [Benchmark]
    public async ValueTask<int> Batches()
    {
        var count = 0;
        await foreach (var batch in _batches.DistinctByBatchesAsync(_keyColumns, CancellationToken.None).ConfigureAwait(false))
        {
            count += batch.Count;
        }

        return count;
    }

    /// <summary>Counts rows emitted by equivalent nullable device ID row distinctness.</summary>
    /// <returns>The number of resulting rows.</returns>
    [Benchmark(Baseline = true)]
    public async ValueTask<int> Rows()
    {
        var count = 0;
        await foreach (var row in _rows.DistinctBy(static row => row.DeviceId).ConfigureAwait(false))
        {
            count++;
        }

        return count;
    }
}
