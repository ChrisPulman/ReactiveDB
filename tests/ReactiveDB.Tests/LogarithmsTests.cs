// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logarithmic scalar evaluation.</summary>
public sealed class LogarithmsTests
{
    /// <summary>Evaluates roots, powers, and logarithms.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Values()
    {
        const double two = 2;
        const double three = 3;
        const double eight = 8;
        await GroupingAssertions.CheckAsync(
        "SELECT log(100),log(2,8),log2(8),log10(100),ln(1),sqrt(4),cbrt(-8),exp(0),pow(2,3),power(2,3),log(2,1),sqrt(CAST(4 AS HUGEINT)),pow(0,2),power(0,2)",
        [[two, three, three, two, 0D, two, -two, 1D, eight, eight, 0D, two, 0D, 0D]]);
    }

    /// <summary>Checks every logarithm and power domain edge.</summary>
    /// <param name="sql">SQL expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT log(-1,2)")]
    [Arguments("SELECT log(1,2)")]
    [Arguments("SELECT log(2,0)")]
    [Arguments("SELECT ln(0)")]
    [Arguments("SELECT log2(0)")]
    [Arguments("SELECT log10(0)")]
    [Arguments("SELECT power(0,-1)")]
    [Arguments("SELECT pow(0,-1)")]
    public async Task Domains(string sql)
    {
        var database = new Database();
        await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Propagates missing operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Nulls() => GroupingAssertions.CheckAsync("SELECT ln(NULL),pow(NULL,2),pow(2,NULL)", [[null, null, null]]);

    /// <summary>Rejects invalid domains and argument counts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT sqrt(-1)", CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT ln(true)", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT log()", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT pow(1)", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
