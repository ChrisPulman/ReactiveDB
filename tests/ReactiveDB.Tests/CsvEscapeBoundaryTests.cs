// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks distinct CSV escape sequences across input boundaries.</summary>
public sealed class CsvEscapeBoundaryTests
{
    /// <summary>Unquoted marker for null fields.</summary>
    private const string NullMarker = "NULL";

    /// <summary>Number of records in the shared fixture.</summary>
    private const int RecordCount = 2;

    /// <summary>Expected first record.</summary>
    private static readonly string?[] First = ["a\"b\\c,日本😀\r\nz", null, NullMarker];

    /// <summary>Expected second record.</summary>
    private static readonly string?[] Second = ["tail\\end", "quote\"end", "plain"];

    /// <summary>Gets the shared UTF-8 input, including quotes, escapes and line breaks.</summary>
    private static ReadOnlySpan<byte> Input => "\"a\\\"b\\\\c,日本😀\r\nz\",NULL,\"NULL\"\r\n\"tail\\\\end\",\"quote\\\"end\",plain"u8;

    /// <summary>Checks every character split, including between escape and escaped character.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryCharacterSplit()
    {
        var options = new CsvOptions(',', '"', NullMarker, '\\');
        var text = Encoding.UTF8.GetString(Input);
        for (var split = 1; split < text.Length; split++)
        {
            using var reader = new SplitReader(text, split);
            await CheckAsync(reader, options);
        }
    }

    /// <summary>Decodes split multibyte UTF-8 and escape sequences from one-byte stream reads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FragmentedUtf8Stream()
    {
        var bytes = Input.ToArray();
        await using var stream = new FragmentedStream(bytes);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        await CheckAsync(reader, new(',', '"', NullMarker, '\\'));
        await Assert.That(stream.SuccessfulReads).IsEqualTo(bytes.Length);
    }

    /// <summary>Places an escape at the end of the parser buffer and its target in the next buffer.</summary>
    /// <param name="escaped">The escaped quote or escape character.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments('"')]
    [Arguments('\\')]
    public async Task EscapeAtParserBufferBoundary(char escaped)
    {
        const int paddingLength = 4094;
        var prefix = new string('x', paddingLength);
        using var reader = new StringReader($"\"{prefix}\\{escaped}end\"\n");
        var rows = await Csv.ReadAsync(reader, new(',', '"', NullMarker, '\\'), CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsEqualTo($"{prefix}{escaped}end");
    }

    /// <summary>Checks independently specified records and field order.</summary>
    /// <param name="reader">CSV input.</param>
    /// <param name="options">CSV dialect.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(TextReader reader, CsvOptions options)
    {
        var rows = await Csv.ReadAsync(reader, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        await Assert.That(rows[0]).IsEquivalentTo(First, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(rows[1]).IsEquivalentTo(Second, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Ends the first character read at the selected split.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="split">First read length.</param>
    private sealed class SplitReader(string text, int split) : StringReader(text)
    {
        /// <summary>Whether the initial read has completed.</summary>
        private bool _read;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            var limit = _read ? buffer.Length : Math.Min(buffer.Length, split);
            _read = true;
            return base.ReadAsync(buffer[..limit], cancellationToken);
        }
    }

    /// <summary>Supplies at most one encoded byte per asynchronous read.</summary>
    /// <param name="bytes">UTF-8 input.</param>
    private sealed class FragmentedStream(byte[] bytes) : MemoryStream(bytes)
    {
        /// <summary>Gets the number of nonempty byte reads.</summary>
        internal int SuccessfulReads { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
            if (count != 0)
            {
                SuccessfulReads++;
            }

            return count;
        }
    }
}
