// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks custom Excel number format classification and typed reads.</summary>
public sealed class ExcelTemporalCustomTests
{
    /// <summary>Distinguishes temporal tokens from quoted, escaped and later-section literals.</summary>
    /// <param name="code">Custom Excel format.</param>
    /// <param name="expected">Expected temporal kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"yyyy", typeof(decimal))]
    [Arguments("[]", typeof(decimal))]
    [Arguments("[h", typeof(decimal))]
    [Arguments("[hhm]", typeof(decimal))]
    [Arguments("apple", typeof(decimal))]
    [Arguments("A/P", typeof(TimeOnly))]
    [Arguments("mm", typeof(DateOnly))]
    [Arguments("0.00", typeof(decimal))]
    [Arguments("\"yyyy hh:mm\" 0.00", typeof(decimal))]
    [Arguments("\\d\\m\\h 0", typeof(decimal))]
    [Arguments("[Red]0.00", typeof(decimal))]
    [Arguments("0.00;yyyy-mm-dd", typeof(decimal))]
    [Arguments("yyyy-mm-dd", typeof(DateOnly))]
    [Arguments("dd/mm/yyyy", typeof(DateOnly))]
    [Arguments("mmm d, yyyy", typeof(DateOnly))]
    [Arguments("yyyy\\-mm\\-dd", typeof(DateOnly))]
    [Arguments("yyyy\" h:mm\"", typeof(DateOnly))]
    [Arguments("[>=1]yyyy-mm-dd;0", typeof(DateOnly))]
    [Arguments("h:mm:ss", typeof(TimeOnly))]
    [Arguments("mm:ss", typeof(TimeOnly))]
    [Arguments("h:mm AM/PM", typeof(TimeOnly))]
    [Arguments("\"yyyy\" hh:mm", typeof(TimeOnly))]
    [Arguments("[h]:mm:ss", typeof(TimeSpan))]
    [Arguments("[m]:ss", typeof(TimeSpan))]
    [Arguments("[s].000", typeof(TimeSpan))]
    [Arguments("yyyy-mm-dd hh:mm:ss", typeof(DateTime))]
    public async Task ClassifiesCustomFormats(string code, Type expected)
    {
        const int formatId = 164;
        var styles = $"<numFmts><numFmt numFmtId='164' formatCode='{code}'/></numFmts>" + ExcelTemporalFixture.Styles(formatId);
        await using var stream = ExcelTemporalFixture.Open("<c><v>0.5</v></c>", styles);
        await using var reader = ExcelWorkbook.ReadTypedAsync(stream).GetAsyncEnumerator();
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(reader.Current[0]!.GetType()).IsEqualTo(expected);
    }

    /// <summary>Applies custom style declarations when reading typed cell values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsCustomStyles()
    {
        const string formats = "<numFmts count='5'>"
            + "<numFmt numFmtId='164' formatCode='yyyy-mm-dd'/>"
            + "<numFmt numFmtId='165' formatCode='hh:mm:ss'/>"
            + "<numFmt numFmtId='166' formatCode='[h]:mm:ss'/>"
            + "<numFmt numFmtId='167' formatCode='yyyy-mm-dd hh:mm'/>"
            + "<numFmt numFmtId='168' formatCode='&quot;yyyy&quot; 0.00'/>"
            + "</numFmts>";
        const string cells = "<c r='A1' s='0'><v>61</v></c><c r='B1' s='1'><v>0.5</v></c>"
            + "<c r='C1' s='2'><v>1.5</v></c><c r='D1' s='3'><v>61.5</v></c>"
            + "<c r='E1' s='4'><v>61.25</v></c>";
        const int dateStyle = 164;
        const int timeStyle = 165;
        const int durationStyle = 166;
        const int timestampStyle = 167;
        const int numberStyle = 168;
        await using var stream = ExcelTemporalFixture.Open(cells, formats + ExcelTemporalFixture.Styles(dateStyle, timeStyle, durationStyle, timestampStyle, numberStyle));
        var row = await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).SingleAsync();
        const int year = 1900;
        const int month = 3;
        const int noon = 12;
        const int hours = 36;
        const int durationColumn = 2;
        const int timestampColumn = 3;
        const int numberColumn = 4;
        const decimal rawNumber = 61.25M;
        await Assert.That(row[0]).IsEqualTo(new DateOnly(year, month, 1));
        await Assert.That(row[1]).IsEqualTo(new TimeOnly(noon, 0));
        await Assert.That(row[durationColumn]).IsEqualTo(TimeSpan.FromHours(hours));
        await Assert.That(row[timestampColumn]).IsEqualTo(new DateTime(year, month, 1, noon, 0, 0, DateTimeKind.Unspecified));
        await Assert.That(row[numberColumn]).IsEqualTo(rawNumber);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
