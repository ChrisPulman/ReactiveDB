// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Binary digit conversion behavior.</summary>
public sealed class BinaryDigitTests
{
    /// <summary>Checks numeric, Unicode, empty and null representations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Representations() => GroupingAssertions.CheckAsync(
            "SELECT bin(42), to_binary(0), bin('42'), bin(encode('A')), bin('é'), bin(''), bin(NULL)",
            [["101010", "0", "0011010000110010", "01000001", "1100001110101001", string.Empty, null]]);

    /// <summary>Rejects invalid operands and arity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT bin()", "SELECT to_binary(1, 2)", "SELECT bin(TRUE)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Covers CLR integer widths and raw bytes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OperandKinds()
    {
        object[] values = [(sbyte)1, (byte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, Int128.One, UInt128.One];
        foreach (var value in values)
        {
            var convert = SqlBlob.Bind<object>("BIN", [static row => row])!;
            await Assert.That(convert(value)).IsEqualTo("1");
        }

        await GroupingAssertions.CheckAsync("SELECT bin('😀')=bin(encode('😀')), bin('😀')", [[true, "11110000100111111001100010000000"]]);
        const int signedWidth = 64;
        var binary = SqlBlob.Bind<object>("BIN", [static row => row])!;
        await Assert.That(binary(Array.Empty<byte>())).IsEqualTo(string.Empty);
        await Assert.That(binary(-1L)).IsEqualTo(new string('1', signedWidth));
    }
}
