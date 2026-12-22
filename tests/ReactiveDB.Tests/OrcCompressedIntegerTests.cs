// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed signed integer streams with null rows.</summary>
public sealed class OrcCompressedIntegerTests
{
    /// <summary>Positive value fixture constant.</summary>
    private const long PositiveValue = 2L;

    /// <summary>Negative value fixture constant.</summary>
    private const long NegativeValue = -2L;

    /// <summary>Reads signed RLE values and preserves their null positions for each codec.</summary>
    /// <param name="codec">ORC compression codec.</param>
    /// <param name="encoding">ORC direct integer encoding version.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(2, 0)]
    [Arguments(4, 0)]
    [Arguments(5, 0)]
    [Arguments(2, 2)]
    [Arguments(4, 2)]
    [Arguments(5, 2)]
    public async Task ReadsSignedIntegersWithNulls(int codec, int encoding)
    {
        const int longKind = 4;
        object?[] expected = encoding == 0 ? [NegativeValue, null, 0L, null, PositiveValue] : [-1L, null, 1L, NegativeValue, null, PositiveValue];
        var data = encoding == 0 ? Convert.FromHexString("FD030004") : Convert.FromHexString("440329C0");
        var present = encoding == 0 ? Convert.FromHexString("FFA8") : Convert.FromHexString("FFB4");
        await using var stream = OrcFixture.Single(longKind, expected.Length, data, encoding: encoding, present: present, codec: codec);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["v"]).IsEqualTo(expected[index]);
        }
    }
}
