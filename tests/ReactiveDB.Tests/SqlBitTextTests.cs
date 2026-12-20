// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL BIT conversions involving text and binary values.</summary>
public sealed class SqlBitTextTests
{
    /// <summary>Result alias.</summary>
    private const string ValueColumn = "value";

    /// <summary>Checks that text casts preserve all digits, including leading zeroes.</summary>
    /// <param name="expression">SQL expression producing a bit string.</param>
    /// <param name="expected">Expected binary digits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST('00101' AS BIT)", "00101")]
    [Arguments("'00101'::BITSTRING", "00101")]
    [Arguments("CAST('' AS BIT)", "")]
    [Arguments("CAST(BLOB '\\x00\\x81' AS BIT)", "0000000010000001")]
    [Arguments("CAST(BLOB '' AS BITSTRING)", "")]
    public async Task TextAndBlobToBit(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsTypeOf<BitString>();
        await Assert.That(((BitString)row[ValueColumn]!).ToString()).IsEqualTo(expected);
    }

    /// <summary>Checks text output preserves the logical width of a bit string.</summary>
    /// <param name="digits">Input and expected digits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("00101")]
    [Arguments("")]
    public async Task BitToText(string digits)
    {
        var row = await new Database().Current.QuerySql($"SELECT CAST(CAST('{digits}' AS BIT) AS VARCHAR) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsTypeOf<string>();
        await Assert.That(row[ValueColumn]).IsEqualTo(digits);
    }

    /// <summary>Checks binary output uses left zero padding for incomplete bytes.</summary>
    /// <param name="digits">Input bits.</param>
    /// <param name="hex">Expected bytes in hexadecimal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "")]
    [Arguments("00101", "05")]
    [Arguments("100000001", "0101")]
    [Arguments("0000000010000001", "0081")]
    public async Task BitToBlob(string digits, string hex)
    {
        var row = await new Database().Current.QuerySql($"SELECT CAST(CAST('{digits}' AS BIT) AS BLOB) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsTypeOf<Blob>();
        await Assert.That(Convert.ToHexString(((Blob)row[ValueColumn]!).Bytes)).IsEqualTo(hex);
    }

    /// <summary>Checks strict and tolerant casts reject non-binary text.</summary>
    /// <param name="text">Invalid input text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("012")]
    [Arguments(" 01")]
    [Arguments("01 ")]
    [Arguments("true")]
    public async Task InvalidText(string text)
    {
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql($"SELECT TRY_CAST('{text}' AS BIT) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsNull();
        await Assert.That(async () => await snapshot.QuerySql($"SELECT CAST('{text}' AS BITSTRING)", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Checks null propagation across text and binary conversions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullConversions()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT CAST(NULL AS BIT) AS bits, CAST(CAST(NULL AS BIT) AS VARCHAR) AS text, CAST(CAST(NULL AS BIT) AS BLOB) AS binary",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["bits"]).IsNull();
        await Assert.That(row["text"]).IsNull();
        await Assert.That(row["binary"]).IsNull();
    }
}
