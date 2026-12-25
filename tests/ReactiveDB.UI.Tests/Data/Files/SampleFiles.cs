// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Writes small data files with nested fields, several blocks and special metadata.</summary>
internal static class SampleFiles
{
    /// <summary>Rows of the Parquet file.</summary>
    internal const int Rows = 5;

    /// <summary>Value in the Bloom filter.</summary>
    internal const long KnownValue = 42;

    /// <summary>Name of the first column.</summary>
    private const string Id = "id";

    /// <summary>Name of the nested column.</summary>
    private const string Place = "place";

    /// <summary>Writes a Parquet file with a nested column, field identifiers, metadata and three row groups.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Completion of the write.</returns>
    internal static async Task WriteParquetAsync(string path)
    {
        const int cityId = 3;
        const int groupSize = 2;
        var rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < Rows; index++)
        {
            var place = new Dictionary<string, object?> { ["city"] = $"city {index}", ["zone"] = index };
            rows[index] = new Dictionary<string, object?> { [Id] = index == 1 ? null : index + 1, [Place] = place };
        }

        ParquetField[] schema =
        [
            ParquetField.Scalar(Id, typeof(int)).WithFieldId(1),
            ParquetField.Struct(Place, [ParquetField.Scalar("city", typeof(string)).WithFieldId(cityId), ParquetField.Scalar("zone", typeof(int))]),
        ];
        var options = new ParquetWriteOptions { RowGroupSize = groupSize, Compression = ParquetCompression.Gzip, KeyValueMetadata = [new("writer", "tests"u8.ToArray())] };
        await using var file = File.Create(path);
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), schema, file, options, CancellationToken.None);
    }

    /// <summary>Writes a Parquet file whose Bloom filter contains one value.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Completion of the write.</returns>
    internal static async Task WriteBloomAsync(string path)
    {
        const int blockBytes = 32;

        // Footer with one row group and one column 'x' of 64-bit integers, whose filter starts at position 4.
        const string footer = "1502192C4806736368656D6115020015042500180178001602191C191C26001C1504191500191801781500160216101610260856" + "08155E0000161016020000";
        var filter = new ParquetBloomFilter(blockBytes);
        var value = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(value, KnownValue);
        filter.Add(value);
        await using var file = File.Create(path);
        await file.WriteAsync("PAR1"u8.ToArray());
        await file.WriteAsync(Convert.FromHexString("15401C1C00001C1C00001C1C000000"));
        await file.WriteAsync(filter.ToBytes());
        await file.WriteAsync(Convert.FromHexString(footer));
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length / sizeof(char));
        await file.WriteAsync(length);
        await file.WriteAsync("PAR1"u8.ToArray());
    }

    /// <summary>Writes an ORC file with two stripes.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Completion of the write.</returns>
    internal static async Task WriteOrcAsync(string path)
    {
        const int stripeRows = 2;
        await using var file = File.Create(path);
        object?[][] rows = [[1L, "a"], [stripeRows + 0L, null], [stripeRows + 1L, "c"]];
        await OrcFile.WriteAsync(file, [new(Id, OrcColumnKind.Long), new("name", OrcColumnKind.String)], rows.ToAsyncEnumerable(), stripeRows, CancellationToken.None);
    }

    /// <summary>Writes an Avro file with three fields.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Completion of the write.</returns>
    internal static async Task WriteAvroAsync(string path)
    {
        const string schema = """
            {"type":"record","name":"person","fields":[{"name":"id","type":"long"},{"name":"name","type":["null","string"],"default":null},
            {"name":"place","type":{"type":"record","name":"place","fields":[{"name":"city","type":"string"}]}}]}
            """;
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Id] = 1L, ["name"] = "Ann", [Place] = new Dictionary<string, object?> { ["city"] = "Bonn" } },
            new Dictionary<string, object?> { [Id] = 1L + 1, ["name"] = null, [Place] = new Dictionary<string, object?> { ["city"] = "Rome" } },
        ];
        await using var file = File.Create(path);
        await AvroFile.WriteAsync(file, schema, rows.ToAsyncEnumerable(), AvroCodec.Deflate, CancellationToken.None);
    }
}
