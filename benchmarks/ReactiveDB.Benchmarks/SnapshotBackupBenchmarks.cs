// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures standalone checkpoint publication.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Version = {_snapshot.Version}")]
public class SnapshotBackupBenchmarks
{
    /// <summary>Destination directory.</summary>
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    /// <summary>Captured immutable source.</summary>
    private DatabaseSnapshot _snapshot = null!;

    /// <summary>Creates the source catalog.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _ = Directory.CreateDirectory(_directory);
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
        _snapshot = database.Current;
    }

    /// <summary>Publishes then removes one complete checkpoint.</summary>
    /// <returns>Publication completion.</returns>
    [Benchmark]
    public async Task Backup()
    {
        var path = Path.Combine(_directory, "backup.dbrx");
        await DatabaseBackup.WriteAsync(_snapshot, path, new(), CancellationToken.None);
        File.Delete(path);
    }

    /// <summary>Removes benchmark artifacts.</summary>
    [GlobalCleanup]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => Directory.Delete(_directory, true);
}
