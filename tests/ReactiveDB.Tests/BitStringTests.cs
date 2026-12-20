// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Bit sequence operations.</summary>
public sealed class BitStringTests
{
    /// <summary>One-based expected position.</summary>
    private const int FirstPosition = 4;

    /// <summary>Exercises positions, padding and immutable replacement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Values() => GroupingAssertions.CheckAsync(
        "SELECT bitstring('1010',7), bit_position('010','1110101'), get_bit('0110010',2), set_bit('0110010',2,0)",
        [[BitString.Parse("0001010"), FirstPosition, 1, BitString.Parse("0100010")]]);

    /// <summary>Checks boundary positions and null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Boundaries() => GroupingAssertions.CheckAsync(
        "SELECT bitstring('10',2), bit_position('11','0010'), bit_position('','10'), get_bit('10',0), set_bit('10',1,1), bitstring(NULL,3), get_bit('1',NULL)"
        + ", set_bit('1',0,NULL)",
        [[BitString.Parse("10"), 0, 1, 1, BitString.Parse("11"), null, null, null]]);

    /// <summary>Rejects invalid arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[]
        {
            "SELECT bitstring()", "SELECT set_bit('1',0)", "SELECT bitstring('12',3)",
            "SELECT bitstring(1,3)", "SELECT bitstring('111',2)", "SELECT get_bit('1',-1)",
            "SELECT get_bit('1',1)", "SELECT set_bit('1',0,2)", "SELECT bit_position('1','x')",
        })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}

