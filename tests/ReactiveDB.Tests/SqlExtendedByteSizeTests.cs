// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact byte-size formatting for extended integer operands.</summary>
public sealed class SqlExtendedByteSizeTests
{
    /// <summary>Checks wide operands and truncation immediately below a decimal tenth.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideOperands()
    {
        const int binaryPower = 50;
        const int decimalPower = 18;
        const int tenths = 10;
        const int largePower = 100;
        var binary = SqlByteSize.Bind<object>("FORMAT_BYTES", [static value => value])!;
        var decimalFormat = SqlByteSize.Bind<object>("FORMATREADABLEDECIMALSIZE", [static value => value])!;
        var binaryUnit = BigInteger.One << binaryPower;
        var decimalUnit = BigInteger.Pow(tenths, decimalPower);
        var large = BigInteger.Pow(tenths, largePower);
        await Assert.That(binary((UInt128)binaryUnit)).IsEqualTo("1.0 PiB");
        await Assert.That(binary((Int128)(-binaryUnit))).IsEqualTo("-1.0 PiB");
        await Assert.That(decimalFormat((decimalUnit * tenths) + (decimalUnit / tenths) - 1)).IsEqualTo("10.0 EB");
        await Assert.That(decimalFormat(large * decimalUnit)).IsEqualTo(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{large}.0 EB"));
    }

    /// <summary>Checks unchanged narrow values, signs, and nullable formatting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NarrowOperands()
    {
        const long binaryUnit = 1024;
        var format = SqlByteSize.Bind<object?>("FORMAT_BYTES", [static value => value])!;
        const int exponent = 100;
        const long negative = -1;
        await Assert.That(format((BigInteger)negative)).IsEqualTo("-1 byte");
        await Assert.That(format(BigInteger.MinusOne << exponent)).IsEqualTo("-1125899906842624.0 PiB");
        await Assert.That(format(null)).IsNull();
        await Assert.That(format(0)).IsEqualTo("0 bytes");
        await Assert.That(format(-1)).IsEqualTo("-1 byte");
        await Assert.That(format(binaryUnit)).IsEqualTo("1.0 KiB");
    }
}
