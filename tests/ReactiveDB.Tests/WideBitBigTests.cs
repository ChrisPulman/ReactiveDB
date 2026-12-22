// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks arbitrary-precision SQL bitwise operations.</summary>
public sealed class WideBitBigTests
{
    /// <summary>A positive value wider than 128 bits.</summary>
    private const string Wide = "12345678901234567890123456789012345678901234567890";

    /// <summary>A second value wider than 128 bits with a different bit pattern.</summary>
    private const string Other = "98765432109876543210987654321098765432109876543210";

    /// <summary>The maximum unsigned 128-bit value.</summary>
    private const string UnsignedMaximum = "340282366920938463463374607431768211455";

    /// <summary>A negative fixed-width operand.</summary>
    private const int Negative = -42;

    /// <summary>Checks complement uses signed arbitrary-precision semantics for both signs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComplementPreservesArbitraryPrecision()
    {
        var wide = BigInteger.Parse(Wide, CultureInfo.InvariantCulture);
        await CheckAsync($"~('{Wide}'::BIGNUM)", ~wide);
        await CheckAsync($"~('-{Wide}'::BIGNUM)", ~-wide);
    }

    /// <summary>Checks binary operations on positive and negative wide values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryOperationsPreserveArbitraryPrecision()
    {
        var wide = BigInteger.Parse(Wide, CultureInfo.InvariantCulture);
        var other = BigInteger.Parse(Other, CultureInfo.InvariantCulture);
        await CheckBinaryAsync($"'{Wide}'::BIGNUM", wide, $"'{Other}'::BIGNUM", other);
        await CheckBinaryAsync($"'-{Wide}'::BIGNUM", -wide, $"'{Other}'::BIGNUM", other);
        await CheckBinaryAsync($"'-{Wide}'::BIGNUM", -wide, $"'-{Other}'::BIGNUM", -other);
    }

    /// <summary>Checks signed and unsigned fixed-width operands in either order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedIntegerOperandsReturnBigInteger()
    {
        var wide = BigInteger.Parse(Wide, CultureInfo.InvariantCulture);
        var unsigned = BigInteger.Parse(UnsignedMaximum, CultureInfo.InvariantCulture);
        await CheckBinaryAsync($"'{Wide}'::BIGNUM", wide, $"({Negative})::INTEGER", Negative);
        await CheckBinaryAsync($"({Negative})::INTEGER", Negative, $"'{Wide}'::BIGNUM", wide);
        await CheckBinaryAsync($"'-{Wide}'::BIGNUM", -wide, $"'{UnsignedMaximum}'::UHUGEINT", unsigned);
        await CheckBinaryAsync($"'{UnsignedMaximum}'::UHUGEINT", unsigned, $"'-{Wide}'::BIGNUM", -wide);
    }

    /// <summary>Checks each binary operator for the supplied operands.</summary>
    /// <param name="leftSql">Left SQL operand.</param>
    /// <param name="left">Expected left operand.</param>
    /// <param name="rightSql">Right SQL operand.</param>
    /// <param name="right">Expected right operand.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckBinaryAsync(string leftSql, BigInteger left, string rightSql, BigInteger right)
    {
        await CheckAsync($"({leftSql}) & ({rightSql})", left & right);
        await CheckAsync($"({leftSql}) | ({rightSql})", left | right);
        await CheckAsync($"xor(({leftSql}), ({rightSql}))", left ^ right);
    }

    /// <summary>Checks both the result type and its exact value.</summary>
    /// <param name="expression">SQL scalar expression.</param>
    /// <param name="expected">Expected arbitrary-precision value.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(string expression, BigInteger expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsTypeOf<BigInteger>();
        await Assert.That(row["value"]).IsEqualTo(expected);
    }
}
