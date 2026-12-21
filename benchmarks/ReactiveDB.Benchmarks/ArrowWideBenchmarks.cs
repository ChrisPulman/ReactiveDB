// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures managed reading and reexport of a LargeUtf8 Arrow stream.</summary>
[System.Diagnostics.DebuggerDisplay("Arrow LargeUtf8 IPC")]
[MemoryDiagnoser]
public class ArrowWideBenchmarks
{
    /// <summary>Independent LargeUtf8 fixture from tests/ReactiveDB.Tests/Fixtures/ArrowIpc/large-utf8.arrows.</summary>
    private const string Fixture = "/////2AAAAAQAAAAAAAKAAwABgAFAAgACgAAAAABBAAMAAAACAAIAAAABAAIAAAABAAAAAEAAAAQAAAADAAQAAgABgAHAAwADAAAAAAAARQQAAAACAAAAAQABAAEAAAAAwAAAGJpZwD/////mAAAABQAAAAAAAAADAAWAAYABQAIAAwADAAAAAADBAAYAAAAgAAAAAAAAAAAAAoAGAAMAAQACAAKAAAATAAAABAAAAABAAAAAAAAAAAAAAADAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAABAAAAAAAAAAEAAAAAAAAAAAAAAAAEAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAHoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAD/////AAAAAA==";

    /// <summary>Encoded fixture shared by read invocations.</summary>
    private byte[] _encoded = [];

    /// <summary>Decoded fixture shared by export invocations.</summary>
    private ArrowManagedBatch _batch = null!;

    /// <summary>Checks the independent fixture and the managed reexport before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The decoded fixture or reexport differs from the expected value.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        _encoded = Convert.FromBase64String(Fixture);
        await using var input = new MemoryStream(_encoded, false);
        _batch = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        Validate(_batch);
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_batch, output, CancellationToken.None);
        output.Position = 0;
        Validate(await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync());
    }

    /// <summary>Reads the LargeUtf8 stream into a managed batch.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> Read()
    {
        await using var input = new MemoryStream(_encoded, false);
        return (await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync()).Length;
    }

    /// <summary>Reexports the managed batch to an Arrow stream.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> Export()
    {
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_batch, output, CancellationToken.None);
        return output.Length;
    }

    /// <summary>Checks the decoded schema and value.</summary>
    /// <param name="batch">Batch to validate.</param>
    /// <exception cref="InvalidOperationException">The batch does not contain the expected value.</exception>
    private static void Validate(ArrowManagedBatch batch)
    {
        if (batch.Length != 1 || batch.ColumnCount != 1 || batch.GetName(0) != "big" || !Equals(batch.GetValue(0, 0), "z"))
        {
            throw new InvalidOperationException("The Arrow LargeUtf8 fixture did not round-trip as expected.");
        }
    }
}
