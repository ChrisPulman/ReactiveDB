// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV state transitions independently of reader buffering.</summary>
public sealed class CsvReadBoundaryTests
{
    /// <summary>Escaped and multiline fields expected in the first record.</summary>
    private static readonly string?[] QuotedRecord = ["a\"b", string.Empty, null, "a\rb\nc\r\nd"];

    /// <summary>Trailing null field expected in the third record.</summary>
    private static readonly string?[] TailRecord = ["tail", null];

    /// <summary>A blank record contains one null field.</summary>
    private static readonly string?[] BlankRecord = [null];

    /// <summary>The final record has no terminator.</summary>
    private static readonly string?[] LastRecord = ["last"];

    /// <summary>Every short read preserves quotes, escaped quotes, nulls and embedded terminators.</summary>
    /// <param name="chunk">Maximum reader chunk size.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4096)]
    public async Task QuotedFieldsAcrossReads(int chunk)
    {
        const int fieldLength = 8191;
        const int recordCount = 5;
        var large = new string('x', fieldLength);
        using var reader = new ChunkReader($"\"a\"\"b\",\"\",,\"a\rb\nc\r\nd\"\r\n\"{large}\"\rtail,\r\n\r\nlast", chunk);
        var rows = await Csv.ReadAsync(reader, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(recordCount);
        await Assert.That(rows[0]).IsEquivalentTo(QuotedRecord);
        await Assert.That(rows[1].Length).IsEqualTo(1);
        await Assert.That(rows[1][0]).IsEqualTo(large);
        await Assert.That(rows[2]).IsEquivalentTo(TailRecord);
        await Assert.That(rows[3]).IsEquivalentTo(BlankRecord);
        await Assert.That(rows[4]).IsEquivalentTo(LastRecord);
    }

    /// <summary>Malformed quotes identify their logical record and field across one-character reads.</summary>
    /// <param name="bad">Invalid field.</param>
    /// <param name="reason">Expected quoting failure.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("a\"b", "Unexpected quote inside an unquoted CSV field")]
    [Arguments("\"a\"b", "Unexpected text after a quoted CSV field")]
    [Arguments("\"a", "Unterminated CSV quote")]
    [Arguments("\"a\"\"", "Unterminated CSV quote")]
    public async Task MalformedDataHasContext(string bad, string reason)
    {
        using var reader = new ChunkReader($"\"embedded\r\nline\"\r\nok,{bad}", 1);
        var error = await Assert.That(async () => await Csv.ReadAsync(reader, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo($"{reason} at CSV record 2, field 2.");
    }

    /// <summary>No phantom records follow a final terminator or an empty stream.</summary>
    /// <param name="text">Input stream.</param>
    /// <param name="count">Expected logical records.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("", 0)]
    [Arguments("\r", 1)]
    [Arguments("\r\n", 1)]
    [Arguments("\n", 1)]
    [Arguments("\r\r", 2)]
    [Arguments("\"\"\r\n", 1)]
    [Arguments(",", 1)]
    public async Task FinalTerminators(string text, int count)
    {
        using var reader = new ChunkReader(text, 1);
        var rows = await Csv.ReadAsync(reader, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }

    /// <summary>A token remains effective while a buffered record is being yielded.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationBetweenRecords()
    {
        using var source = new CancellationTokenSource();
        using var reader = new StringReader("one\r\ntwo");
        await using var cursor = Csv.ReadAsync(reader, source.Token).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await source.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Null readers fail before enumeration begins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullReader() => await Assert.That(static () => Csv.ReadAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();

    /// <summary>Limits each read without changing the underlying text.</summary>
    /// <param name="text">CSV input.</param>
    /// <param name="chunk">Maximum characters per read.</param>
    private sealed class ChunkReader(string text, int chunk) : StringReader(text)
    {
        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
    }
}
