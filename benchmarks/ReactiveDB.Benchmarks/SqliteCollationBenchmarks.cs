// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures repeated composite point reads on a single open snapshot with ASCII tags.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Registered = {Registered}")]
public class SqliteCollationBenchmarks
{
    /// <summary>Leading numeric key.</summary>
    private const long Sensor = 10;

    /// <summary>Open reader reused throughout the benchmark.</summary>
    private SqliteSnapshot? _snapshot;

    /// <summary>Gets or sets a value indicating whether to register an equivalent comparison for these ASCII keys.</summary>
    [Params(false, true)]
    public bool Registered { get; set; }

    /// <summary>Opens the shared fixture and optionally installs the application comparator.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task OpenAsync()
    {
        _snapshot = await SqliteSnapshot.OpenAsync(new MemoryStream(SqliteSeekFixture.Data(), false), false, CancellationToken.None);
        if (Registered)
        {
            _snapshot.RegisterCollation("NOCASE", static (left, right) => string.Compare(left, right, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Finds a descending suffix through a case-insensitive lookup.</summary>
    /// <returns>Matching rowid.</returns>
    /// <exception cref="InvalidOperationException">The result differs from the fixture.</exception>
    [Benchmark]
    public async Task<long> Seek()
    {
        const long expected = 228;
        var snapshot = _snapshot ?? throw new InvalidOperationException("Missing SQLite snapshot.");
        var result = await snapshot.SeekIndexAsync("ix_mix", [Sensor, "T7"], CancellationToken.None).SingleAsync();
        return result is [Sensor, "t7", expected] ? expected : throw new InvalidOperationException("Unexpected SQLite tag result.");
    }

    /// <summary>Closes the snapshot and its owned stream.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async Task CloseAsync()
    {
        if (_snapshot is not null)
        {
            await _snapshot.DisposeAsync();
        }
    }
}
