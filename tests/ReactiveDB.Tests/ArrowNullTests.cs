// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Tests Arrow Null fields and non-decimal metadata lookup.</summary>
public sealed class ArrowNullTests
{
    /// <summary>Rows spanning two writer batches.</summary>
    private const int RowCount = 4097;

    /// <summary>Rows in the first writer batch.</summary>
    private const int FirstBatchRows = 4096;

    /// <summary>Number of batches written for the fixture.</summary>
    private const int BatchCount = 2;

    /// <summary>Number of Null fields in the fixture.</summary>
    private const int FieldCount = 2;

    /// <summary>Divisor used to alternate sparse rows.</summary>
    private const int RowParityDivisor = 2;

    /// <summary>Length of the padded file magic and IPC message prefix.</summary>
    private const int PrefixSize = 8;

    /// <summary>Message header type field.</summary>
    private const int HeaderTypeField = 1;

    /// <summary>Message header table field.</summary>
    private const int HeaderField = 2;

    /// <summary>Message body length field.</summary>
    private const int BodyLengthField = 3;

    /// <summary>Schema fields vector field.</summary>
    private const int SchemaFieldsField = 1;

    /// <summary>Arrow field type discriminator field.</summary>
    private const int FieldTypeField = 2;

    /// <summary>Arrow Null type discriminator.</summary>
    private const byte NullType = 1;

    /// <summary>Arrow schema message discriminator.</summary>
    private const byte SchemaMessage = 1;

    /// <summary>Arrow record batch message discriminator.</summary>
    private const byte BatchMessage = 3;

    /// <summary>First Null field name.</summary>
    private const string First = "first";

    /// <summary>Second Null field name.</summary>
    private const string Second = "second";

    /// <summary>Round trips explicitly null and missing values in all-Null batches with no body bytes.</summary>
    /// <param name="file">Whether to write file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsNullFieldsWithEmptyBodies(bool file)
    {
        var schema = new Dictionary<string, Type> { [First] = typeof(DBNull), [Second] = typeof(DBNull) };
        var rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = index % RowParityDivisor == 0
                ? new Dictionary<string, object?> { [First] = null }
                : new Dictionary<string, object?> { [Second] = null };
        }

        await using var output = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteFileAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)RowCount);
        await AssertFramesAsync(output.ToArray(), file);

        output.Position = 0;
        var batches = file
            ? await ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None).ToArrayAsync()
            : await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(BatchCount);
        await Assert.That(batches[0].Length).IsEqualTo(FirstBatchRows);
        await Assert.That(batches[1].Length).IsEqualTo(RowCount - FirstBatchRows);
        foreach (var batch in batches)
        {
            await Assert.That(batch.ColumnCount).IsEqualTo(schema.Count);
            await Assert.That(batch.GetName(0)).IsEqualTo(First);
            await Assert.That(batch.GetName(1)).IsEqualTo(Second);
            var allNull = true;
            for (var row = 0; row < batch.Length; row++)
            {
                for (var column = 0; column < batch.ColumnCount; column++)
                {
                    allNull &= batch.GetValue(row, column) is null;
                }
            }

            await Assert.That(allNull).IsTrue();
            await Assert.That(batch.GetDecimalType(0)).IsNull();
        }
    }

    /// <summary>Rejects any non-null CLR value, including DBNull.Value, in a Null field.</summary>
    /// <param name="file">Whether to write file framing.</param>
    /// <param name="dbNull">Whether to use DBNull.Value as the invalid value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RejectsNonNullValues(bool file, bool dbNull)
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [First] = dbNull ? DBNull.Value : "value" }];
        var schema = new Dictionary<string, Type> { [First] = typeof(DBNull) };
        await using var output = new MemoryStream();
        if (file)
        {
            await Assert.That(async () => await ArrowIpc.WriteFileAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)).Throws<ArgumentException>();
        }
        else
        {
            await Assert.That(async () => await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)).Throws<ArgumentException>();
        }
    }

    /// <summary>Checks non-decimal lookups and both invalid column boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalTypeIsAbsentForOtherFields()
    {
        var schema = new Dictionary<string, Type> { [First] = typeof(int), [Second] = typeof(string) };
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [First] = 1, [Second] = "x" }];
        await using var output = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        output.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetDecimalType(0)).IsNull();
        await Assert.That(batch.GetDecimalType(1)).IsNull();
        await Assert.That(() => batch.GetDecimalType(-1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => batch.GetDecimalType(batch.ColumnCount)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks schema discriminators and each record batch's declared body length.</summary>
    /// <param name="bytes">Serialized IPC bytes.</param>
    /// <param name="file">Whether the bytes have a leading file magic.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertFramesAsync(byte[] bytes, bool file)
    {
        var offset = file ? PrefixSize : 0;
        for (var frame = 0; frame <= BatchCount; frame++)
        {
            var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset + sizeof(int)));
            var message = ArrowFlatTable.Root(bytes.AsSpan(offset + PrefixSize, length).ToArray());
            await Assert.That(message.ReadByte(HeaderTypeField)).IsEqualTo(frame == 0 ? SchemaMessage : BatchMessage);
            await Assert.That(message.ReadInt64(BodyLengthField)).IsEqualTo(0L);
            if (frame == 0)
            {
                var schema = message.ReadTable(HeaderField)!.Value;
                var (start, count) = schema.ReadVector(SchemaFieldsField, sizeof(int));
                await Assert.That(count).IsEqualTo(FieldCount);
                for (var column = 0; column < count; column++)
                {
                    await Assert.That(schema.ReadVectorTable(start, column).ReadByte(FieldTypeField)).IsEqualTo(NullType);
                }
            }

            offset += PrefixSize + length;
        }
    }
}
