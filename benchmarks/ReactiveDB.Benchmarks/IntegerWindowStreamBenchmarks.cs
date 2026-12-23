// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures asynchronous integer windows crossing multiple physical batch boundaries.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Integer window stream batch rows={BatchRows}")]
public class IntegerWindowStreamBenchmarks
{
    /// <summary>Total logical rows in the stream.</summary>
    private const int RowCount = 8192;

    /// <summary>Preceding rows retained in each frame.</summary>
    private const int Preceding = 31;

    /// <summary>Following rows required by each frame.</summary>
    private const int Following = 16;

    /// <summary>Stable telemetry input prepared outside measurement.</summary>
    private int[] _values = [];

    /// <summary>Gets or sets the physical input batch size.</summary>
    [Params(128, 1024)]
    public int BatchRows { get; set; }

    /// <summary>Prepares signed telemetry and checks every streamed sum through an independent checksum.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The stream changes window count or checksums.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int period = 101;
        const int midpoint = 50;
        _values = new int[RowCount];
        for (var index = 0; index < RowCount; index++)
        {
            _values[index] = (index % period) - midpoint;
        }

        long expected = 0;
        long expectedFrames = 0;
        for (var row = 0; row < RowCount; row++)
        {
            var first = Math.Max(0, row - Preceding);
            var last = Math.Min(RowCount - 1, row + Following);
            expectedFrames += last - first + 1;
            for (var index = first; index <= last; index++)
            {
                expected += _values[index];
            }
        }

        var result = await Stream();
        if (result.Count != RowCount || result.Sum != expected || result.FrameRows != expectedFrames)
        {
            throw new InvalidOperationException("Unexpected cross-batch integer window checksum.");
        }
    }

    /// <summary>Consumes all asynchronously produced windows without materializing them.</summary>
    /// <returns>Output count, sum checksum and frame-row checksum.</returns>
    [Benchmark]
    public async Task<(int Count, long Sum, long FrameRows)> Stream()
    {
        var count = 0;
        long sum = 0;
        long frameRows = 0;
        await foreach (var window in Batches().WindowsAsync(Preceding, Following, CancellationToken.None))
        {
            count++;
            sum += window.Sum.GetValueOrDefault();
            frameRows += window.RowCount;
        }

        return (count, sum, frameRows);
    }

    /// <summary>Enumerates independently repeatable batches over stable input memory.</summary>
    /// <param name="token">Consumer cancellation.</param>
    /// <returns>Borrowed integer batches.</returns>
    private async IAsyncEnumerable<IntegerBatch> Batches([EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var offset = 0; offset < _values.Length; offset += BatchRows)
        {
            token.ThrowIfCancellationRequested();
            yield return new(_values.AsMemory(offset, Math.Min(BatchRows, _values.Length - offset)), null, null);
        }
    }
}
