// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares full and projected indexed Avro reads over wide records.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Avro indexed column projection")]
public class AvroColumnBenchmarks
{
    /// <summary>Number of records in the generated container.</summary>
    private const int RecordCount = 4096;

    /// <summary>Number of records written per block.</summary>
    private const int BlockRecords = 256;

    /// <summary>Bytes in each binary and text payload.</summary>
    private const int PayloadLength = 512;

    /// <summary>Number of fields in a full record.</summary>
    private const int FullFieldCount = 3;

    /// <summary>Selected identifier field.</summary>
    private const string Id = "id";

    /// <summary>Binary payload field.</summary>
    private const string Binary = "payload";

    /// <summary>Text payload field.</summary>
    private const string Text = "label";

    /// <summary>Schema for the generated records.</summary>
    private const string Schema = """
        {"type":"record","name":"WideReading","fields":[
          {"name":"id","type":"long"},
          {"name":"payload","type":"bytes"},
          {"name":"label","type":"string"}
        ]}
        """;

    /// <summary>Repeated binary data included in each source record.</summary>
    private static readonly byte[] Payload = new byte[PayloadLength];

    /// <summary>Repeated text included in each source record.</summary>
    private static readonly string Label = new('x', PayloadLength);

    /// <summary>Container bytes prepared outside measurement.</summary>
    private byte[] _container = [];

    /// <summary>Immutable index prepared outside measurement.</summary>
    private AvroFileIndex _index = null!;

    /// <summary>Generates the file and checks both range readers before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The generated file or results differ from expectations.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, Schema, Records(), AvroCodec.None, BlockRecords, CancellationToken.None);
        _container = output.ToArray();
        _index = await AvroFile.ReadIndexAsync(output, CancellationToken.None);
        if (_index.RecordCount != RecordCount)
        {
            throw new InvalidOperationException("Unexpected Avro record count.");
        }

        await VerifyAsync(false);
        await VerifyAsync(true);
        const int divisor = 2;
        const long expected = (long)RecordCount * (RecordCount - 1) / divisor;
        if (await FullAsync() != expected || await ProjectedAsync() != expected)
        {
            throw new InvalidOperationException("Avro range checksum did not match.");
        }
    }

    /// <summary>Reads the complete range including binary and text fields.</summary>
    /// <returns>Identifier checksum.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> FullAsync()
    {
        await using var source = new MemoryStream(_container, writable: false);
        return await SumAsync(AvroFile.ReadRangeAsync(source, _index, 0, RecordCount, CancellationToken.None));
    }

    /// <summary>Reads the same range while materializing only the identifier.</summary>
    /// <returns>Identifier checksum.</returns>
    [Benchmark]
    public async Task<long> ProjectedAsync()
    {
        await using var source = new MemoryStream(_container, writable: false);
        return await SumAsync(AvroFile.ReadRangeColumnsAsync(
            source,
            _index,
            0,
            RecordCount,
            [Id],
            CancellationToken.None));
    }

    /// <summary>Checks both full-width payload fields.</summary>
    /// <param name="row">Decoded record.</param>
    /// <returns>Whether binary and text values match.</returns>
    private static bool HasPayload(IReadOnlyDictionary<string, object?> row) =>
        row[Binary] is byte[] binary && binary.AsSpan().SequenceEqual(Payload)
        && row[Text] is string text && text == Label;

    /// <summary>Checks a decoded record's order and selected field shape.</summary>
    /// <param name="row">Decoded record.</param>
    /// <param name="count">Expected ordinal.</param>
    /// <param name="projected">Whether only the identifier is selected.</param>
    /// <returns>Whether the record matches the fixture.</returns>
    private static bool Matches(IReadOnlyDictionary<string, object?> row, int count, bool projected) =>
        count < RecordCount && row[Id] is long id && id == count
        && row.Count == (projected ? 1 : FullFieldCount) && (projected || HasPayload(row));

    /// <summary>Accumulates the identifier column from a range reader.</summary>
    /// <param name="rows">Decoded records.</param>
    /// <returns>Identifier checksum.</returns>
    private static async Task<long> SumAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        long sum = 0;
        await foreach (var row in rows)
        {
            sum += (long)row[Id]!;
        }

        return sum;
    }

    /// <summary>Produces numbered wide records for the benchmark fixture.</summary>
    /// <returns>Source records in order.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RecordCount; index++)
        {
            yield return new Dictionary<string, object?> { [Id] = (long)index, [Binary] = Payload, [Text] = Label };
        }
    }

    /// <summary>Verifies record order, output shape and full payload values.</summary>
    /// <param name="projected">Whether to read only the identifier.</param>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">A record does not match the fixture.</exception>
    private async Task VerifyAsync(bool projected)
    {
        await using var source = new MemoryStream(_container, writable: false);
        var rows = projected
            ? AvroFile.ReadRangeColumnsAsync(source, _index, 0, RecordCount, [Id], CancellationToken.None)
            : AvroFile.ReadRangeAsync(source, _index, 0, RecordCount, CancellationToken.None);
        var count = 0;
        await foreach (var row in rows)
        {
            if (!Matches(row, count, projected))
            {
                throw new InvalidOperationException("Unexpected Avro projected record.");
            }

            count++;
        }

        if (count != RecordCount)
        {
            throw new InvalidOperationException("Unexpected Avro projected record count.");
        }
    }
}
