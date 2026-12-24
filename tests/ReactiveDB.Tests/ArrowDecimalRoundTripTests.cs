// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact decimal values alongside ordinary nullable row columns.</summary>
public sealed class ArrowDecimalRoundTripTests
{
    /// <summary>Signed integer column name.</summary>
    private const string IntegerColumn = "number";

    /// <summary>String column name.</summary>
    private const string StringColumn = "text";

    /// <summary>First decimal column index after the integer and string columns.</summary>
    private const int DecimalColumnOffset = 2;

    /// <summary>Positive row identifier.</summary>
    private const int PositiveIdentifier = 17;

    /// <summary>Negative row identifier.</summary>
    private const int NegativeIdentifier = -29;

    /// <summary>Checks row and managed batch readers for stream and file framing.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="negativeScale">Whether decimal fields have negative scales.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task MixedRowsPreserveDecimalExtremaAndNulls(bool file, bool negativeScale)
    {
        var decimalTypes = DecimalTypes(negativeScale);
        var schema = new Dictionary<string, Type> { [IntegerColumn] = typeof(int), [StringColumn] = typeof(string) };
        foreach (var name in decimalTypes.Keys)
        {
            schema.Add(name, typeof(ArrowDecimalValue));
        }

        var expected = Rows(decimalTypes);
        await using var stream = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteFileAsync(expected.ToAsyncEnumerable(), schema, decimalTypes, stream, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(expected.ToAsyncEnumerable(), schema, decimalTypes, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)expected.Length);
        stream.Position = 0;
        var actual = file
            ? await ArrowIpc.ReadFileAsync(stream, CancellationToken.None).ToArrayAsync()
            : await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            await Assert.That(actual[row].Keys.SequenceEqual(schema.Keys)).IsTrue();
            foreach (var name in schema.Keys)
            {
                await Assert.That(actual[row][name]).IsEqualTo(expected[row][name]);
            }
        }

        stream.Position = 0;
        var batch = file
            ? await ArrowIpc.ReadFileBatchesAsync(stream, CancellationToken.None).SingleAsync()
            : await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(batch.ColumnCount).IsEqualTo(schema.Count);
        await Assert.That(batch.Length).IsEqualTo(expected.Length);
        var column = DecimalColumnOffset;
        foreach (var field in decimalTypes)
        {
            await Assert.That(batch.GetName(column)).IsEqualTo(field.Key);
            await Assert.That(batch.GetDecimalType(column)).IsEqualTo(field.Value);
            for (var row = 0; row < expected.Length; row++)
            {
                await Assert.That(batch.GetValue(row, column)).IsEqualTo(expected[row][field.Key]);
            }

            column++;
        }
    }

    /// <summary>Creates every supported decimal width at its maximum precision.</summary>
    /// <param name="negativeScale">Whether to negate each scale.</param>
    /// <returns>Ordered decimal field metadata.</returns>
    private static Dictionary<string, ArrowDecimalType> DecimalTypes(bool negativeScale)
    {
        const int decimal32Precision = 9;
        const int decimal64Precision = 18;
        const int decimal128Precision = 38;
        const int decimal256Precision = 76;
        const int decimal32Width = 32;
        const int decimal64Width = 64;
        const int decimal128Width = 128;
        const int decimal256Width = 256;
        const int fractionalScale = 2;
        var scale = negativeScale ? -fractionalScale : fractionalScale;
        return new()
        {
            ["decimal32"] = new(decimal32Precision, scale, decimal32Width),
            ["decimal64"] = new(decimal64Precision, scale, decimal64Width),
            ["decimal128"] = new(decimal128Precision, scale, decimal128Width),
            ["decimal256"] = new(decimal256Precision, scale, decimal256Width),
        };
    }

    /// <summary>Creates positive and negative precision extrema followed by null values.</summary>
    /// <param name="decimalTypes">Decimal field definitions.</param>
    /// <returns>Mixed rows with identical ordered column names.</returns>
    private static IReadOnlyDictionary<string, object?>[] Rows(Dictionary<string, ArrowDecimalType> decimalTypes)
    {
        const int radix = 10;
        var positive = new Dictionary<string, object?> { [IntegerColumn] = PositiveIdentifier, [StringColumn] = "positive" };
        var negative = new Dictionary<string, object?> { [IntegerColumn] = NegativeIdentifier, [StringColumn] = "negative" };
        var nulls = new Dictionary<string, object?> { [IntegerColumn] = null, [StringColumn] = null };
        foreach (var field in decimalTypes)
        {
            var maximum = BigInteger.Pow(radix, field.Value.Precision) - BigInteger.One;
            positive.Add(field.Key, new ArrowDecimalValue(maximum, field.Value.Scale));
            negative.Add(field.Key, new ArrowDecimalValue(-maximum, field.Value.Scale));
            nulls.Add(field.Key, null);
        }

        return [positive, negative, nulls];
    }
}
