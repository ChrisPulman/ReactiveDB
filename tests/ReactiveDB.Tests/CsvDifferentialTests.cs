// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Bounded differential checks of fragmented CSV transport.</summary>
public sealed class CsvDifferentialTests
{
    /// <summary>Compares independently encoded records and writer output with the original values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SeededFragmentation()
    {
        const uint seed = 28_922;
        const int iterations = 40;
        const int maximumColumns = 12;
        const int maximumFragment = 7;
        var state = seed;
        char[] delimiters = [',', ';', '|', '\t'];
        string?[] values = [null, string.Empty, "plain", "a,b;c|d\te", "a\"b", "x\r\ny", "\r", "\n", "日本語😀é", " space "];
        foreach (var delimiter in delimiters)
        {
            var options = new CsvOptions(delimiter, '"');
            for (var iteration = 0; iteration < iterations; iteration++)
            {
                var expected = new string?[1 + Next(ref state, maximumColumns)];
                var fields = new string[expected.Length];
                for (var column = 0; column < expected.Length; column++)
                {
                    var value = values[Next(ref state, values.Length)];
                    expected[column] = value;
                    fields[column] = value is null ? string.Empty : $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
                }

                var encoded = $"{string.Join(delimiter, fields)}\r\n";
                using var reader = new FragmentedReader(encoded, 1 + Next(ref state, maximumFragment));
                var actual = await Csv.ReadAsync(reader, options, CancellationToken.None).SingleAsync();
                await Assert.That(actual).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
                var table = new Table<int, string?[]>(static _ => 0);
                _ = await table.InsertAsync([expected]);
                await using var writer = new StringWriter(CultureInfo.InvariantCulture);
                await Assert.That(await Csv.WriteAsync(table.ReadAsync(), writer, options, CancellationToken.None)).IsEqualTo(1L);
                using var written = new FragmentedReader(writer.ToString(), 1);
                await Assert.That(await Csv.ReadAsync(written, options, CancellationToken.None).SingleAsync()).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
            }
        }
    }

    /// <summary>Rejects malformed quotes even when every character arrives separately.</summary>
    /// <param name="text">Malformed record.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("\"unfinished")]
    [Arguments("plain\"quote")]
    [Arguments("\"closed\"suffix")]
    [Arguments("\"escaped\"\"")]
    public async Task FragmentedMalformed(string text)
    {
        using var reader = new FragmentedReader(text, 1);
        await Assert.That(async () => await Csv.ReadAsync(reader, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Advances a deterministic bounded corpus generator.</summary>
    /// <param name="state">Current state.</param>
    /// <param name="bound">Exclusive upper bound.</param>
    /// <returns>A bounded index.</returns>
    private static int Next(ref uint state, int bound)
    {
        const uint multiplier = 1_664_525;
        const uint increment = 1_013_904_223;
        state = unchecked((state * multiplier) + increment);
        return (int)(state % (uint)bound);
    }

    /// <summary>Limits each read to a fixed fragment.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="fragment">Maximum read size.</param>
    private sealed class FragmentedReader(string text, int fragment) : StringReader(text)
    {
        /// <summary>Reads at most one fragment.</summary>
        /// <param name="buffer">Destination.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Characters copied.</returns>
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default) => base.ReadAsync(buffer[..Math.Min(fragment, buffer.Length)], cancellationToken);
    }
}
