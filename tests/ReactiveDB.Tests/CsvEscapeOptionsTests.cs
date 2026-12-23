// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV escape configuration and validation.</summary>
public sealed class CsvEscapeOptionsTests
{
    /// <summary>Example unquoted null marker.</summary>
    private const string Marker = "NA";

    /// <summary>Existing constructors default the escape character to the chosen quote.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefaultEscapeMatchesQuote()
    {
        await Assert.That(CsvOptions.Default.Escape).IsEqualTo('"');
        await Assert.That(new CsvOptions(';', '|').Escape).IsEqualTo('|');
        await Assert.That(new CsvOptions(';', '|', Marker).Escape).IsEqualTo('|');
    }

    /// <summary>Explicit escape may match the quote or be distinct from it.</summary>
    /// <param name="escape">Requested escape character.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments('"')]
    [Arguments('\\')]
    public async Task ExplicitEscapeIsPreserved(char escape)
    {
        var options = new CsvOptions(',', '"', Marker, escape);
        await Assert.That(options.Delimiter).IsEqualTo(',');
        await Assert.That(options.Quote).IsEqualTo('"');
        await Assert.That(options.Escape).IsEqualTo(escape);
        await Assert.That(options.NullString).IsEqualTo(Marker);
    }

    /// <summary>Allows the escape character in an unquoted null marker when it differs from the quote.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MarkerMayContainDistinctEscape()
    {
        const string marker = "N\\A";
        var options = new CsvOptions(',', '"', marker, '\\');
        await Assert.That(options.NullString).IsEqualTo(marker);
        await Assert.That(options.Escape).IsEqualTo('\\');
    }

    /// <summary>Rejects control characters, surrogate halves, and the delimiter as escapes.</summary>
    /// <param name="escape">Invalid escape character.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments('\0')]
    [Arguments('\t')]
    [Arguments('\r')]
    [Arguments('\n')]
    [Arguments('\u007f')]
    [Arguments('\ud800')]
    [Arguments('\udfff')]
    [Arguments(',')]
    public async Task RejectInvalidEscape(char escape)
    {
        var error = await Assert.That(() => new CsvOptions(',', '"', Marker, escape)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(error!.ParamName).IsEqualTo("escape");
    }
}
