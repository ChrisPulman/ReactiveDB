// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks CSV round trips with an escape distinct from the quote.</summary>
public sealed class CsvEscapeRoundTripTests
{
    /// <summary>Writes the exact dialect representation and reads each field back.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EscapedQuotesAndEscapesRoundTrip()
    {
        const string expected = "\"a\\\"b\",\"a\\\\b,c\",literal\\path,NULL,,\"NULL\",\"x\r\ny\"\n";
        string?[][] rows = [["a\"b", "a\\b,c", "literal\\path", null, string.Empty, "NULL", "x\r\ny"]];
        var options = new CsvOptions(',', '"', "NULL", '\\');
        await using var writer = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await Csv.WriteAsync(rows.ToAsyncEnumerable(), writer, options, CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(writer.ToString()).IsEqualTo(expected);

        using var reader = new StringReader(writer.ToString());
        var actual = await Csv.ReadAsync(reader, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        for (var row = 0; row < rows.Length; row++)
        {
            await Assert.That(actual[row].Length).IsEqualTo(rows[row].Length);
            for (var column = 0; column < rows[row].Length; column++)
            {
                await Assert.That(actual[row][column]).IsEqualTo(rows[row][column]);
            }
        }
    }
}
