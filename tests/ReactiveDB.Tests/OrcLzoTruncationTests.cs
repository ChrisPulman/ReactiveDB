// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks truncated LZO literal and match operands through ORC metadata decoding.</summary>
public sealed class OrcLzoTruncationTests
{
    /// <summary>Declared output length large enough for the short literal fixtures.</summary>
    private const int DecodedLength = 16;

    /// <summary>Rejects incomplete literal, match and trailing operands.</summary>
    /// <param name="hex">Truncated instruction bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1541")]
    [Arguments("00")]
    [Arguments("0000")]
    [Arguments("00000141")]
    [Arguments("014142")]
    [Arguments("1241")]
    [Arguments("124100")]
    [Arguments("154142434400")]
    [Arguments("154142434440")]
    [Arguments("154142434420")]
    [Arguments("15414243442000")]
    [Arguments("154142434421")]
    [Arguments("15414243442100")]
    [Arguments("154142434410")]
    [Arguments("15414243441000")]
    [Arguments("154142434412")]
    [Arguments("15414243441200")]
    [Arguments("15414243444100")]
    [Arguments("1541424344420045")]
    [Arguments("154142434443004546")]
    public async Task RejectsTruncatedOperands(string hex)
    {
        var file = OrcLzoFixture.File(Convert.FromHexString(hex), DecodedLength);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }
}
