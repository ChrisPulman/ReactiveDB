// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares Delta transaction-log summary and individual action scans over reusable in-memory bytes.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Delta history actions={ActionCount}")]
public class DeltaHistoryBenchmarks
{
    /// <summary>Encoded single-version transaction log reused by both scans.</summary>
    private byte[] _log = [];

    /// <summary>Gets or sets the number of add actions following the commit metadata.</summary>
    [Params(1024, 16_384)]
    public int ActionCount { get; set; }

    /// <summary>Prepares a deterministic transaction log and verifies summary and action counts.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Log scans return inconsistent counts or metadata.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var text = new StringBuilder("{\"commitInfo\":{\"operation\":\"WRITE\",\"userName\":\"telemetry\"}}\n");
        for (var index = 0; index < ActionCount; index++)
        {
            _ = text.Append($"{{\"add\":{{\"path\":\"sensor-{index}.parquet\",\"dataChange\":true}}}}\n");
        }

        _log = Encoding.UTF8.GetBytes(text.ToString());
        var summary = await Summary();
        if (summary.Version != 0 || summary.ActionCount != ActionCount + 1 || summary.AddedFiles != ActionCount
            || summary.RemovedFiles != 0 || summary.ChangeFiles != 0 || summary.Operation != "WRITE"
            || await Actions() != ActionCount + 1)
        {
            throw new InvalidOperationException("Unexpected Delta transaction-log benchmark counts.");
        }
    }

    /// <summary>Parses all log lines and materializes the single commit summary.</summary>
    /// <returns>Detached commit summary.</returns>
    [Benchmark]
    public async Task<DeltaLakeCommit> Summary() =>
        await DeltaLakeHistory.ReadAsync(0, 0, Resolve, CancellationToken.None).SingleAsync();

    /// <summary>Streams every action and consumes its ordinal to retain observable decoding work.</summary>
    /// <returns>Number of decoded actions.</returns>
    /// <exception cref="InvalidOperationException">An action ordinal was inconsistent.</exception>
    [Benchmark]
    public async Task<long> Actions()
    {
        long count = 0;
        await foreach (var action in DeltaLakeHistory.ReadActionsAsync(0, 0, Resolve, CancellationToken.None))
        {
            if (action.Ordinal != count)
            {
                throw new InvalidOperationException("Unexpected Delta action ordinal.");
            }

            count++;
        }

        return count;
    }

    /// <summary>Returns a fresh stream over stable bytes without copying or opening data files.</summary>
    /// <param name="path">Requested version-log path.</param>
    /// <param name="token">Resolver cancellation.</param>
    /// <returns>Fresh transaction-log stream.</returns>
    private ValueTask<Stream> Resolve(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(new MemoryStream(_log, writable: false));
    }
}
