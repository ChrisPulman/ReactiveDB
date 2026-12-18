// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recovery scheduling and verification for many small committed deltas.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Path = {_path}")]
public class JournalRecoveryYieldBenchmarks
{
    /// <summary>Rows encoded in a single delta.</summary>
    private const int RowCount = 16;

    /// <summary>Persisted table.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Temporary file directory.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Registered row codec.</summary>
    private DatabaseSchema _schema = null!;

    /// <summary>Checkpoint location.</summary>
    private string _path = string.Empty;

    /// <summary>Gets or sets the number of small journal segments.</summary>
    [Params(1, 257)]
    public int SegmentCount { get; set; }

    /// <summary>Creates a checkpoint and a populated journal delta outside measurement.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _directory = Directory.CreateTempSubdirectory();
        _path = Path.Combine(_directory.FullName, "recovery.dbrx");
        _schema = new DatabaseSchema().Register(Items, JournalJsonContext.Default.Int32Array);
        await using var database = await DatabaseFile.OpenAsync(_path, _schema, CancellationToken.None).ConfigureAwait(false);
        _ = await database.WriteAsync(
            static (transaction, token) =>
            {
                _ = transaction.Create(Items);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None).ConfigureAwait(false);
        for (var segment = 0; segment < SegmentCount; segment++)
        {
            var start = segment * RowCount;
            _ = await database.WriteAsync(
                async (transaction, token) =>
                {
                    _ = await transaction.Open(Items).InsertAsync(Enumerable.Range(start, RowCount), token).ConfigureAwait(false);
                },
                CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Replays the complete delta with cancellation checks enabled.</summary>
    /// <returns>The materialized recovered row count.</returns>
    [Benchmark]
    public async Task<int> ReplayAsync()
    {
        using var cancellation = new CancellationTokenSource();
        await using var database = await DatabaseFile.OpenAsync(_path, _schema, cancellation.Token).ConfigureAwait(false);
        return database.Current.Open(Items).Current.Rows.Count;
    }

    /// <summary>Releases the cancellation source and removes temporary durable files.</summary>
    [GlobalCleanup]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => _directory.Delete(recursive: true);
}
