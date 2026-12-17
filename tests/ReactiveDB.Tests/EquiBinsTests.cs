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

    /// <summary>Matches integer truncation and duplicate removal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IntegerBoundaries() => GroupingAssertions.CheckAsync(
        "SELECT equi_width_bins(0,1734,10,false)=[173,346,520,693,867,1040,1213,1387,1560,1734], equi_width_bins(0,5,10,true)=[0,1,2,3,4,5]",
        [[true, true]]);

    /// <summary>Matches signed and rounded integer boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IntegerRounding() => GroupingAssertions.CheckAsync(
        "SELECT equi_width_bins(-10,10,5,true)=[-5,0,5,10], equi_width_bins(0,101,5,true)=[20,40,60,80,100,120], equi_width_bins(1,2,1000000,false)=[1,2]",
        [[true, true, true]]);

    /// <summary>Checks floating point reference cases individually.</summary>
    /// <param name="sql">Reference query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT equi_width_bins(0::DOUBLE,6.347,3,true)=[2.0,4.0,6.0,8.0]")]
    [Arguments("SELECT equi_width_bins(-1::DOUBLE,1::DOUBLE,5,true)=[-0.5,0.0,0.5,1.0]")]
    [Arguments("SELECT equi_width_bins(0::DOUBLE,5e-324,1000000,false)=[5e-324]")]
    [Arguments("SELECT equi_width_bins(0::DOUBLE,5e-324,1,true)=[5e-324]")]
    [Arguments("SELECT equi_width_bins(2::DOUBLE,2::DOUBLE,3)=[2.0]")]
    [Arguments("SELECT equi_width_bins(0,1,1000000,true)=[0,1]")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FloatingBoundaries(string sql) => GroupingAssertions.CheckAsync(sql, [[true]]);

    /// <summary>Checks exact double results without SQL decimal comparison coercion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoublePrecision()
    {
        const double first = 1.2857142857142863;
        const double adjacent = 1.0000000000000002;
        const double giant = 1.4999999999999998e308;
        await GroupingAssertions.CheckAsync("SELECT equi_width_bins(0::DOUBLE,9::DOUBLE,7,false)[1]", [[first]]);
        await GroupingAssertions.CheckAsync("SELECT equi_width_bins(1::DOUBLE,1.0000000000000002::DOUBLE,3,true)[1]", [[adjacent]]);
        await GroupingAssertions.CheckAsync("SELECT equi_width_bins(-1e308,1e308,5,true)[5]", [[giant]]);
    }

    /// <summary>Exercises wide signed integer arithmetic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WideIntegers() => GroupingAssertions.CheckAsync(
        "SELECT equi_width_bins('-9223372036854775808'::BIGINT,9223372036854775807::BIGINT,5,true)=[-5000000000000000000,0,5000000000000000000,9223372036854775807]",
        [[true]]);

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
