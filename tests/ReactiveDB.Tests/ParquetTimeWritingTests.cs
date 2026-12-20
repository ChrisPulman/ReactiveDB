// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>TIME writer interoperability regressions.</summary>
public sealed class ParquetTimeWritingTests
{
    /// <summary>Preserves all supported units and nullable values.</summary>
    /// <param name="unit">Declared unit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetTimeUnit.Milliseconds)]
    [Arguments(ParquetTimeUnit.Microseconds)]
    [Arguments(ParquetTimeUnit.Nanoseconds)]
    public async Task RoundTrip(ParquetTimeUnit unit)
    {
        var time = TimeOnly.FromTimeSpan(TimeSpan.FromHours(1));
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["t"] = time }, new Dictionary<string, object?> { ["t"] = null }];
        await using var output = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Time("t", unit).WithFieldId(int.MaxValue)], output, CancellationToken.None);
        output.Position = 0;
        var schema = await Parquet.ReadSchemaAsync(output, CancellationToken.None);
        await Assert.That(schema[1].FieldId).IsEqualTo((long)int.MaxValue);
        const long millis = 7;
        const long micros = 8;
        long? converted = unit switch
        {
            ParquetTimeUnit.Milliseconds => millis,
            ParquetTimeUnit.Microseconds => micros,
            _ => null,
        };
        await Assert.That(schema[1].ConvertedType).IsEqualTo(converted);
        output.Position = 0;
        var actual = await Parquet.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual[0]["t"]).IsEqualTo(time);
        await Assert.That(actual[1]["t"]).IsNull();
    }

    /// <summary>Verifies row group boundaries and nested identifiers in the serialized footer.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task NestedIdentifiersAndGroups()
    {
        const int rowCount = 5;
        const int listId = 2;
        const int groupSize = 2;
        const int expectedGroups = 3;
        var id = ParquetField.Scalar("id", typeof(int));
        ParquetField[] fields =
        [
            id.WithFieldId(0).AsRequired(),
            ParquetField.Struct("point", [ParquetField.Scalar("x", typeof(double)).WithFieldId(int.MinValue)]).WithFieldId(1),
            ParquetField.List("items", ParquetField.Scalar("element", typeof(string)).WithFieldId(-1)).WithFieldId(listId),
        ];
        var rows = new IReadOnlyDictionary<string, object?>[rowCount];
        for (var i = 0; i < rowCount; i++)
        {
            rows[i] = new Dictionary<string, object?> { ["id"] = i };
        }

        var options = new ParquetWriteOptions { RowGroupSize = groupSize };
        await using var output = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, options, CancellationToken.None);
        await Assert.That(id.FieldId).IsNull();
        var metadata = await Parquet.ReadFileMetadataAsync(output, CancellationToken.None);
        await Assert.That(metadata.RowGroupCount).IsEqualTo(expectedGroups);
        var schema = await Parquet.ReadSchemaAsync(output, CancellationToken.None);
        long?[] expected = [null, 0, 1, int.MinValue, listId, null, -1];
        await Assert.That(schema.Count).IsEqualTo(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(schema[i].FieldId).IsEqualTo(expected[i]);
        }

        output.Position = 0;
        var actual = await Parquet.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rowCount);
        for (var index = 0; index < rowCount; index++)
        {
            await Assert.That(actual[index]["id"]).IsEqualTo(index);
        }
    }

    /// <summary>Rejects invalid buffering limits before emitting the file header.</summary>
    /// <param name="size">Invalid row count.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(int.MaxValue)]
    public async Task InvalidGroupSize(int size)
    {
        var options = new ParquetWriteOptions { RowGroupSize = size };
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Parquet.WriteAsync(rows, new Dictionary<string, Type> { ["id"] = typeof(int) }, output, options, CancellationToken.None).AsTask());
        await Assert.That(output.Length).IsEqualTo(0L);
    }
}
