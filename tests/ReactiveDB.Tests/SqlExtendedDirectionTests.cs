// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies exact directional functions on extended integer carriers.</summary>
public sealed class SqlExtendedDirectionTests
{
    /// <summary>Result column for the ceiling alias.</summary>
    private const string Ceiling = "ceiling_value";

    /// <summary>Result column for ceiling.</summary>
    private const string Ceil = "ceil_value";

    /// <summary>Result column for floor.</summary>
    private const string Floor = "floor_value";

    /// <summary>Result column for even.</summary>
    private const string Even = "even_value";

    /// <summary>Result column for absolute value.</summary>
    private const string Abs = "abs_value";

    /// <summary>Result column for sign.</summary>
    private const string Sign = "sign_value";

    /// <summary>Preserves unsigned values and rounds odd inputs away from zero.</summary>
    /// <param name="input">Unsigned SQL input.</param>
    /// <param name="even">Expected even result.</param>
    /// <param name="sign">Expected sign.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0", "0", 0)]
    [Arguments("1", "2", 1)]
    [Arguments("18446744073709551617", "18446744073709551618", 1)]
    [Arguments("340282366920938463463374607431768211454", "340282366920938463463374607431768211454", 1)]
    public async Task Unsigned(string input, string even, int sign)
    {
        var query = $"SELECT ceil(v) AS {Ceil}, ceiling(v) AS {Ceiling}, floor(v) AS {Floor}, "
            + $"even(v) AS {Even}, abs(v) AS {Abs}, sign(v) AS {Sign} FROM (SELECT '{input}'::UHUGEINT AS v) t";
        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        var value = UInt128.Parse(input, CultureInfo.InvariantCulture);
        foreach (var column in new[] { Ceil, Ceiling, Floor, Abs })
        {
            await Assert.That(row[column]).IsTypeOf<UInt128>();
            await Assert.That(row[column]).IsEqualTo(value);
        }

        await Assert.That(row[Even]).IsTypeOf<UInt128>();
        await Assert.That(row[Even]).IsEqualTo(UInt128.Parse(even, CultureInfo.InvariantCulture));
        await Assert.That(row[Sign]).IsTypeOf<sbyte>();
        await Assert.That(row[Sign]).IsEqualTo((sbyte)sign);
    }

    /// <summary>Preserves arbitrary precision and rounds positive and negative odd values away from zero.</summary>
    /// <param name="input">Signed SQL input.</param>
    /// <param name="even">Expected even result.</param>
    /// <param name="absolute">Expected absolute result.</param>
    /// <param name="sign">Expected sign.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0", "0", "0", 0)]
    [Arguments("1", "2", "1", 1)]
    [Arguments("-1", "-2", "1", -1)]
    [Arguments("340282366920938463463374607431768211457", "340282366920938463463374607431768211458", "340282366920938463463374607431768211457", 1)]
    [Arguments("-340282366920938463463374607431768211457", "-340282366920938463463374607431768211458", "340282366920938463463374607431768211457", -1)]
    [Arguments("-340282366920938463463374607431768211458", "-340282366920938463463374607431768211458", "340282366920938463463374607431768211458", -1)]
    public async Task ArbitraryPrecision(string input, string even, string absolute, int sign)
    {
        var query = $"SELECT ceil(v) AS {Ceil}, ceiling(v) AS {Ceiling}, floor(v) AS {Floor}, "
            + $"even(v) AS {Even}, abs(v) AS {Abs}, sign(v) AS {Sign} FROM (SELECT '{input}'::BIGNUM AS v) t";
        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        var value = BigInteger.Parse(input, CultureInfo.InvariantCulture);
        foreach (var column in new[] { Ceil, Ceiling, Floor })
        {
            await Assert.That(row[column]).IsTypeOf<BigInteger>();
            await Assert.That(row[column]).IsEqualTo(value);
        }

        await Assert.That(row[Even]).IsTypeOf<BigInteger>();
        await Assert.That(row[Even]).IsEqualTo(BigInteger.Parse(even, CultureInfo.InvariantCulture));
        await Assert.That(row[Abs]).IsTypeOf<BigInteger>();
        await Assert.That(row[Abs]).IsEqualTo(BigInteger.Parse(absolute, CultureInfo.InvariantCulture));
        await Assert.That(row[Sign]).IsTypeOf<sbyte>();
        await Assert.That(row[Sign]).IsEqualTo((sbyte)sign);
    }

    /// <summary>Rejects rounding the largest unsigned integer past its carrier range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedEvenOverflow()
    {
        const string query = "SELECT even('340282366920938463463374607431768211455'::UHUGEINT)";
        await Assert.That(static async () => await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }
}
