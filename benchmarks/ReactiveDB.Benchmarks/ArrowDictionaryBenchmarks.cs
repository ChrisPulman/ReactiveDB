// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures reading a dictionary-encoded Arrow IPC stream.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Arrow dictionary ({_encoded.Length} bytes)")]
public class ArrowDictionaryBenchmarks
{
    /// <summary>Dictionary field name.</summary>
    private const string Column = "tag";

    /// <summary>Deterministic Apache Arrow C# fixture with Int32 indices [0, 1, 0] into the UTF-8 dictionary ["x", "y"].</summary>
    /// <remarks>See tests/ReactiveDB.Tests/Fixtures/ArrowIpc/dictionary.arrows and its provenance.</remarks>
    private byte[] _encoded = [];

    /// <summary>Verifies that the fixture decodes to the expected values before measuring.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Missing or inconsistent fixture.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const int count = 3;
        const int last = 2;
        await using var fixture = typeof(ArrowDictionaryBenchmarks).Assembly.GetManifestResourceStream("dictionary.arrows") ?? throw new InvalidOperationException("Missing dictionary fixture.");
        _encoded = new byte[fixture.Length];
        await fixture.ReadExactlyAsync(_encoded).ConfigureAwait(false);
        await using var stream = new MemoryStream(_encoded, false);
        var rows = await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        if (rows.Length != count || !Equals(rows[0][Column], "x") || !Equals(rows[1][Column], "y") || !Equals(rows[last][Column], "x"))
        {
            throw new InvalidOperationException("The Arrow dictionary fixture did not decode as expected.");
        }
    }

    /// <summary>Reads the dictionary into managed columns.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> ReadBatches()
    {
        await using var stream = new MemoryStream(_encoded, false);
        return (await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync()).Length;
    }

    /// <summary>Reads the dictionary batch and materializes the decoded rows.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> Read()
    {
        await using var stream = new MemoryStream(_encoded, false);
        return await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).CountAsync();
    }
}
