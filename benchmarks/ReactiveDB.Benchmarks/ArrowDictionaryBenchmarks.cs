// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares plain and dictionary-encoded Arrow IPC streams.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Arrow dictionary ({_encoded.Length} bytes)")]
public class ArrowDictionaryBenchmarks
{
    /// <summary>Dictionary field name.</summary>
    private const string Column = "tag";

    /// <summary>Numeric reading field name.</summary>
    private const string ReadingColumn = "reading";

    /// <summary>Number of sensor readings, spanning multiple record batches.</summary>
    private const int RowCount = 4097;

    /// <summary>Number of distinct repeated sensor tags.</summary>
    private const int SensorCount = 16;

    /// <summary>Maximum dictionary entry count.</summary>
    private const int DictionaryCapacity = 128;

    /// <summary>Divisor used to generate fractional readings.</summary>
    private const double ReadingDivisor = 10;

    /// <summary>Schema shared by the plain and dictionary measurements.</summary>
    private static readonly Dictionary<string, Type> Columns = new() { [Column] = typeof(string), [ReadingColumn] = typeof(double) };

    /// <summary>Dictionary encoding used for the sensor tags.</summary>
    private static readonly ArrowDictionaryEncoding Encoding = new([Column], DictionaryCapacity);

    /// <summary>Sensor rows reused by both writer measurements.</summary>
    private IReadOnlyDictionary<string, object?>[] _rows = [];

    /// <summary>Plain encoded sensor readings.</summary>
    private byte[] _plain = [];

    /// <summary>Dictionary-encoded sensor readings.</summary>
    private byte[] _dictionary = [];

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

        var tags = new string[SensorCount];
        for (var index = 0; index < tags.Length; index++)
        {
            tags[index] = $"sensor-{index}";
        }

        _rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = new Dictionary<string, object?> { [Column] = tags[index % SensorCount], [ReadingColumn] = index / ReadingDivisor };
        }

        await using var plain = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, plain, CancellationToken.None);
        _plain = plain.ToArray();

        await using var dictionary = new MemoryStream();
        _ = await ArrowIpc.WriteDictionaryStreamAsync(_rows.ToAsyncEnumerable(), Columns, Encoding, dictionary, CancellationToken.None);
        _dictionary = dictionary.ToArray();
    }

    /// <summary>Measures writing plain sensor readings.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WritePlain()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures writing dictionary-encoded sensor tags and plain readings.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteDictionary()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteDictionaryStreamAsync(_rows.ToAsyncEnumerable(), Columns, Encoding, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures reading plain sensor batches.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadPlainBatches() => ReadSensorBatchesAsync(_plain);

    /// <summary>Measures reading dictionary-encoded sensor batches.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadDictionaryBatches() => ReadSensorBatchesAsync(_dictionary);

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

    /// <summary>Reads all batches in a sensor stream.</summary>
    /// <param name="encoded">Encoded stream bytes.</param>
    /// <returns>The decoded row count.</returns>
    private static async Task<int> ReadSensorBatchesAsync(byte[] encoded)
    {
        await using var stream = new MemoryStream(encoded, false);
        var count = 0;
        await foreach (var batch in ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None))
        {
            count += batch.Length;
        }

        return count;
    }
}
