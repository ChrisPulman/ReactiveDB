// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks generated-column arithmetic and its supported value domains.</summary>
public sealed class SqliteGeneratedMathTests
{
    /// <summary>Maximum concatenated UTF-16 code units.</summary>
    private const int MaximumTextLength = 1_048_576;

    /// <summary>A binary operand that cannot be coerced to text.</summary>
    private static readonly byte[] BinaryValue = [1];

    /// <summary>Integral operands retain integral results and truncate division toward zero.</summary>
    /// <param name="op">Binary operator.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="expected">Expected integer result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("+", 7L, 3L, 10L)]
    [Arguments("-", 7L, 3L, 4L)]
    [Arguments("*", 7L, 3L, 21L)]
    [Arguments("/", -7L, 3L, -2L)]
    [Arguments("%", -7L, 3L, -1L)]
    [Arguments("%", long.MinValue, -1L, 0L)]
    public async Task IntegerArithmetic(string op, long left, long right, long expected)
    {
        var result = SqliteGeneratedMath.Binary(op, left, right);
        await Assert.That(result).IsTypeOf<long>();
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>A floating operand yields a floating result for arithmetic and remainder.</summary>
    /// <param name="op">Binary operator.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="expected">Expected floating result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("+", 7.5, 2L, 9.5)]
    [Arguments("-", 7L, 2.5, 4.5)]
    [Arguments("*", 1.5, 2L, 3.0)]
    [Arguments("/", 7L, 2.0, 3.5)]
    [Arguments("%", 7.5, 2L, 1.0)]
    [Arguments("%", -7.5, 2.1, -1.0)]
    public async Task FloatingArithmetic(string op, object left, object right, double expected)
    {
        var result = SqliteGeneratedMath.Binary(op, left, right);
        await Assert.That(result).IsTypeOf<double>();
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Integer overflow promotes to double rather than wrapping or throwing.</summary>
    /// <param name="op">Binary operator.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="expected">Promoted result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("+", long.MaxValue, 1L, 9223372036854775808D)]
    [Arguments("-", long.MinValue, 1L, -9223372036854775808D)]
    [Arguments("*", long.MaxValue, 2L, 18446744073709551616D)]
    [Arguments("/", long.MinValue, -1L, 9223372036854775808D)]
    public async Task OverflowPromotes(string op, long left, long right, double expected)
    {
        var result = SqliteGeneratedMath.Binary(op, left, right);
        await Assert.That(result).IsTypeOf<double>();
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Null inputs and zero divisors yield null.</summary>
    /// <param name="op">Binary operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("+")]
    [Arguments("-")]
    [Arguments("*")]
    [Arguments("/")]
    [Arguments("%")]
    [Arguments("||")]
    public async Task NullPropagates(string op)
    {
        await Assert.That(SqliteGeneratedMath.Binary(op, null, 1L)).IsNull();
        await Assert.That(SqliteGeneratedMath.Binary(op, 1L, null)).IsNull();
    }

    /// <summary>Integer and floating zero divisors yield null for division and remainder.</summary>
    /// <param name="op">Division or remainder.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("/")]
    [Arguments("%")]
    public async Task ZeroDivisor(string op)
    {
        await Assert.That(SqliteGeneratedMath.Binary(op, 1L, 0L)).IsNull();
        await Assert.That(SqliteGeneratedMath.Binary(op, 1.0, -0.0)).IsNull();
    }

    /// <summary>Remainder truncates real operands before checking the divisor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemainderTruncatesBeforeZeroCheck()
    {
        const long dividend = 7;
        const double fractionalDivisor = 0.5;
        const long divisor = 2;
        await Assert.That(SqliteGeneratedMath.Binary("%", dividend, fractionalDivisor)).IsNull();
        await Assert.That(SqliteGeneratedMath.Binary("%", dividend, double.NaN)).IsNull();
        var result = SqliteGeneratedMath.Binary("%", double.MaxValue, divisor);
        await Assert.That(result).IsTypeOf<double>();
        await Assert.That(result).IsEqualTo(1.0);
    }

    /// <summary>Unary plus preserves its input, while minus negates and promotes overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnaryOperations()
    {
        const long integer = 7;
        const double real = 2.5;
        const double promotedMinimum = 9223372036854775808D;
        await Assert.That(SqliteGeneratedMath.Unary("+", integer)).IsEqualTo(integer);
        await Assert.That(SqliteGeneratedMath.Unary("+", "text")).IsEqualTo("text");
        await Assert.That(SqliteGeneratedMath.Unary("-", integer)).IsEqualTo(-integer);
        await Assert.That(SqliteGeneratedMath.Unary("-", real)).IsEqualTo(-real);
        var promoted = SqliteGeneratedMath.Unary("-", long.MinValue);
        await Assert.That(promoted).IsTypeOf<double>();
        await Assert.That(promoted).IsEqualTo(promotedMinimum);
        await Assert.That(SqliteGeneratedMath.Unary("+", null)).IsNull();
        await Assert.That(SqliteGeneratedMath.Unary("-", null)).IsNull();
    }

    /// <summary>Concatenation accepts strings and integers up to the specified length.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcatenationIsBounded()
    {
        const long integer = 12;
        await Assert.That(SqliteGeneratedMath.Binary("||", "item", -integer)).IsEqualTo("item-12");
        await Assert.That(SqliteGeneratedMath.Binary("||", integer, "item")).IsEqualTo("12item");
        await Assert.That(SqliteGeneratedMath.Binary("||", long.MinValue, string.Empty)).IsEqualTo("-9223372036854775808");
        var prefix = new string('x', MaximumTextLength - 1);
        var result = SqliteGeneratedMath.Binary("||", prefix, "y");
        await Assert.That(result).IsTypeOf<string>();
        await Assert.That(((string)result!).Length).IsEqualTo(MaximumTextLength);
        await Assert.That(() => SqliteGeneratedMath.Binary("||", prefix, "yz")).Throws<InvalidOperationException>();
    }

    /// <summary>Unsupported operators and coercions fail explicitly.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedOperationsAreRejected()
    {
        const long integer = 2;
        const double real = 1.5;
        await Assert.That(static () => SqliteGeneratedMath.Binary("^", 1L, integer)).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteGeneratedMath.Binary("^", null, null)).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteGeneratedMath.Binary("+", "1", integer)).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteGeneratedMath.Binary("+", 1L, "2")).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteGeneratedMath.Binary("||", real, "x")).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteGeneratedMath.Binary("||", "x", BinaryValue)).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteGeneratedMath.Unary("-", "1")).Throws<NotSupportedException>();
        await Assert.That(static () => SqliteGeneratedMath.Unary("~", 1L)).Throws<NotSupportedException>();
    }
}
