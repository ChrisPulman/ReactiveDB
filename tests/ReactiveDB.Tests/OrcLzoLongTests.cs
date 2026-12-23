// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks valid long-distance LZO matches in ORC compression blocks.</summary>
public sealed class OrcLzoLongTests
{
    /// <summary>Short match length encoded in the tested opcodes.</summary>
    private const int MatchLength = 5;

    /// <summary>Extra literal bytes make the copied source begin inside the history.</summary>
    private const int HistoryPadding = 3;

    /// <summary>Minimum requested long distance.</summary>
    private const int NearDistance = 16_385;

    /// <summary>Distance selected by the long opcode's high bit.</summary>
    private const int HighDistance = 32_768;

    /// <summary>Maximum long distance.</summary>
    private const int FarDistance = 49_151;

    /// <summary>Length encoded by the extended-length fixture.</summary>
    private const int ExtendedLength = 265;

    /// <summary>Decodes short long-distance matches at both offset boundaries and the high-bit transition.</summary>
    /// <param name="distance">Expected backwards distance.</param>
    /// <param name="opcode">Long-match opcode.</param>
    /// <param name="low">Low byte of the encoded distance word.</param>
    /// <param name="high">High byte of the encoded distance word.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(NearDistance, (byte)0x13, (byte)0x04, (byte)0x00)]
    [Arguments(HighDistance, (byte)0x1b, (byte)0x00, (byte)0x00)]
    [Arguments(FarDistance, (byte)0x1b, (byte)0xfc, (byte)0xff)]
    public async Task LongMatchDistances(int distance, byte opcode, byte low, byte high)
    {
        var history = History(distance + HistoryPadding);
        byte[] block = [.. OrcLzoFixture.Literals(history), opcode, low, high, 0x11, 0x00, 0x00];
        await CheckAsync(history, distance, MatchLength, block);
    }

    /// <summary>Decodes an extended long-match length with a zero extension byte.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtendedLongMatch()
    {
        var history = History(HighDistance + HistoryPadding);
        byte[] block = [.. OrcLzoFixture.Literals(history), 0x18, 0x00, 0x01, 0x00, 0x00, 0x11, 0x00, 0x00];
        await CheckAsync(history, HighDistance, ExtendedLength, block);
    }

    /// <summary>Compares the decoded field name with an independently selected history slice.</summary>
    /// <param name="history">Literal bytes before the match.</param>
    /// <param name="distance">Backwards distance.</param>
    /// <param name="length">Number of matched bytes.</param>
    /// <param name="block">Complete encoded LZO block.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(byte[] history, int distance, int length, byte[] block)
    {
        var expected = Encoding.ASCII.GetString(history) + Encoding.ASCII.GetString(history, history.Length - distance, length);
        var file = OrcLzoFixture.File(block, expected.Length);
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(expected);
    }

    /// <summary>Builds deterministic alphabetic history that varies around candidate offsets.</summary>
    /// <param name="length">Number of literal bytes.</param>
    /// <returns>ASCII history.</returns>
    private static byte[] History(int length)
    {
        const int alphabet = 26;
        var bytes = new byte[length];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)('a' + ((index + (index / alphabet)) % alphabet));
        }

        return bytes;
    }
}
