// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares general tagged union decoding with equivalent nullable integer decoding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Avro general versus nullable union")]
public class AvroUnionBenchmarks
{
    /// <summary>Number of integer records in both containers.</summary>
    private const int RowCount = 4096;

    /// <summary>Shared column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Record schema requiring explicit union tags.</summary>
    private const string GeneralSchema = """
        {"type":"record","name":"General","fields":[{"name":"value","type":["int","string"]}]}
        """;

    /// <summary>Record schema retaining the nullable raw-value contract.</summary>
    private const string NullableSchema = """
        {"type":"record","name":"Nullable","fields":[{"name":"value","type":["null","int"]}]}
        """;

    /// <summary>Encoded general union fixture.</summary>
    private byte[] _general = [];

    /// <summary>Encoded nullable union fixture.</summary>
    private byte[] _nullable = [];

    /// <summary>Creates matching integer rows using the appropriate branch representation.</summary>
    /// <param name="tagged">Whether to wrap the integer in an explicit union tag.</param>
    /// <returns>Integer record stream.</returns>
    public static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(bool tagged)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RowCount; index++)
        {
            yield return new Dictionary<string, object?> { [ValueColumn] = tagged ? (object)new AvroUnion(0, index) : index };
        }
    }

    /// <summary>Builds both containers and verifies every decoded integer and branch tag.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Union decoding differs from the encoded integer sequence.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var general = new MemoryStream();
        await using var nullable = new MemoryStream();
        await AvroFile.WriteAsync(general, GeneralSchema, Records(true), AvroCodec.None, CancellationToken.None);
        await AvroFile.WriteAsync(nullable, NullableSchema, Records(false), AvroCodec.None, CancellationToken.None);
        _general = general.ToArray();
        _nullable = nullable.ToArray();
        var tagged = await GeneralUnion();
        var raw = await NullableUnion();
        if (tagged.Length != RowCount || raw.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected Avro union fixture count.");
        }

        for (var index = 0; index < RowCount; index++)
        {
            if (tagged[index][ValueColumn] is not AvroUnion union || union.BranchIndex != 0
                || !Equals(union.Value, index) || !Equals(raw[index][ValueColumn], index))
            {
                throw new InvalidOperationException("Unexpected decoded Avro union integer.");
            }
        }
    }

    /// <summary>Materializes general int/string union records with explicit tags.</summary>
    /// <returns>Decoded tagged records.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> GeneralUnion()
    {
        await using var stream = new MemoryStream(_general, writable: false);
        return await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Materializes equivalent integers through the nullable union fast path.</summary>
    /// <returns>Decoded raw-value records.</returns>
    [Benchmark(Baseline = true)]
    public async Task<IReadOnlyDictionary<string, object?>[]> NullableUnion()
    {
        await using var stream = new MemoryStream(_nullable, writable: false);
        return await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
    }
}
