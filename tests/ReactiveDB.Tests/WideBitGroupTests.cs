// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks grouped bit reductions for extended integer types.</summary>
public sealed class WideBitGroupTests
{
    /// <summary>Two to the power of 127, immediately above the signed 128-bit range.</summary>
    private const string High = "170141183460469231731687303715884105728";

    /// <summary>The high bit with its lowest bit set.</summary>
    private const string HighOne = "170141183460469231731687303715884105729";

    /// <summary>The high bit with its second lowest bit set.</summary>
    private const string HighTwo = "170141183460469231731687303715884105730";

    /// <summary>The high bit with both lowest bits set.</summary>
    private const string HighThree = "170141183460469231731687303715884105731";

    /// <summary>Checks independent groups and ignores null inputs.</summary>
    /// <param name="type">The SQL integer type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    public async Task Groups(string type)
    {
        var sql = "SELECT k, bit_and(v), bit_or(v), bit_xor(v) FROM "
            + $"(VALUES ('a',CAST('{HighOne}' AS {type})),('a',CAST('{HighTwo}' AS {type})),"
            + $"('a',CAST(NULL AS {type})),('b',CAST('3' AS {type})),('b',CAST('1' AS {type}))) t(k,v) GROUP BY k ORDER BY k";
        await GroupingAssertions.CheckAsync(
            sql,
            [["a", Value(High, type), Value(HighThree, type), Value("3", type)],
             ["b", Value("1", type), Value("3", type), Value("2", type)]]);
    }

    /// <summary>Checks filters, duplicates and distinct reductions with wide values.</summary>
    /// <param name="type">The SQL integer type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    public async Task FiltersAndDistinct(string type)
    {
        var sql = "SELECT bit_and(v) FILTER (WHERE keep), bit_or(v) FILTER (WHERE keep), "
            + "bit_xor(v) FILTER (WHERE keep), bit_and(DISTINCT v), bit_or(DISTINCT v), bit_xor(DISTINCT v), "
            + "bit_and(v) FILTER (WHERE false), bit_or(v) FILTER (WHERE false), bit_xor(v) FILTER (WHERE false) FROM "
            + $"(VALUES (CAST('{HighOne}' AS {type}),true),(CAST('{HighOne}' AS {type}),true),"
            + $"(CAST('{HighTwo}' AS {type}),false),(CAST(NULL AS {type}),true)) t(v,keep)";
        await GroupingAssertions.CheckAsync(
            sql,
            [[Value(HighOne, type), Value(HighOne, type), Value("0", type), Value(High, type),
              Value(HighThree, type), Value("3", type), null, null, null]]);
    }

    /// <summary>Checks null-only and empty inputs return null for every reduction.</summary>
    /// <param name="type">The SQL integer type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    public async Task NullAndEmpty(string type)
    {
        var source = $"(VALUES (CAST(NULL AS {type}))) t(v)";
        await GroupingAssertions.CheckAsync($"SELECT bit_and(v), bit_or(v), bit_xor(v) FROM {source}", [[null, null, null]]);
        await GroupingAssertions.CheckAsync($"SELECT bit_and(v), bit_or(v), bit_xor(v) FROM {source} WHERE false", [[null, null, null]]);
    }

    /// <summary>Creates an expected result in the declared SQL integer type.</summary>
    /// <param name="value">The decimal value.</param>
    /// <param name="type">The SQL integer type.</param>
    /// <returns>The typed expected value.</returns>
    private static object Value(string value, string type) => type == "UHUGEINT"
        ? (object)UInt128.Parse(value, CultureInfo.InvariantCulture)
        : BigInteger.Parse(value, CultureInfo.InvariantCulture);
}
