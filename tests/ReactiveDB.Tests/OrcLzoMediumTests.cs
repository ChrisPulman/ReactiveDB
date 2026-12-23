// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks medium LZO copy instructions through ORC metadata.</summary>
public sealed class OrcLzoMediumTests
{
    /// <summary>Three trailing literal bytes.</summary>
    private const string Trailing = "xyz";

    /// <summary>Checks minimum and maximum nonextended medium-copy lengths with overlapping history.</summary>
    /// <param name="opcode">Medium instruction byte.</param>
    /// <param name="length">Expected total decoded length including the initial literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(33, 4)]
    [Arguments(63, 34)]
    public async Task MediumCopy_DecodesLengthLimits(int opcode, int length)
    {
        byte[] block = [.. OrcLzoFixture.Literals("a"u8.ToArray()), (byte)opcode, 0, 0, 0x11, 0, 0];
        var file = OrcLzoFixture.File(block, length);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(new('a', length));
    }

    /// <summary>Checks zero through three trailing literal bytes after a medium copy.</summary>
    /// <param name="trailing">Number of trailing literal bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task MediumCopy_PreservesTrailingLiterals(int trailing)
    {
        const int repeated = 34;
        var suffix = Trailing[..trailing];
        byte[] block = [.. OrcLzoFixture.Literals("a"u8.ToArray()), 0x3f, (byte)trailing, 0, .. Encoding.ASCII.GetBytes(suffix), 0x11, 0, 0];
        var expected = new string('a', repeated) + suffix;
        var metadata = OrcFile.ReadMetadata(OrcLzoFixture.File(block, expected.Length));
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
    }

    /// <summary>Extends a medium match across multiple zero length-extension bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MediumCopy_DecodesLongLengthExtension()
    {
        const int expectedLength = 545;
        byte[] block = [.. OrcLzoFixture.Literals("a"u8.ToArray()), 0x20, 0, 0, 1, 0, 0, 0x11, 0, 0];
        var metadata = OrcFile.ReadMetadata(OrcLzoFixture.File(block, expectedLength));
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(new('a', expectedLength));
    }

    /// <summary>Copies from the greatest medium distance and consumes three trailing literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MediumCopy_DecodesMaximumDistance()
    {
        const int distance = 16_384;
        const int alphabet = 26;
        var prefix = new byte[distance];
        for (var index = 0; index < prefix.Length; index++)
        {
            prefix[index] = (byte)('A' + (index % alphabet));
        }

        byte[] block = [.. OrcLzoFixture.Literals(prefix), 0x21, 0xff, 0xff, (byte)'x', (byte)'y', (byte)'z', 0x11, 0, 0];
        var expected = $"{Encoding.ASCII.GetString(prefix)}ABC{Trailing}";
        var metadata = OrcFile.ReadMetadata(OrcLzoFixture.File(block, expected.Length));
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
    }
}
