// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Hexadecimal conversion behavior.</summary>
public sealed class HexCodecTests
{
    /// <summary>Checks hexadecimal aliases and round trips.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Representations() => GroupingAssertions.CheckAsync(
        "SELECT hex(42), to_hex('é'), hex(unhex('abc')), hex(from_hex('fF')), hex(''), hex(NULL), hex(-1)",
        [["2A", "C3A9", "0ABC", "FF", string.Empty, null, "FFFFFFFFFFFFFFFF"]]);

    /// <summary>Checks supported runtime widths and rejects malformed input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Operands()
    {
        object[] numbers = [(sbyte)1, (byte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, Int128.One, UInt128.One];
        foreach (var number in numbers)
        {
            await Assert.That(SqlHexCodec.Format(number)).IsEqualTo("1");
        }

        await Assert.That(SqlHexCodec.Format(Array.Empty<byte>())).IsEqualTo(string.Empty);
        foreach (var sql in new[] { "SELECT hex()", "SELECT hex(TRUE)", "SELECT unhex(1)", "SELECT unhex('gg')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
