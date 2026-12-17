// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures validated replay of a typed table delta.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Path = {_path}")]
public class JournalGuardBenchmarks
{
    /// <summary>Persisted integer definition.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Registered generated row codec.</summary>
    private readonly DatabaseSchema _schema = new DatabaseSchema().Register(Items, JournalJsonContext.Default.Int32Array);

    /// <summary>Isolated files.</summary>
    private DirectoryInfo _directory = null!;

    /// <summary>Database checkpoint path.</summary>
    private string _path = string.Empty;

    /// <summary>Publishes a checkpoint and a typed journal delta.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int secondKey = 2;
        _directory = Directory.CreateTempSubdirectory();
        _path = Path.Combine(_directory.FullName, "data.dbrx");
        await using var file = await DatabaseFile.OpenAsync(_path, _schema, CancellationToken.None).ConfigureAwait(false);
        _ = await file.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Create(Items).InsertAsync([1], token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
        _ = await file.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Open(Items).InsertAsync([secondKey], token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Recovers and materializes the resulting index.</summary>
    /// <returns>Recovered row count.</returns>
    [Benchmark]
    public async Task<int> ReplayAsync()
    {
        await using var file = await DatabaseFile.OpenAsync(_path, _schema, CancellationToken.None).ConfigureAwait(false);
        return file.Current.Open(Items).Current.Rows.Count;
    }

    /// <summary>Removes benchmark storage.</summary>
    [GlobalCleanup]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => _directory.Delete(recursive: true);
}
