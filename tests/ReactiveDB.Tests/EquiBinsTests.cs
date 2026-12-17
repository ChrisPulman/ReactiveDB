// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises histogram boundary generation.</summary>
public sealed class EquiBinsTests
{
    /// <summary>Checks exact and rounded boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Boundaries() => GroupingAssertions.CheckAsync(
        "SELECT equi_width_bins(0,10,2)[1]=5, equi_width_bins(0,10,2)[2]=10, equi_width_bins(0.1,2.7,4,true)[6]=3, equi_width_bins(2,2,4)[1]=2, equi_width_bins(NULL,1,2)",
        [[true, true, true, true, null]]);

    /// <summary>Checks each nice step magnitude and disabled rounding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NiceSteps() => GroupingAssertions.CheckAsync(
        "SELECT equi_width_bins(0,1,1,true)[1]=1, equi_width_bins(0,2,1,true)[1]=2, equi_width_bins(0,8,1,true)[1]=10, equi_width_bins(0,1,1,false)[1]=1",
        [[true, true, true, true]]);

    /// <summary>Rejects invalid bounds and arity.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT equi_width_bins(1,0,1)")]
    [Arguments("SELECT equi_width_bins(0,1,0)")]
    [Arguments("SELECT equi_width_bins(0,1,1000001)")]
    [Arguments("SELECT equi_width_bins(0,1)")]
    [Arguments("SELECT equi_width_bins('NaN',1,1)")]
    [Arguments("SELECT equi_width_bins(0,'Infinity',1)")]
    public async Task Invalid(string sql)
    {
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
