// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks every two-buffer boundary against independently specified CSV records.</summary>
public sealed class CsvExhaustiveSplitTests
{
    /// <summary>Preserves state when any character boundary separates consecutive reads.</summary>
    /// <param name="delimiter">Field separator.</param>
    /// <param name="quote">Field quoting character.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(',', '"')]
    [Arguments(';', '"')]
    [Arguments('|', '\'')]
    [Arguments('\t', '"')]
    public async Task EveryTwoBufferBoundary(char delimiter, char quote)
    {
        var text = string.Concat(
            $"{quote}first\r\nsecond\nthird\rfourth{quote}{delimiter}{quote}a{quote}{quote}b{quote}{delimiter}",
            $"{quote}{quote}{delimiter}{delimiter}{quote}NULL{quote}{delimiter}日本語😀é\r\n",
            $"{quote}inside{delimiter}field{quote}{delimiter}終𝄞é{delimiter}\r\n",
            $"tail{delimiter}{quote}last{quote}");
        string?[][] expected =
        [
            ["first\r\nsecond\nthird\rfourth", $"a{quote}b", string.Empty, null, "NULL", "日本語😀é"],
            [$"inside{delimiter}field", "終𝄞é", null],
            ["tail", "last"],
        ];
        var options = new CsvOptions(delimiter, quote);
        for (var split = 1; split < text.Length; split++)
        {
            using var reader = new TwoBufferReader(text, split);
            var actual = await Csv.ReadAsync(reader, options, CancellationToken.None).ToArrayAsync();
            await Assert.That(actual.Length).IsEqualTo(expected.Length);
            for (var row = 0; row < expected.Length; row++)
            {
                await Assert.That(actual[row]).IsEquivalentTo(expected[row], TUnit.Assertions.Enums.CollectionOrdering.Matching);
            }

            await Assert.That(reader.SuccessfulReads).IsEqualTo(TwoBufferReader.ExpectedReads);
        }
    }

    /// <summary>Reads headers, CRLF, empty text and null through the SQL binding at every split.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HeaderAndNulls()
    {
        const string text = "a,b\r\n1,\"x\r\ny\"\r\n2,\"\"\r\n3,\r\n";
        const string sql = "SELECT * FROM read_csv('input', header=true, columns={'id':'INTEGER','v':'VARCHAR'})";
        const int count = 3;
        for (var split = 1; split < text.Length; split++)
        {
            using var reader = new TwoBufferReader(text, split);
            var rows = await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(count);
            await Assert.That(rows[0]["v"]).IsEqualTo("x\r\ny");
            await Assert.That(rows[1]["v"]).IsEqualTo(string.Empty);
            await Assert.That(rows[2]["v"]).IsNull();
            await Assert.That(reader.SuccessfulReads).IsEqualTo(TwoBufferReader.ExpectedReads);
        }
    }

    /// <summary>Ends the first read at one selected character boundary.</summary>
    /// <param name="text">Input shorter than the parser buffer.</param>
    /// <param name="split">Length of the first read.</param>
    private sealed class TwoBufferReader(string text, int split) : StringReader(text)
    {
        /// <summary>Exactly two nonempty reads supply each fixture.</summary>
        internal const int ExpectedReads = 2;

        /// <summary>Gets the number of nonempty reads observed.</summary>
        internal int SuccessfulReads { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            var count = await base.ReadAsync(SuccessfulReads == 0 ? buffer[..Math.Min(buffer.Length, split)] : buffer, cancellationToken);
            if (count != 0)
            {
                SuccessfulReads++;
            }

            return count;
        }
    }
}
