// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks selectable CSV syntax.</summary>
public sealed class CsvDialectTests
{
    /// <summary>Preserves escaping, nulls, empty text and embedded newlines.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RoundTrip()
    {
        var options = new CsvOptions(';', '\'');
        await Assert.That(new CsvOptions('\t', '"').Delimiter).IsEqualTo('\t');
        const string text = "id;;'';'a;b';'c''d';'x\r\ny';a,b\n";
        using var reader = new StringReader(text);
        var rows = await Csv.ReadAsync(reader, options, CancellationToken.None).ToArrayAsync();
        await using var writer = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.That(await Csv.WriteAsync(Rows(rows), writer, options, CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(writer.ToString()).IsEqualTo(text);
        await Assert.That(rows[0][1]).IsNull();
        await Assert.That(rows[0][2]).IsEqualTo(string.Empty);
    }

    /// <summary>Rejects invalid syntax characters.</summary>
    /// <param name="delimiter">Separator character.</param>
    /// <param name="quote">Quote character.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments('\n', '"')]
    [Arguments('\ud800', '"')]
    [Arguments(',', '\r')]
    [Arguments(',', '\ud800')]
    [Arguments(',', ',')]
    public async Task InvalidCharacters(char delimiter, char quote) =>
        await Assert.That(() => new CsvOptions(delimiter, quote)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Rejects missing options and missing records.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullArguments()
    {
        using var reader = new StringReader(string.Empty);
        await Assert.That(() => Csv.ReadAsync(reader, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => Csv.ReadAsync(null!, CsvOptions.Default, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await Csv.WriteAsync(Rows([]), TextWriter.Null, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await Csv.WriteAsync(Rows([null!]), TextWriter.Null, CsvOptions.Default, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Produces asynchronous rows.</summary>
    /// <param name="rows">Input rows.</param>
    /// <returns>Asynchronous records.</returns>
    private static async IAsyncEnumerable<string?[]> Rows(string?[][] rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }
}
