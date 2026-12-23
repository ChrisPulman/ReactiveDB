// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks independently encoded Arrow decimal metadata and coefficients.</summary>
public sealed class ArrowDecimalFixtureTests
{
    /// <summary>Reads decimal128 when its default bit width is omitted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OmittedWidthReadsNegativeCoefficient()
    {
        const int precision = 38;
        const int scale = 4;
        const long coefficient = -123_456_789;
        const int decimalBytes = 16;
        var body = CoefficientBytes(coefficient, decimalBytes);
        var batch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, decimalBytes]);
        await using var stream = new MemoryStream([.. ArrowFlatBuilder.SchemaFrame(Field("v", precision, scale, null, false)), .. ArrowFlatBuilder.BatchFrame(batch, body)]);
        var result = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(result.GetValue(0, 0)).IsEqualTo(new ArrowDecimalValue(new BigInteger(coefficient), scale));
    }

    /// <summary>Checks shared dictionary IDs require identical decimal metadata.</summary>
    /// <param name="precision">Second field precision.</param>
    /// <param name="scale">Second field scale.</param>
    /// <param name="width">Second field bit width.</param>
    /// <param name="compatible">Whether metadata is compatible.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(38, 4, 128, true)]
    [Arguments(37, 4, 128, false)]
    [Arguments(38, 3, 128, false)]
    [Arguments(38, 4, 256, false)]
    public async Task SharedDictionaryMetadata(int precision, int scale, int width, bool compatible)
    {
        const int firstPrecision = 38;
        const int firstScale = 4;
        const int decimalBytes = 16;
        const long coefficient = -987_654_321;
        const byte dictionaryMessageTag = 2;
        const long dictionaryId = 7;
        const int dictionaryIdSlot = 0;
        const int dictionaryDataSlot = 1;
        const int columnCount = 2;
        var first = Field("a", firstPrecision, firstScale, null, true);
        var second = Field("b", precision, scale, width, true);
        var values = CoefficientBytes(coefficient, decimalBytes);
        var dictionaryBatch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, decimalBytes]);
        var dictionaryHeader = new SortedDictionary<int, object> { [dictionaryIdSlot] = dictionaryId, [dictionaryDataSlot] = dictionaryBatch };
        var dictionary = ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(dictionaryMessageTag, dictionaryHeader, values.Length), values);
        var indices = ArrowFlatBuilder.BatchFrame(ArrowFlatBuilder.Batch(1, [1, 0, 1, 0], [0, 0, 0, sizeof(int), 0, 0, sizeof(long), sizeof(int)]), new byte[sizeof(long) * columnCount]);
        await using var stream = new MemoryStream([.. ArrowFlatBuilder.SchemaFrame(first, second), .. dictionary, .. indices]);
        if (!compatible)
        {
            await Assert.That(async () => await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync()).Throws<FormatException>();
            return;
        }

        var result = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        var expected = new ArrowDecimalValue(new BigInteger(coefficient), firstScale);
        await Assert.That(result.GetValue(0, 0)).IsEqualTo(expected);
        await Assert.That(result.GetValue(0, 1)).IsEqualTo(expected);
    }

    /// <summary>Builds decimal field metadata independently of the production writer.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="precision">Decimal precision.</param>
    /// <param name="scale">Decimal scale.</param>
    /// <param name="width">Optional bit width.</param>
    /// <param name="dictionary">Whether to attach a dictionary ID.</param>
    /// <returns>The field table.</returns>
    private static SortedDictionary<int, object> Field(string name, int precision, int scale, int? width, bool dictionary)
    {
        const byte decimalTag = 7;
        const int typeSlot = 3;
        const int precisionSlot = 0;
        const int scaleSlot = 1;
        const int widthSlot = 2;
        const int dictionarySlot = 4;
        const int dictionaryIdSlot = 0;
        const long dictionaryId = 7;
        var field = ArrowFlatBuilder.Field(name, decimalTag, false);
        var type = (SortedDictionary<int, object>)field[typeSlot];
        type[precisionSlot] = precision;
        type[scaleSlot] = scale;
        if (width.HasValue)
        {
            type[widthSlot] = width.Value;
        }

        if (dictionary)
        {
            field[dictionarySlot] = new SortedDictionary<int, object> { [dictionaryIdSlot] = dictionaryId };
        }

        return field;
    }

    /// <summary>Encodes a signed little-endian coefficient with sign extension.</summary>
    /// <param name="coefficient">Signed coefficient.</param>
    /// <param name="length">Physical decimal width in bytes.</param>
    /// <returns>The fixed-width coefficient bytes.</returns>
    private static byte[] CoefficientBytes(long coefficient, int length)
    {
        var bytes = new byte[length];
        if (coefficient < 0)
        {
            Array.Fill(bytes, byte.MaxValue);
        }

        new BigInteger(coefficient).ToByteArray().CopyTo(bytes, 0);
        return bytes;
    }
}
