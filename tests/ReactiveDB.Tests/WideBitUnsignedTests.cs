// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks unsigned 128-bit SQL bitwise operations.</summary>
public sealed class WideBitUnsignedTests
{
    /// <summary>Maximum unsigned 128-bit value in decimal notation.</summary>
    private const string Maximum = "340282366920938463463374607431768211455";

    /// <summary>The top unsigned bit and the lowest bit set.</summary>
    private const string Sparse = "170141183460469231731687303715884105729";

    /// <summary>Checks complement and binary operations across the full unsigned width.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedWideOperations()
    {
        var sparse = UInt128.Parse(Sparse, CultureInfo.InvariantCulture);
        const string sql = $"SELECT ~0::UHUGEINT, ~'{Maximum}'::UHUGEINT, ~'{Sparse}'::UHUGEINT, "
            + $"'{Maximum}'::UHUGEINT & '{Sparse}'::UHUGEINT, '{Maximum}'::UHUGEINT | '{Sparse}'::UHUGEINT, "
            + $"xor('{Maximum}'::UHUGEINT, '{Sparse}'::UHUGEINT)";
        await GroupingAssertions.CheckAsync(sql, [[UInt128.MaxValue, UInt128.Zero, ~sparse, sparse, UInt128.MaxValue, ~sparse]]);
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsTypeOf<UInt128>();
        }
    }

    /// <summary>Checks both operand orders for every smaller unsigned width.</summary>
    /// <param name="type">SQL type of the narrower operand.</param>
    /// <param name="maximum">Maximum value of the narrower operand.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UTINYINT", "255")]
    [Arguments("USMALLINT", "65535")]
    [Arguments("UINTEGER", "4294967295")]
    [Arguments("UBIGINT", "18446744073709551615")]
    public async Task MixedUnsignedWidths(string type, string maximum)
    {
        var sparse = UInt128.Parse(Sparse, CultureInfo.InvariantCulture);
        var narrow = UInt128.Parse(maximum, CultureInfo.InvariantCulture);
        const string wideSql = $"'{Sparse}'::UHUGEINT";
        var narrowSql = $"'{maximum}'::{type}";
        var sql = $"SELECT {wideSql} & {narrowSql}, {narrowSql} & {wideSql}, "
            + $"{wideSql} | {narrowSql}, {narrowSql} | {wideSql}, "
            + $"xor({wideSql}, {narrowSql}), xor({narrowSql}, {wideSql})";
        await GroupingAssertions.CheckAsync(sql, [[sparse & narrow, sparse & narrow, sparse | narrow, sparse | narrow, sparse ^ narrow, sparse ^ narrow]]);
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsTypeOf<UInt128>();
        }
    }
}
