// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures public live-scan construction for offset and one- or three-key seek pagination.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite pagination query construction")]
public class LiveScanSeekBenchmarks
{
    /// <summary>Target relation.</summary>
    private const string Table = "telemetry";

    /// <summary>Number of requested result rows.</summary>
    private const int PageSize = 100;

    /// <summary>Representative pagination position.</summary>
    private const long Position = 10_000;

    /// <summary>Database whose provider must remain unopened during query construction.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Offset request with one ordering key.</summary>
    private RelationalScan _offset = null!;

    /// <summary>Seek request with one ordering key.</summary>
    private RelationalScan _oneKey = null!;

    /// <summary>Seek request with three mixed-direction ordering keys.</summary>
    private RelationalScan _threeKeys = null!;

    /// <summary>Prepares immutable option inputs and checks that construction never opens a connection.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _database = new(static () => throw new InvalidOperationException("Construction must not open a provider connection."));
        _offset = new() { Columns = ["id"], OrderBy = [new("id", false)], Offset = Position, Limit = PageSize };
        _oneKey = new() { Columns = ["id"], OrderBy = [new("id", false)], After = [Position], Limit = PageSize };
        _threeKeys = new() { Columns = ["id"], OrderBy = [new("sensor", false), new("timestamp", true), new("id", false)], After = ["temperature", Position, Position], Limit = PageSize };
        _ = Offset();
        _ = SeekOneKey();
        _ = SeekThreeKeys();
    }

    /// <summary>Constructs an offset scan without enumerating its result.</summary>
    /// <returns>Deferred live scan.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Offset() =>
        SqliteLive.ScanAsync(_database, Table, "main", _offset, CancellationToken.None);

    /// <summary>Constructs an exclusive single-key seek scan without enumeration.</summary>
    /// <returns>Deferred live scan.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SeekOneKey() =>
        SqliteLive.ScanAsync(_database, Table, "main", _oneKey, CancellationToken.None);

    /// <summary>Constructs an exclusive three-key seek scan without enumeration.</summary>
    /// <returns>Deferred live scan.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SeekThreeKeys() =>
        SqliteLive.ScanAsync(_database, Table, "main", _threeKeys, CancellationToken.None);
}
