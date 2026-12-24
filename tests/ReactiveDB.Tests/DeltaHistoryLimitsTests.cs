// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks history line byte limits across framing and buffer boundaries.</summary>
public sealed class DeltaHistoryLimitsTests
{
    /// <summary>Length of the large path in bytes.</summary>
    private const int LargePathLength = 150_000;

    /// <summary>Number of small actions preceding the large line.</summary>
    private const int SmallActions = 64;

    /// <summary>JSON action prefix.</summary>
    private const string Prefix = "{\"add\":{\"path\":\"";

    /// <summary>JSON action suffix.</summary>
    private const string Suffix = "\"}}";

    /// <summary>Small UTF-8 action with a multibyte path.</summary>
    private static readonly byte[] UnicodeAction = """{"add":{"path":"é"}}"""u8.ToArray();

    /// <summary>Accepts the exact byte limit and rejects one byte less with or without a final line feed.</summary>
    /// <param name="lineFeed">Whether the final line has a line feed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExactAndOversizedFinalLine(bool lineFeed)
    {
        var line = UnicodeAction;
        var payload = lineFeed ? (byte[])[.. line, (byte)'\n'] : line;
        var rows = await Actions(payload, line.Length).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Path).IsEqualTo("é");
        await Assert.That(async () => await Actions(payload, line.Length - 1).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Counts a leading BOM and carriage return as line bytes but excludes line feed.</summary>
    /// <param name="bom">Whether to prefix a UTF-8 BOM.</param>
    /// <param name="carriageReturn">Whether to terminate with CRLF.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task BomAndCarriageReturnCountTowardLimit(bool bom, bool carriageReturn)
    {
        await using var buffer = new MemoryStream();
        if (bom)
        {
            buffer.Write(Encoding.UTF8.GetPreamble());
        }

        buffer.Write(UnicodeAction);
        if (carriageReturn)
        {
            buffer.WriteByte((byte)'\r');
        }

        buffer.WriteByte((byte)'\n');
        var payload = buffer.ToArray();
        var limit = payload.Length - 1;
        var rows = await Actions(payload, limit).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Path).IsEqualTo("é");
        await Assert.That(async () => await Actions(payload, limit - 1).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Reads many lines and a final line larger than 128 KiB across buffer refills.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeLineAndMultipleRefills()
    {
        var path = new string('x', LargePathLength);
        var line = Encoding.UTF8.GetBytes($"{Prefix}{path}{Suffix}");
        await using var buffer = new MemoryStream();
        for (var i = 0; i < SmallActions; i++)
        {
            buffer.Write(UnicodeAction);
            buffer.WriteByte((byte)'\n');
        }

        buffer.Write(line);
        var payload = buffer.ToArray();
        var rows = await Actions(payload, line.Length).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SmallActions + 1);
        await Assert.That(rows[^1].Path).IsEqualTo(path);
        await Assert.That(rows[^1].Ordinal).IsEqualTo((long)SmallActions);
        var commits = await DeltaLakeHistory.ReadAsync(0, 0, Resolver(payload), line.Length, CancellationToken.None).ToArrayAsync();
        await Assert.That(commits.Length).IsEqualTo(1);
        await Assert.That(commits[0].ActionCount).IsEqualTo((long)SmallActions + 1);
        await Assert.That(commits[0].AddedFiles).IsEqualTo((long)SmallActions + 1);
    }

    /// <summary>Reads actions from one in-memory log.</summary>
    /// <param name="payload">UTF-8 log bytes.</param>
    /// <param name="limit">Maximum bytes in a line.</param>
    /// <returns>The history action stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<DeltaLakeAction> Actions(byte[] payload, int limit) =>
        DeltaLakeHistory.ReadActionsAsync(0, 0, Resolver(payload), limit, CancellationToken.None);

    /// <summary>Creates fresh readable streams for the in-memory log.</summary>
    /// <param name="payload">UTF-8 log bytes.</param>
    /// <returns>A resolver for the fixture.</returns>
    private static Func<string, CancellationToken, ValueTask<Stream>> Resolver(byte[] payload) =>
        (_, token) =>
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(payload, writable: false));
        };
}
