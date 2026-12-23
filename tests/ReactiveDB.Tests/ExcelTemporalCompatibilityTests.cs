// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks opt-in temporal reading preserves legacy and unstyled scalar behavior.</summary>
public sealed class ExcelTemporalCompatibilityTests
{
    /// <summary>Unstyled scalar cells, including cached formula and floating-point fallback.</summary>
    private const string Scalars = "<c r='A1' t='inlineStr'><is><t>inline</t></is></c>"
        + "<c r='B1' t='str'><f>ignored()</f><v>cached</v></c><c r='C1' t='b'><v>1</v></c>"
        + "<c r='D1'/><c r='E1'><v>42.5</v></c><c r='F1'><v>1e100</v></c>";

    /// <summary>Exact ordinary numeric cell.</summary>
    private const decimal DecimalValue = 42.5M;

    /// <summary>Numeric value outside decimal range.</summary>
    private const double LargeDouble = 1e100;

    /// <summary>Typed reading without styles keeps strings, booleans, blank cells and numeric fallback unchanged.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnstyledScalarsMatchLegacyReading()
    {
        await using var stream = ExcelTemporalFixture.Open(Scalars);
        var legacy = await ExcelWorkbook.ReadAsync(stream).SingleAsync();
        stream.Position = 0;
        var typed = await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync();
        await Assert.That(typed.Length).IsEqualTo(legacy.Length);
        for (var index = 0; index < typed.Length; index++)
        {
            await Assert.That(typed[index]).IsEqualTo(legacy[index]);
        }

        const int booleanIndex = 2;
        const int blankIndex = 3;
        const int decimalIndex = 4;
        const int doubleIndex = 5;
        await Assert.That(typed[0]).IsEqualTo("inline");
        await Assert.That(typed[1]).IsEqualTo("cached");
        await Assert.That(typed[booleanIndex] is true).IsTrue();
        await Assert.That(typed[blankIndex]).IsNull();
        await Assert.That(typed[decimalIndex]).IsEqualTo(DecimalValue);
        await Assert.That(typed[doubleIndex]).IsEqualTo(LargeDouble);
    }

    /// <summary>ISO date cells retain raw text in legacy mode and become temporal values only in typed mode.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IsoDateCellConversionIsOptInWithoutStyles()
    {
        const string date = "2026-01-02";
        await using var stream = ExcelTemporalFixture.Open($"<c r='A1' t='d'><v>{date}</v></c>");
        var legacy = await ExcelWorkbook.ReadAsync(stream).SingleAsync();
        stream.Position = 0;
        var typed = await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync();
        await Assert.That(legacy[0]).IsEqualTo(date);
        await Assert.That(typed[0]).IsEqualTo(DateOnly.ParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Cached numeric formulas with date formatting change representation only for typed reading.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CachedFormulaSerialIsRawInLegacyMode()
    {
        const int dateFormat = 14;
        await using var stream = ExcelTemporalFixture.Open("<c r='A1' s='0'><f>1+1</f><v>2</v></c>", ExcelTemporalFixture.Styles(dateFormat));
        var legacy = await ExcelWorkbook.ReadAsync(stream).SingleAsync();
        stream.Position = 0;
        var typed = await ExcelWorkbook.ReadTypedAsync(stream).SingleAsync();
        const decimal serial = 2M;
        await Assert.That(legacy[0]).IsEqualTo(serial);
        await Assert.That(typed[0]).IsEqualTo(DateOnly.ParseExact("1900-01-02", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }
}
