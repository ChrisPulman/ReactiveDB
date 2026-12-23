// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mandatory canonical LZO termination after a valid one-byte literal.</summary>
public sealed class OrcLzoTerminationTests
{
    /// <summary>Expected literal output length.</summary>
    private const int DecodedLength = 1;

    /// <summary>Accepts the exact canonical marker after decoding the literal field name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanonicalMarkerCompletesLiteral()
    {
        var file = OrcLzoFixture.File(Convert.FromHexString("1261110000"), DecodedLength);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo("a");
    }

    /// <summary>Rejects missing, truncated, noncanonical and followed termination markers.</summary>
    /// <param name="hex">Raw block retaining a valid initial literal for the name a.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1261")]
    [Arguments("126111")]
    [Arguments("12611100")]
    [Arguments("1261120000")]
    [Arguments("1261130000")]
    [Arguments("1261190000")]
    [Arguments("126110010000")]
    [Arguments("1261110100")]
    [Arguments("1261110200")]
    [Arguments("1261110300")]
    [Arguments("1261110400")]
    [Arguments("126111000000")]
    [Arguments("1261110000110000")]
    public async Task InvalidTerminationCannotAcceptValidPrefix(string hex)
    {
        var file = OrcLzoFixture.File(Convert.FromHexString(hex), DecodedLength);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }
}
