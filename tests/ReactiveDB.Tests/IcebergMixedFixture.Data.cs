// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates mixed-format Iceberg snapshot fixtures.</summary>
internal static partial class IcebergMixedFixture
{
    /// <summary>Second integer field value.</summary>
    private const int SecondValue = 2;

    /// <summary>Creates an Avro data file with one row in each block.</summary>
    /// <param name="codec">Avro block codec.</param>
    /// <returns>The encoded file bytes.</returns>
    internal static async Task<byte[]> AvroAsync(AvroCodec codec)
    {
        const string schema = """{"type":"record","name":"Data","fields":[{"name":"v","type":"int"}]}""";
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, DataRows().ToAsyncEnumerable(), codec, 1, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Creates a Parquet data file with the fixture's two integer rows.</summary>
    /// <returns>The encoded file bytes.</returns>
    internal static async Task<byte[]> ParquetAsync()
    {
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(DataRows().ToAsyncEnumerable(), [ParquetField.Scalar("v", typeof(int))], stream, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Creates independent rows shared by the data file formats.</summary>
    /// <returns>Two integer-valued records.</returns>
    private static IReadOnlyDictionary<string, object?>[] DataRows() =>
    [
        new Dictionary<string, object?> { ["v"] = 1 },
        new Dictionary<string, object?> { ["v"] = SecondValue },
    ];
}
