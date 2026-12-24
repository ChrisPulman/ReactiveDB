// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Rejects independently encoded malformed decimal and interval IPC values.</summary>
public sealed class ArrowScalarInvalidTests
{
    /// <summary>Decimal union discriminator.</summary>
    private const byte DecimalTag = 7;

    /// <summary>Interval union discriminator.</summary>
    private const byte IntervalTag = 11;

    /// <summary>Field slot containing the type descriptor.</summary>
    private const int TypeSlot = 3;

    /// <summary>Decimal precision descriptor slot.</summary>
    private const int PrecisionSlot = 0;

    /// <summary>Decimal bit width descriptor slot.</summary>
    private const int WidthSlot = 2;

    /// <summary>Default decimal bit width.</summary>
    private const int DecimalBits = 128;

    /// <summary>Default decimal storage size in bytes.</summary>
    private const int DecimalBytes = DecimalBits / 8;

    /// <summary>Maximum precision for decimal128.</summary>
    private const int DecimalPrecision = 38;

    /// <summary>Base of decimal coefficient precision.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Rejects decimal precision and physical width combinations outside the Arrow limits.</summary>
    /// <param name="precision">Declared decimal precision.</param>
    /// <param name="width">Declared physical bit width.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, DecimalBits)]
    [Arguments(-1, DecimalBits)]
    [Arguments(39, DecimalBits)]
    [Arguments(77, 256)]
    [Arguments(10, 0)]
    [Arguments(10, 32)]
    [Arguments(19, 64)]
    [Arguments(10, -128)]
    public async Task RejectsInvalidDecimalDescriptorAsync(int precision, int width)
    {
        var type = new SortedDictionary<int, object> { [PrecisionSlot] = precision, [WidthSlot] = width };
        await Assert.That(() => ReadAsync(DecimalTag, type, new byte[DecimalBytes])).Throws<FormatException>();
    }

    /// <summary>Rejects an interval unit outside the three defined Arrow representations.</summary>
    /// <param name="unit">Invalid raw interval unit.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((short)-1)]
    [Arguments((short)3)]
    [Arguments(short.MaxValue)]
    public async Task RejectsInvalidIntervalUnitAsync(short unit) =>
        await Assert.That(() => ReadAsync(IntervalTag, new() { [0] = unit }, new byte[DecimalBytes])).Throws<FormatException>();

    /// <summary>Rejects scalar union tags without their descriptor tables.</summary>
    /// <param name="tag">Scalar union discriminator.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(DecimalTag)]
    [Arguments(IntervalTag)]
    public async Task RejectsMissingDescriptorAsync(byte tag) =>
        await Assert.That(() => ReadAsync(tag, null, [])).Throws<FormatException>();

    /// <summary>Rejects truncated buffers for every supported scalar physical width.</summary>
    /// <param name="tag">Scalar discriminator.</param>
    /// <param name="descriptor">Decimal width or interval unit.</param>
    /// <param name="length">Incomplete value buffer length.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(DecimalTag, DecimalBits, 15)]
    [Arguments(DecimalTag, 256, 31)]
    [Arguments(IntervalTag, 0, 3)]
    [Arguments(IntervalTag, 1, 7)]
    [Arguments(IntervalTag, 2, 15)]
    public async Task RejectsTruncatedScalarAsync(byte tag, int descriptor, int length)
    {
        SortedDictionary<int, object> type = tag == DecimalTag
            ? new() { [PrecisionSlot] = DecimalPrecision, [WidthSlot] = descriptor }
            : new() { [0] = (short)descriptor };
        await Assert.That(() => ReadAsync(tag, type, new byte[length])).Throws<FormatException>();
    }

    /// <summary>Rejects positive and negative coefficients exceeding the declared decimal precision.</summary>
    /// <param name="negative">Whether to encode a negative coefficient.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsCoefficientPrecisionOverflowAsync(bool negative)
    {
        var coefficient = BigInteger.Pow(DecimalRadix, DecimalPrecision);
        if (negative)
        {
            coefficient = -coefficient;
        }

        var data = new byte[DecimalBytes];
        if (negative)
        {
            Array.Fill(data, byte.MaxValue);
        }

        _ = coefficient.TryWriteBytes(data, out _);
        await Assert.That(() => ReadAsync(DecimalTag, new() { [PrecisionSlot] = DecimalPrecision }, data)).Throws<FormatException>();
    }

    /// <summary>Reads a single independently encoded scalar through the public IPC entry point.</summary>
    /// <param name="tag">Type union discriminator.</param>
    /// <param name="type">Type descriptor, or null to omit it.</param>
    /// <param name="data">Physical value bytes.</param>
    /// <returns>Read completion.</returns>
    private static async Task ReadAsync(byte tag, SortedDictionary<int, object>? type, byte[] data)
    {
        var field = Field("v", tag, false);
        if (type is null)
        {
            _ = field.Remove(TypeSlot);
        }
        else
        {
            field[TypeSlot] = type;
        }

        var body = new byte[(data.Length + sizeof(long) - 1) / sizeof(long) * sizeof(long)];
        data.CopyTo(body, 0);
        var batch = Batch(1, [1, 0], [0, 0, 0, data.Length]);
        await using var stream = new MemoryStream([.. SchemaFrame(field), .. BatchFrame(batch, body)]);
        _ = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
    }
}
