// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed distinct escape sequences in the streaming CSV parser.</summary>
public sealed class CsvEscapeMalformedTests
{
    /// <summary>CSV dialect using backslash escapes and double-quote delimiters.</summary>
    private static readonly CsvOptions Options = new(',', '"', string.Empty, '\\');

    /// <summary>Reader chunk sizes that split escape sequences and CRLF.</summary>
    private static readonly int[] Chunks = [1, 2, 4096];

    /// <summary>Reports the logical record and field for malformed escape sequences after a multiline row.</summary>
    /// <param name="bad">Invalid second field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"a\\q\"")]
    [Arguments("\"a\\,")]
    [Arguments("\"a\\\n\"")]
    [Arguments("\"a\\")]
    [Arguments("\"a\"\"b\"")]
    public async Task MalformedEscape_ReportsRecordAndField(string bad)
    {
        foreach (var chunk in Chunks)
        {
            using var reader = new ChunkReader($"\"first\r\nrecord\",ok\r\nvalid,{bad}", chunk);
            await using var cursor = Csv.ReadAsync(reader, Options, CancellationToken.None).GetAsyncEnumerator();
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            var error = await Assert.That(async () => await cursor.MoveNextAsync()).Throws<FormatException>();
            await Assert.That(error!.Message).Contains("CSV record 2, field 2");
        }
    }

    /// <summary>Only the escape character and quote are valid escaped characters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidEscapes_PreserveQuoteAndEscapeAcrossReads()
    {
        foreach (var chunk in Chunks)
        {
            using var reader = new ChunkReader("\"a\\\"b\\\\c\",tail", chunk);
            var row = await Csv.ReadAsync(reader, Options, CancellationToken.None).SingleAsync();
            const int fields = 2;
            await Assert.That(row.Length).IsEqualTo(fields);
            await Assert.That(row[0]).IsEqualTo("a\"b\\c");
            await Assert.That(row[1]).IsEqualTo("tail");
        }
    }

    /// <summary>Restricts parser reads to exercise escape state across buffer boundaries.</summary>
    /// <param name="text">CSV source.</param>
    /// <param name="chunk">Largest read.</param>
    private sealed class ChunkReader(string text, int chunk) : StringReader(text)
    {
        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
    }
}
