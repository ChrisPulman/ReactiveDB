// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks explicit ISO date cells independently of numeric temporal styles.</summary>
public sealed class ExcelTemporalIsoTests
{
    /// <summary>Exact roundtrip temporal format.</summary>
    private const string Roundtrip = "O";

    /// <summary>Date-only ISO cell produces a calendar date.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsoDateProducesDateOnly()
    {
        await using var stream = ExcelTemporalFixture.Open("<c t='d'><v>2024-02-29</v></c>");
        var row = await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync();
        await Assert.That(row[0]!.GetType()).IsEqualTo(typeof(DateOnly));
        await Assert.That(((DateOnly)row[0]!).ToString(Roundtrip, CultureInfo.InvariantCulture)).IsEqualTo("2024-02-29");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Local ISO timestamps retain unspecified kind and exact fractional ticks.</summary>
    /// <param name="iso">Cell text.</param>
    /// <param name="expected">Canonical roundtrip representation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("2024-02-29T12:34:56", "2024-02-29T12:34:56.0000000")]
    [Arguments("2024-02-29T12:34:56.1234567", "2024-02-29T12:34:56.1234567")]
    public async Task LocalIsoTimestampPreservesKind(string iso, string expected)
    {
        await using var stream = ExcelTemporalFixture.Open($"<c t='d'><v>{iso}</v></c>");
        var row = await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync();
        var value = (DateTime)row[0]!;
        await Assert.That(value.Kind).IsEqualTo(DateTimeKind.Unspecified);
        await Assert.That(value.ToString(Roundtrip, CultureInfo.InvariantCulture)).IsEqualTo(expected);
    }

    /// <summary>Explicit zones produce offset timestamps without normalizing the supplied offset.</summary>
    /// <param name="iso">Cell text.</param>
    /// <param name="expected">Canonical offset representation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("2024-02-29T12:34:56Z", "2024-02-29T12:34:56.0000000+00:00")]
    [Arguments("2024-02-29T12:34:56.1+05:30", "2024-02-29T12:34:56.1000000+05:30")]
    [Arguments("2024-02-29T12:34:56-14:00", "2024-02-29T12:34:56.0000000-14:00")]
    public async Task ZonedIsoTimestampPreservesOffset(string iso, string expected)
    {
        await using var stream = ExcelTemporalFixture.Open($"<c t='d'><v>{iso}</v></c>");
        var row = await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync();
        var value = (DateTimeOffset)row[0]!;
        await Assert.That(value.ToString(Roundtrip, CultureInfo.InvariantCulture)).IsEqualTo(expected);
    }

    /// <summary>Malformed explicit ISO date cells fail rather than becoming ordinary strings.</summary>
    /// <param name="iso">Invalid ISO text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("not-a-date")]
    [Arguments("2023-02-29")]
    [Arguments("2024-13-01")]
    [Arguments("2024-01-01T24:00:00")]
    [Arguments("2024-01-01T12:00")]
    [Arguments("2024-01-01T12:00:00.12345678")]
    [Arguments("2024-01-01T12:00:00+14:01")]
    [Arguments("2024-01-01T12:00:00+15:00")]
    [Arguments(" 2024-01-01")]
    [Arguments("2024-01-01 ")]
    public async Task RejectsMalformedIsoCells(string iso)
    {
        await using var stream = ExcelTemporalFixture.Open($"<c t='d'><v>{iso}</v></c>");
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
