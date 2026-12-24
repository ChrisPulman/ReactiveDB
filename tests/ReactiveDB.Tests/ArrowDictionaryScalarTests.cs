// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies dictionary-encoded decimal and interval scalar exports.</summary>
public sealed class ArrowDictionaryScalarTests
{
    /// <summary>The exact decimal column name.</summary>
    private const string Amount = "amount";

    /// <summary>The interval column name.</summary>
    private const string Span = "span";

    /// <summary>The Decimal256 precision.</summary>
    private const int Precision = 76;

    /// <summary>The decimal scale.</summary>
    private const int Scale = 3;

    /// <summary>The Decimal256 storage width.</summary>
    private const int BitWidth = 256;

    /// <summary>The decimal coefficient radix.</summary>
    private const int Radix = 10;

    /// <summary>The dictionary encoding budget.</summary>
    private const int DictionaryBudget = 32_768;

    /// <summary>Preserves dictionary-encoded Decimal256 and interval values, including repeats and nulls.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DictionaryRowsPreserveScalars(bool file)
    {
        var maximum = BigInteger.Pow(Radix, Precision) - BigInteger.One;
        var amount = new ArrowDecimalValue(maximum, Scale);
        var span = new ArrowMonthDayNanosecondInterval(int.MinValue, int.MaxValue, long.MinValue);
        IReadOnlyDictionary<string, object?>[] expected =
        [
            new Dictionary<string, object?> { [Amount] = amount, [Span] = span },
            new Dictionary<string, object?> { [Amount] = null, [Span] = null },
            new Dictionary<string, object?> { [Amount] = amount, [Span] = span },
            new Dictionary<string, object?> { [Amount] = new ArrowDecimalValue(-maximum, Scale), [Span] = new ArrowMonthDayNanosecondInterval(int.MaxValue, int.MinValue, long.MaxValue) },
        ];
        await using var output = new MemoryStream();
        var encoding = new ArrowDictionaryEncoding([Amount, Span], DictionaryBudget);
        var count = file
            ? await ArrowIpc.WriteDictionaryFileAsync(expected.ToAsyncEnumerable(), Schema(), Descriptors(), encoding, output, CancellationToken.None)
            : await ArrowIpc.WriteDictionaryStreamAsync(expected.ToAsyncEnumerable(), Schema(), Descriptors(), encoding, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)expected.Length);
        output.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(output, CancellationToken.None)).SingleAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        await Assert.That(actual.ColumnCount).IsEqualTo(Schema().Count);
        await Assert.That(actual.Fields[0].DictionaryId).IsNotNull();
        await Assert.That(actual.Fields[1].DictionaryId).IsNotNull();
        await Assert.That(actual.GetDecimalType(0)).IsEqualTo(Descriptors()[Amount]);
        for (var row = 0; row < expected.Length; row++)
        {
            for (var column = 0; column < actual.ColumnCount; column++)
            {
                await Assert.That(actual.GetValue(row, column)).IsEqualTo(expected[row][actual.GetName(column)]);
            }
        }
    }

    /// <summary>Rejects Decimal256 coefficients exceeding the declared precision.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DictionaryRowsRejectExcessPrecision(bool file)
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Amount] = new ArrowDecimalValue(BigInteger.Pow(Radix, Precision), Scale), [Span] = default(ArrowMonthDayNanosecondInterval) },
        ];
        await using var output = new MemoryStream();
        var encoding = new ArrowDictionaryEncoding([Amount, Span], DictionaryBudget);
        if (file)
        {
            await Assert.That(async () => await ArrowIpc.WriteDictionaryFileAsync(
                rows.ToAsyncEnumerable(),
                Schema(),
                Descriptors(),
                encoding,
                output,
                CancellationToken.None)).Throws<ArgumentException>();
        }
        else
        {
            await Assert.That(async () => await ArrowIpc.WriteDictionaryStreamAsync(
                rows.ToAsyncEnumerable(),
                Schema(),
                Descriptors(),
                encoding,
                output,
                CancellationToken.None)).Throws<ArgumentException>();
        }
    }

    /// <summary>Rejects a null decimal descriptor map before writing any data.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DictionaryRowsRejectNullDescriptors(bool file)
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var output = new MemoryStream();
        var encoding = new ArrowDictionaryEncoding([Amount, Span], DictionaryBudget);
        if (file)
        {
            await Assert.That(async () => await ArrowIpc.WriteDictionaryFileAsync(rows, Schema(), null!, encoding, output, CancellationToken.None)).Throws<ArgumentNullException>();
        }
        else
        {
            await Assert.That(async () => await ArrowIpc.WriteDictionaryStreamAsync(rows, Schema(), null!, encoding, output, CancellationToken.None)).Throws<ArgumentNullException>();
        }

        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Creates the scalar column schema.</summary>
    /// <returns>The ordered schema.</returns>
    private static Dictionary<string, Type> Schema() => new() { [Amount] = typeof(ArrowDecimalValue), [Span] = typeof(ArrowMonthDayNanosecondInterval) };

    /// <summary>Creates the Decimal256 declaration.</summary>
    /// <returns>The decimal descriptor map.</returns>
    private static Dictionary<string, ArrowDecimalType> Descriptors() => new() { [Amount] = new(Precision, Scale, BitWidth) };
}
