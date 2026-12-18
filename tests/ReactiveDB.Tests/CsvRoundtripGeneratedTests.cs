// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks seeded, multi-record CSV round trips across short reads.</summary>
public sealed class CsvRoundtripGeneratedTests
{
    /// <summary>Compares generated records with independently encoded input and output.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GeneratedRecordsRoundtrip()
    {
        const uint seed = 39_122;
        const int rowCount = 24;
        const int columnCount = 5;
        const int maxFragment = 5;
        var state = seed;
        string?[] corpus = [null, string.Empty, "alpha", " space ", "日本語😀é", "a,b;c|d\te", "a\"b'c", "first\r\nsecond", "x\ny", "x\ry"];
        (char Delimiter, char Quote)[] dialects = [(',', '"'), (';', '"'), ('|', '\''), ('\t', '"')];
        foreach (var (delimiter, quote) in dialects)
        {
            var rows = new string?[rowCount][];
            for (var row = 0; row < rows.Length; row++)
            {
                rows[row] = new string?[columnCount];
                for (var column = 0; column < columnCount; column++)
                {
                    rows[row][column] = corpus[Next(ref state, corpus.Length)];
                }
            }

            var options = new CsvOptions(delimiter, quote);
            var input = EncodeRows(rows, delimiter, quote, true);
            using var reader = new FragmentedReader(input, maxFragment);
            var actual = await Csv.ReadAsync(reader, options, CancellationToken.None).ToArrayAsync();
            await AssertRows(actual, rows);

            await using var writer = new StringWriter(CultureInfo.InvariantCulture);
            await Assert.That(await Csv.WriteAsync(rows.ToAsyncEnumerable(), writer, options, CancellationToken.None)).IsEqualTo((long)rowCount);
            var expectedOutput = EncodeRows(rows, delimiter, quote, false);
            await Assert.That(writer.ToString()).IsEqualTo(expectedOutput);
            using var outputReader = new FragmentedReader(writer.ToString(), maxFragment);
            await AssertRows(await Csv.ReadAsync(outputReader, options, CancellationToken.None).ToArrayAsync(), rows);
        }
    }

    /// <summary>Encodes records independently of the CSV implementation.</summary>
    /// <param name="rows">Expected values.</param>
    /// <param name="delimiter">Field delimiter.</param>
    /// <param name="quote">Quote character.</param>
    /// <param name="quoteAll">Whether to quote every non-null field.</param>
    /// <returns>Encoded records.</returns>
    private static string EncodeRows(string?[][] rows, char delimiter, char quote, bool quoteAll)
    {
        var result = new StringBuilder();
        for (var row = 0; row < rows.Length; row++)
        {
            if (row > 0 && quoteAll)
            {
                _ = result.Append("\r\n");
            }

            for (var column = 0; column < rows[row].Length; column++)
            {
                if (column > 0)
                {
                    _ = result.Append(delimiter);
                }

                AppendValue(result, rows[row][column], delimiter, quote, quoteAll);
            }

            if (!quoteAll)
            {
                _ = result.Append('\n');
            }
        }

        return result.ToString();
    }

    /// <summary>Encodes one field.</summary>
    /// <param name="result">Destination.</param>
    /// <param name="value">Field value.</param>
    /// <param name="delimiter">Delimiter.</param>
    /// <param name="quote">Quote character.</param>
    /// <param name="quoteAll">Whether to quote all text.</param>
    private static void AppendValue(StringBuilder result, string? value, char delimiter, char quote, bool quoteAll)
    {
        if (value is null)
        {
            return;
        }

        var quoted = quoteAll || value.Length == 0 || value.AsSpan().ContainsAny([delimiter, quote, '\r', '\n']);
        if (!quoted)
        {
            _ = result.Append(value);
            return;
        }

        _ = result.Append(quote);
        _ = result.Append(value.Replace(quote.ToString(), $"{quote}{quote}", StringComparison.Ordinal));
        _ = result.Append(quote);
    }

    /// <summary>Advances the deterministic corpus generator.</summary>
    /// <param name="state">Generator state.</param>
    /// <param name="bound">Exclusive upper bound.</param>
    /// <returns>A corpus index.</returns>
    private static int Next(ref uint state, int bound)
    {
        const uint multiplier = 1_664_525;
        const uint increment = 1_013_904_223;
        state = unchecked((state * multiplier) + increment);
        return (int)((state >> 8) % (uint)bound);
    }

    /// <summary>Checks each row in order.</summary>
    /// <param name="actual">Parsed records.</param>
    /// <param name="expected">Original records.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRows(string?[][] actual, string?[][] expected)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEquivalentTo(expected[index], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
    }

    /// <summary>Cycles through bounded read sizes to split syntax tokens.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="maximum">Largest fragment.</param>
    private sealed class FragmentedReader(string text, int maximum) : StringReader(text)
    {
        /// <summary>Current fragment size.</summary>
        private int _size;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            _size = (_size % maximum) + 1;
            return base.ReadAsync(buffer[..Math.Min(buffer.Length, _size)], cancellationToken);
        }
    }
}
