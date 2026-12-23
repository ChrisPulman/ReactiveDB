// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks escape-aware dialect sampling and replay from stream-backed CSV input.</summary>
public sealed class CsvEscapeInferenceTests
{
    /// <summary>Inference character sample boundary.</summary>
    private const int SampleLength = 65_536;

    /// <summary>Inferred reader with a custom escape and automatic delimiter discovery.</summary>
    private const string Query = """SELECT id,label FROM read_csv_auto('input', header=true, escape='\')""";

    /// <summary>Text column name.</summary>
    private const string LabelColumn = "label";

    /// <summary>Rows including a sample-spanning record.</summary>
    private const int RowCount = 3;

    /// <summary>Separator detection skips escaped quotes and misleading separators in the header.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EscapedHeaderWithCarriageReturns()
    {
        using var reader = new StringReader("id;\"long!\",,,!!name\"\r1;alpha\r2;beta\r");
        const string sql = "SELECT id FROM read_csv_auto('input', header=true, escape='!') ORDER BY id";
        var rows = await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
    }

    /// <summary>An escaped quote cannot expose misleading delimiters in the first data record.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FirstRecordEscapedQuoteKeepsDelimiterDiscoveryInsideQuotes()
    {
        const string expected = "a\",comma,comma|pipe\tstill quoted";
        await using var stream = new MemoryStream("id;label\n1;\"a\\\",comma,comma|pipe\tstill quoted\"\n2;plain\n"u8.ToArray());
        using var reader = new StreamReader(stream);
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0][LabelColumn]).IsEqualTo(expected);
        await Assert.That(rows[1][LabelColumn]).IsEqualTo("plain");
    }

    /// <summary>A truncated inference sample replays the complete quoted field and split escape pair.</summary>
    /// <param name="splitEscape">Whether the sample stops immediately after the escape character.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SampleBoundaryInsideQuotedFieldReplaysCorrectly(bool splitEscape)
    {
        const string prefix = "id;label\n1;before\n2;\"";
        var paddingLength = splitEscape ? SampleLength - prefix.Length - 1 : SampleLength;
        var padding = new string('x', paddingLength);
        const string suffix = "\",misleading|separator\tinside";
        var input = $"{prefix}{padding}\\{suffix}\"\n3;after\n";
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(input));
        using var reader = new StreamReader(stream);
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][LabelColumn]).IsEqualTo("before");
        await Assert.That(rows[1][LabelColumn]).IsEqualTo(padding + suffix);
        await Assert.That(rows[2][LabelColumn]).IsEqualTo("after");
    }
}
