// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks every short string over a dialect-sensitive CSV alphabet.</summary>
public sealed class CsvEscapeMatrixTests
{
    /// <summary>Maximum generated field length, keeping the exhaustive matrix bounded.</summary>
    private const int MaximumLength = 3;

    /// <summary>Explicit unquoted SQL-null marker.</summary>
    private const string NullMarker = "NULL";

    /// <summary>Fixed row width used to check both field and record boundaries.</summary>
    private const int FieldCount = 3;

    /// <summary>Writer and reader preserve all short quote, escape, separator and newline combinations.</summary>
    /// <param name="delimiter">Field delimiter.</param>
    /// <param name="quote">Quoting character.</param>
    /// <param name="escape">Quoted-field escape character.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(',', '"', '"')]
    [Arguments(',', '"', '\\')]
    [Arguments(';', '\'', '\\')]
    [Arguments('|', '\'', '!')]
    public async Task ExhaustiveShortFieldsRoundTrip(char delimiter, char quote, char escape)
    {
        var options = new CsvOptions(delimiter, quote, NullMarker, escape);
        var fields = Generate(delimiter, quote, escape);
        var expected = new List<string?[]> { new string?[] { null, string.Empty, NullMarker } };
        foreach (var field in fields)
        {
            // Adjacent fields deliberately place the same special sequence at both field boundaries.
            expected.Add([field, $"{quote}{field}{escape}", field]);
        }

        await using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var written = await Csv.WriteAsync(expected.ToAsyncEnumerable(), writer, options, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)expected.Count);
        using var reader = new StringReader(writer.ToString());
        var actual = await Csv.ReadAsync(reader, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Count);
        for (var row = 0; row < expected.Count; row++)
        {
            await Assert.That(actual[row].Length).IsEqualTo(FieldCount);
            for (var column = 0; column < FieldCount; column++)
            {
                await Assert.That((row, column, actual[row][column])).IsEqualTo((row, column, expected[row][column]));
            }
        }
    }

    /// <summary>Generates strings by length without random input or unbounded recursion.</summary>
    /// <param name="delimiter">Dialect delimiter.</param>
    /// <param name="quote">Dialect quote.</param>
    /// <param name="escape">Dialect escape.</param>
    /// <returns>Every field of up to three alphabet characters.</returns>
    private static List<string> Generate(char delimiter, char quote, char escape)
    {
        char[] alphabet = ['a', delimiter, quote, escape, '\r', '\n'];
        var all = new List<string> { string.Empty };
        var previous = new List<string> { string.Empty };
        for (var length = 1; length <= MaximumLength; length++)
        {
            var next = new List<string>(previous.Count * alphabet.Length);
            foreach (var prefix in previous)
            {
                foreach (var character in alphabet)
                {
                    next.Add($"{prefix}{character}");
                }
            }

            all.AddRange(next);
            previous = next;
        }

        return all;
    }
}
