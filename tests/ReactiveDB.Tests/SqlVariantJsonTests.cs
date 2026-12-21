// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks conversion of JSON documents to detached variant values.</summary>
public sealed class SqlVariantJsonTests
{
    /// <summary>Decodes nested objects, arrays, strings, booleans and JSON null.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_NestedDocument_DecodesValues()
    {
        var result = SqlVariantJson.Parse("{\"z\":[null,true,false,\"a\\n\\u0062\"],\"a\":{\"x\":1}}");
        var fields = (IReadOnlyDictionary<string, object?>)result.Value!;
        var values = (IReadOnlyList<object?>)fields["z"]!;
        var child = (IReadOnlyDictionary<string, object?>)fields["a"]!;
        await Assert.That(result.Type).IsEqualTo("OBJECT");
        await Assert.That(string.Join(",", fields.Keys)).IsEqualTo("a,z");
        await Assert.That(values[0]).IsNull();
        await Assert.That((bool)values[1]!).IsTrue();
        await Assert.That((bool)values[2]!).IsFalse();
        await Assert.That(values[3]).IsEqualTo("a\nb");
        await Assert.That(child["x"]).IsEqualTo(1);
        await Assert.That(SqlVariantJson.Parse("null").Type).IsEqualTo("VARIANT_NULL");
        await Assert.That(SqlVariantJson.Parse("\"text\"").Value).IsEqualTo("text");
    }

    /// <summary>Integer boundaries retain exact values and use the appropriate signed carrier.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_Integers_PreservesMagnitude()
    {
        const long aboveIntMax = 2_147_483_648L;
        await Assert.That(SqlVariantJson.Parse("-2147483648").Value).IsEqualTo(int.MinValue);
        await Assert.That(SqlVariantJson.Parse("2147483647").Value).IsEqualTo(int.MaxValue);
        await Assert.That(SqlVariantJson.Parse("2147483648").Value).IsEqualTo(aboveIntMax);
        await Assert.That(SqlVariantJson.Parse("-9223372036854775808").Value).IsEqualTo(long.MinValue);
        await Assert.That(SqlVariantJson.Parse("9223372036854775807").Value).IsEqualTo(long.MaxValue);
        await Assert.That(SqlVariantJson.Parse("9223372036854775808").Value).IsEqualTo(BigInteger.Parse("9223372036854775808", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(SqlVariantJson.Parse("-9223372036854775809").Value).IsEqualTo(BigInteger.Parse("-9223372036854775809", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Fractional and exponent forms preserve exact decimals or use finite floating-point fallback.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_DecimalAndExponentNumbers_UsesSupportedNumericTypes()
    {
        const decimal fraction = -12.50M;
        const decimal exponent = 125M;
        await Assert.That(SqlVariantJson.Parse("-12.50").Value).IsEqualTo(fraction);
        await Assert.That(SqlVariantJson.Parse("1.25e2").Value).IsEqualTo(exponent);
        await Assert.That(SqlVariantJson.Parse("1e100").Value).IsEqualTo(1e100D);
    }

    /// <summary>Rejects malformed JSON and repeated keys, including equivalent escaped keys.</summary>
    /// <param name="text">Invalid JSON document.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("[1,]")]
    [Arguments("{\"x\":}")]
    [Arguments("1 2")]
    [Arguments("{\"x\":1,\"x\":2}")]
    [Arguments("{\"x\":1,\"\\u0078\":2}")]
    [Arguments("1e9999")]
    public async Task Parse_InvalidDocument_ThrowsFormatException(string text) =>
        await Assert.That(() => SqlVariantJson.Parse(text)).Throws<FormatException>();

    /// <summary>Accepts the maximum depth and rejects a value nested one level farther.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_NestingLimit_RejectsExcess()
    {
        const int maximumDepth = 32;
        var document = $"{new string('[', maximumDepth)}null{new string(']', maximumDepth)}";
        await Assert.That(SqlVariantJson.Parse(document).Type).IsEqualTo("ARRAY");
        await Assert.That(() => SqlVariantJson.Parse($"[{document}]")).Throws<FormatException>();
    }

    /// <summary>Rejects integers exceeding the supported digit limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_OversizedInteger_ThrowsFormatException()
    {
        var document = new string('9', SqlBigNumber.MaximumDigits + 1);
        await Assert.That(() => SqlVariantJson.Parse(document)).Throws<FormatException>();
    }

    /// <summary>Extracted arrays and objects serialize as compact JSON when cast to text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedText() =>
        GroupingAssertions.CheckAsync(
            "SELECT CAST(variant_extract('[[1]]'::JSON::VARIANT,1) AS VARCHAR), CAST(variant_extract('[1]'::JSON::VARIANT,1) AS VARCHAR)",
            [["[1]", "1"]]);

    /// <summary>JSON input is parsed while character input remains a string value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Cast_JsonAndVarcharToVariant_UsesDeclaredType() =>
        GroupingAssertions.CheckAsync(
            "SELECT variant_type('{\"a\":1}'::JSON::VARIANT), variant_type('{\"a\":1}'::VARCHAR::VARIANT), "
            + "CAST('{\"a\":1}'::JSON::VARIANT AS VARCHAR), CAST('{\"a\":1}'::VARCHAR::VARIANT AS VARCHAR)",
            [["OBJECT", "VARCHAR", "{\"a\":1}", "{\"a\":1}"]]);
}
