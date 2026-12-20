// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies fixed-width integer conversions through packed SQL bits.</summary>
public sealed class SqlBitCastTests
{
    /// <summary>Checks integer boundaries and their exact bit representation.</summary>
    /// <param name="type">SQL integer type.</param>
    /// <param name="width">Storage width.</param>
    /// <param name="signed">Whether the type is signed.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("TINYINT", 8, true)]
    [Arguments("SMALLINT", 16, true)]
    [Arguments("INTEGER", 32, true)]
    [Arguments("BIGINT", 64, true)]
    [Arguments("HUGEINT", 128, true)]
    [Arguments("UTINYINT", 8, false)]
    [Arguments("USMALLINT", 16, false)]
    [Arguments("UINTEGER", 32, false)]
    [Arguments("UBIGINT", 64, false)]
    [Arguments("UHUGEINT", 128, false)]
    public async Task IntegerBoundariesRoundTrip(string type, int width, bool signed)
    {
        var upper = System.Numerics.BigInteger.One << (signed ? width - 1 : width);
        var values = signed
            ? new[] { -upper, -System.Numerics.BigInteger.One, System.Numerics.BigInteger.Zero, System.Numerics.BigInteger.One, upper - 1 }
            : new[] { System.Numerics.BigInteger.Zero, System.Numerics.BigInteger.One, upper - 1 };
        foreach (var value in values)
        {
            var number = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var row = await new Database().Current.QuerySql($"SELECT '{number}'::{type}::BIT AS bits, '{number}'::{type}::BIT::{type} AS value", CancellationToken.None).SingleAsync();
            var unsigned = value.Sign < 0 ? value + (System.Numerics.BigInteger.One << width) : value;
            var digits = new char[width];
            for (var index = 0; index < width; index++)
            {
                digits[index] = ((unsigned >> (width - index - 1)) & System.Numerics.BigInteger.One).IsZero ? '0' : '1';
            }

            await Assert.That(row["bits"]).IsEqualTo(BitString.Parse(new(digits)));
            await Assert.That(Convert.ToString(row["value"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(number);
        }
    }

    /// <summary>Zero extends short inputs and interprets full signed widths as two's complement.</summary>
    /// <param name="bits">Binary digits.</param>
    /// <param name="type">Target SQL type.</param>
    /// <param name="expected">Expected integer text.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("1", "TINYINT", "1")]
    [Arguments("1111111", "TINYINT", "127")]
    [Arguments("11111111", "TINYINT", "-1")]
    [Arguments("10000000", "TINYINT", "-128")]
    [Arguments("11111111", "SMALLINT", "255")]
    [Arguments("11111111", "UTINYINT", "255")]
    public async Task BitInputs(string bits, string type, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT '{bits}'::BIT::{type} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToString(row["value"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
    }

    /// <summary>Rejects values whose unsigned magnitude exceeds the target width.</summary>
    /// <param name="type">Target SQL integer type.</param>
    /// <param name="width">Target width.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("TINYINT", 8)]
    [Arguments("UTINYINT", 8)]
    [Arguments("SMALLINT", 16)]
    [Arguments("USMALLINT", 16)]
    [Arguments("INTEGER", 32)]
    [Arguments("UINTEGER", 32)]
    [Arguments("BIGINT", 64)]
    [Arguments("UBIGINT", 64)]
    [Arguments("HUGEINT", 128)]
    [Arguments("UHUGEINT", 128)]
    public async Task OverflowThrows(string type, int width)
    {
        var bits = $"1{new string('0', width)}";
        var row = await new Database().Current.QuerySql($"SELECT TRY_CAST('{bits}'::BIT AS {type}) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT '{bits}'::BIT::{type}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }

    /// <summary>Rejects noninteger numeric and boolean sources.</summary>
    /// <param name="expression">Unsupported source expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("TRUE")]
    [Arguments("1.5::DOUBLE")]
    [Arguments("1.5::FLOAT")]
    [Arguments("1.5::DECIMAL(4,1)")]
    public async Task NonintegerSourceThrows(string expression) =>
        _ = await Assert.That(async () => await new Database().Current.QuerySql($"SELECT ({expression})::BIT", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
