// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact application table literal argument parsing.</summary>
public sealed class ApplicationTableArgumentsTests
{
    /// <summary>Integer literal value.</summary>
    private const int IntegerValue = -42;

    /// <summary>Long literal outside the integer range.</summary>
    private const long LongValue = 2_147_483_648;

    /// <summary>Binary floating literal value.</summary>
    private const double DoubleValue = 125;

    /// <summary>Exact decimal literal value.</summary>
    private const decimal DecimalValue = 12.75M;

    /// <summary>Accepts all portable primitive types with their exact CLR representation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsesExactPrimitives()
    {
        Type[] types = [typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(bool), typeof(string)];
        object?[] expected = [IntegerValue, LongValue, DoubleValue, DecimalValue, true, "a,b's"];
        var values = SqlApplicationArguments.Parse("-42, 2147483648, 1.25e2, 12.75, TRUE, 'a,b''s'", types);
        await Assert.That(values.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(values[index]).IsEqualTo(expected[index]);
            await Assert.That(values[index]!.GetType()).IsEqualTo(types[index]);
        }
    }

    /// <summary>Allows null for every registered primitive argument.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullsPreserveArgumentPositions()
    {
        Type[] types = [typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(bool), typeof(string)];
        var values = SqlApplicationArguments.Parse("NULL, null, NULL, null, NULL, null", types);
        await Assert.That(values.Length).IsEqualTo(types.Length);
        foreach (var value in values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Preserves empty strings and escaped delimiters.</summary>
    /// <param name="literal">Quoted SQL literal.</param>
    /// <param name="expected">Decoded text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("''", "")]
    [Arguments("''''", "'")]
    [Arguments("'x), (y; SELECT 1'", "x), (y; SELECT 1")]
    public async Task QuotedContentRemainsData(string literal, string expected)
    {
        var values = SqlApplicationArguments.Parse(literal, [typeof(string)]);
        await Assert.That(values[0]).IsEqualTo(expected);
    }

    /// <summary>Accepts an empty argument list only for zero arity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyArgumentList()
    {
        var values = SqlApplicationArguments.Parse("  ", []);
        await Assert.That(values.Length).IsEqualTo(0);
        await Assert.That(static () => SqlApplicationArguments.Parse(string.Empty, [typeof(int)])).Throws<FormatException>();
        await Assert.That(static () => SqlApplicationArguments.Parse("1", [])).Throws<FormatException>();
    }

    /// <summary>Rejects expressions, arity errors, overflow and statement injection.</summary>
    /// <param name="arguments">Invalid raw arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1,2")]
    [Arguments("1,")]
    [Arguments(",1")]
    [Arguments("2147483648")]
    [Arguments("1.5")]
    [Arguments("TRUE")]
    [Arguments("'1'")]
    [Arguments("1+1")]
    [Arguments("(SELECT 1)")]
    [Arguments("1); DROP TABLE articles; --")]
    [Arguments("'unterminated")]
    public async Task RejectsInvalidIntegerArguments(string arguments) =>
        await Assert.That(() => SqlApplicationArguments.Parse(arguments, [typeof(int)])).Throws<FormatException>();
}
