// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit CSV null markers without conflating literal and empty text.</summary>
public sealed class CsvNullMarkerTests
{
    /// <summary>Marker text is null only when unquoted, and empty text remains empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitMarkerRoundTrips()
    {
        const int EmptyIndex = 2;
        const string Marker = "NULL";
        var options = new CsvOptions(',', '"', Marker);
        using var input = new StringReader("NULL,\"NULL\",,\"\"\n");
        var rows = await Csv.ReadAsync(input, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsNull();
        await Assert.That(rows[0][1]).IsEqualTo(Marker);
        await Assert.That(rows[0][EmptyIndex]).IsEqualTo(string.Empty);
        await using var output = new StringWriter();
        using var source = new StringReader("NULL,\"NULL\",,text\n");
        _ = await Csv.WriteAsync(Csv.ReadAsync(source, options, CancellationToken.None), output, options, CancellationToken.None);
        await Assert.That(output.ToString()).IsEqualTo("NULL,\"NULL\",,text\n");
    }

    /// <summary>Markers containing syntax cannot be represented as unquoted null.</summary>
    /// <param name="marker">Invalid marker.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(",")]
    [Arguments("\"")]
    [Arguments("\r")]
    [Arguments("\n")]
    public async Task InvalidMarkersAreRejected(string marker) =>
        await Assert.That(() => new CsvOptions(',', '"', marker)).Throws<ArgumentException>();

    /// <summary>Both COPY directions accept explicit null options and non-CSV formats reject them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CopyNullOptions()
    {
        const string Options = "FORMAT CSV, NULL 'missing'";
        const string Marker = "missing";
        await Assert.That(SqlTransferOptions.Parse(Options, null, SqlTransferOptions.CopyTo).Csv.NullString).IsEqualTo(Marker);
        await Assert.That(SqlTransferOptions.Parse(Options, null, SqlTransferOptions.CopyFrom).Csv.NullString).IsEqualTo(Marker);
        await Assert.That(static () => SqlTransferOptions.Parse("FORMAT JSON, NULL 'missing'", null, SqlTransferOptions.CopyTo)).Throws<FormatException>();
        await Assert.That(new CsvOptions(',', '"').NullString).IsEqualTo(string.Empty);
    }
}
