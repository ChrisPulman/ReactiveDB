// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies primitive numeric ORC streams through the public reader.</summary>
public sealed class OrcNumericTests
{
    /// <summary>Short Kind.</summary>
    private const int ShortKind = 2;

    /// <summary>Int Kind.</summary>
    private const int IntKind = 3;

    /// <summary>Date Kind.</summary>
    private const int DateKind = 15;

    /// <summary>Float Kind.</summary>
    private const int FloatKind = 5;

    /// <summary>Epoch Year.</summary>
    private const int EpochYear = 1970;

    /// <summary>Reads signed literals and ascending and descending arithmetic runs.</summary>
    /// <param name="kind">ORC integer or date type.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(ShortKind)]
    [Arguments(IntKind)]
    [Arguments(4)]
    [Arguments(DateKind)]
    public async Task ReadsSignedRuns(int kind)
    {
        const int step = 2;
        const int start = 3;
        long[] expected = [-step, 0, step, -start, -step, -1, start, step, 1];
        await using var stream = OrcFixture.Single(kind, expected.Length, Convert.FromHexString("FD03000400010500FF06"));
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            object value = kind switch
            {
                ShortKind => (short)expected[index],
                IntKind => (int)expected[index],
                DateKind => new DateOnly(EpochYear, 1, 1).AddDays((int)expected[index]),
                _ => expected[index],
            };
            await Assert.That(rows[index]["v"]).IsEqualTo(value);
        }
    }

    /// <summary>Reads little endian IEEE floating point values.</summary>
    /// <param name="kind">Floating point type.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(FloatKind)]
    [Arguments(6)]
    public async Task ReadsFloatingValues(int kind)
    {
        const double negative = -1.5;
        const double positive = 2.25;
        double[] expected = [negative, 0, positive];
        var bytes = kind == FloatKind ? Convert.FromHexString("0000C0BF0000000000001040") : Convert.FromHexString("000000000000F8BF00000000000000000000000000000240");
        await using var stream = OrcFixture.Single(kind, expected.Length, bytes);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < expected.Length; index++)
        {
            var value = kind == FloatKind ? (object)(float)expected[index] : expected[index];
            await Assert.That(rows[index]["v"]).IsEqualTo(value);
        }
    }

    /// <summary>Rejects incomplete, excessive, and out of range primitive values.</summary>
    /// <param name="kind">Primitive type.</param>
    /// <param name="data">Malformed encoded data.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(ShortKind, "FF80")]
    [Arguments(IntKind, "0001")]
    [Arguments(4, "FF0000")]
    [Arguments(ShortKind, "FF808004")]
    [Arguments(IntKind, "FF8080808010")]
    [Arguments(DateKind, "FFFEFFFFFF0F")]
    [Arguments(DateKind, "FFFFFFFFFF0F")]
    [Arguments(ShortKind, "FF818004")]
    [Arguments(IntKind, "FF8180808010")]
    [Arguments(FloatKind, "000000")]
    [Arguments(6, "00000000000000")]
    [Arguments(FloatKind, "0000000000")]
    public async Task RejectsMalformedValues(int kind, string data)
    {
        await using var stream = OrcFixture.Single(kind, 1, Convert.FromHexString(data));
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
