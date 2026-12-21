// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Exercises invariant scalar and compact container rendering of variant payloads.</summary>
public sealed class SqlVariantTextTests
{
    /// <summary>A value larger than the 128-bit integer range.</summary>
    private const string LargeInteger = "1234567890123456789012345678901234567890";

    /// <summary>Scalar text is unquoted and uses invariant numeric formatting.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task ScalarsUseInvariantText()
    {
        const decimal amount = -12.50M;
        const float single = 1.25F;
        const double number = -2.5D;
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await Assert.That(SqlVariantText.Render(null)).IsEqualTo("null");
            await Assert.That(SqlVariantText.Render(true)).IsEqualTo("true");
            await Assert.That(SqlVariantText.Render(false)).IsEqualTo("false");
            await Assert.That(SqlVariantText.Render("a\"b\n")).IsEqualTo("a\"b\n");
            await Assert.That(SqlVariantText.Render(amount)).IsEqualTo("-12.50");
            await Assert.That(SqlVariantText.Render(ExactDecimal.Parse("123456789012345678901234567890.1250"))).IsEqualTo("123456789012345678901234567890.1250");
            await Assert.That(SqlVariantText.Render(single)).IsEqualTo("1.25");
            await Assert.That(SqlVariantText.Render(number)).IsEqualTo("-2.5");
            await Assert.That(SqlVariantText.Render(BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture))).IsEqualTo(LargeInteger);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>Frozen containers retain sorted keys, escaped strings, numbers and nested nulls.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task ContainersRenderCompactJson()
    {
        const double fraction = 1.5D;
        const int answer = 42;
        var value = Variant.Create(new Dictionary<string, object?>
        {
            ["z"] = new object?[] { null, true, "line\nquote\"", ExactDecimal.Parse("0.0010"), fraction },
            ["a"] = new Dictionary<string, object?> { ["y"] = false, ["x"] = answer },
        }).Value;
        await Assert.That(SqlVariantText.Render(value)).IsEqualTo("{\"a\":{\"x\":42,\"y\":false},\"z\":[null,true,\"line\\nquote\\u0022\",0.0010,1.5]}");
        await Assert.That(SqlVariantText.Render(Array.Empty<object?>())).IsEqualTo("[]");
        await Assert.That(SqlVariantText.Render(Variant.Create(new Dictionary<string, object?>()).Value)).IsEqualTo("{}");
    }

    /// <summary>All supported integral widths remain exact JSON numbers.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task IntegralWidthsRemainNumeric()
    {
        object?[] values =
        [
            (sbyte)-1, (byte)2, (short)-3, (ushort)4, -5, 6U, -7L, 8UL,
            Int128.MinValue, UInt128.MaxValue, BigInteger.Parse(LargeInteger, CultureInfo.InvariantCulture),
        ];
        const string expected = $"[-1,2,-3,4,-5,6,-7,8,-170141183460469231731687303715884105728,340282366920938463463374607431768211455,{LargeInteger}]";
        await Assert.That(SqlVariantText.Render(values)).IsEqualTo(expected);
    }

    /// <summary>Temporal and nonfinite values are strings inside containers and raw outside.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task NonJsonScalarsAreStringsInContainers()
    {
        const int year = 2024;
        const int month = 2;
        const int day = 29;
        const int hour = 12;
        const int minute = 34;
        const int second = 56;
        const int offsetHours = 2;
        const int intervalSeconds = 90;
        var date = new DateOnly(year, month, day);
        var time = new TimeOnly(hour, minute, second);
        var timestamp = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc);
        var offset = new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.FromHours(offsetHours));
        var interval = TimeSpan.FromSeconds(intervalSeconds);
        var id = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        object?[] values = [date, time, timestamp, offset, interval, id, double.NaN, float.PositiveInfinity, double.NegativeInfinity];
        const string expected = "[\"2024-02-29\",\"12:34:56.0000000\",\"2024-02-29T12:34:56.0000000Z\","
            + "\"2024-02-29T12:34:56.0000000\\u002B02:00\",\"00:01:30\","
            + "\"00112233-4455-6677-8899-aabbccddeeff\",\"NaN\",\"Infinity\",\"-Infinity\"]";
        await Assert.That(SqlVariantText.Render(date)).IsEqualTo("2024-02-29");
        await Assert.That(SqlVariantText.Render(values)).IsEqualTo(expected);
    }
}
