// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structured-table root, range, and row-count validation.</summary>
public sealed class ExcelTableSchemaTests
{
    /// <summary>Valid table columns for a two-column reference.</summary>
    private const string Columns = "<tableColumns><tableColumn name=\"Id\"/><tableColumn name=\"Value\"/></tableColumns>";

    /// <summary>Valid table display name.</summary>
    private const string TableName = "Sensors";

    /// <summary>Valid table reference.</summary>
    private const string Reference = "B2:C5";

    /// <summary>Header row-count attribute name.</summary>
    private const string HeaderCount = "headerRowCount";

    /// <summary>Totals row-count attribute name.</summary>
    private const string TotalsCount = "totalsRowCount";

    /// <summary>Negative count value.</summary>
    private const string NegativeCount = "-1";

    /// <summary>Unsupported count greater than one.</summary>
    private const string ExcessCount = "2";

    /// <summary>Value exceeding the signed 32-bit range.</summary>
    private const string OverflowCount = "2147483648";

    /// <summary>Rejects a table part with the wrong root element.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsWrongRoot()
    {
        const string xml = $"<other displayName=\"{TableName}\" ref=\"{Reference}\">{Columns}</other>";
        await using var stream = ExcelTableFixture.Create(table: xml);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects missing or whitespace-only required table attributes.</summary>
    /// <param name="attributes">Attributes on the table element.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("ref=\"B2:C5\"")]
    [Arguments("displayName=\"Sensors\"")]
    [Arguments("displayName=\" \" ref=\"B2:C5\"")]
    [Arguments("displayName=\"Sensors\" ref=\" \"")]
    public async Task RejectsMissingOrBlankAttributes(string attributes)
    {
        var xml = $"<table {attributes}>{Columns}</table>";
        await using var stream = ExcelTableFixture.Create(table: xml);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects reversed, malformed, and out-of-bounds references.</summary>
    /// <param name="reference">Invalid A1 reference.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("C2:B5")]
    [Arguments("B5:C2")]
    [Arguments("XFE1:XFF2")]
    [Arguments("A1048577:B1048578")]
    [Arguments("A0:B1")]
    [Arguments("A1:B")]
    public async Task RejectsInvalidReference(string reference)
    {
        var xml = $"<table displayName=\"{TableName}\" ref=\"{reference}\">{Columns}</table>";
        await using var stream = ExcelTableFixture.Create(table: xml);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects unsupported, negative, malformed, and overflowing row counts.</summary>
    /// <param name="attribute">The count attribute to set.</param>
    /// <param name="value">The invalid value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(HeaderCount, NegativeCount)]
    [Arguments(HeaderCount, ExcessCount)]
    [Arguments(HeaderCount, "true")]
    [Arguments(HeaderCount, OverflowCount)]
    [Arguments(TotalsCount, NegativeCount)]
    [Arguments(TotalsCount, ExcessCount)]
    [Arguments(TotalsCount, "1.0")]
    [Arguments(TotalsCount, OverflowCount)]
    public async Task RejectsInvalidRowCount(string attribute, string value)
    {
        var xml = $"<table displayName=\"{TableName}\" ref=\"{Reference}\" {attribute}=\"{value}\">{Columns}</table>";
        await using var stream = ExcelTableFixture.Create(table: xml);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects valid individual counts whose sum exceeds the table height.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsCountsExceedingRangeHeight()
    {
        const string xml = $"<table displayName=\"{TableName}\" ref=\"B2:C2\" headerRowCount=\"1\" totalsRowCount=\"1\">{Columns}</table>";
        await using var stream = ExcelTableFixture.Create(table: xml);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream)).Throws<InvalidDataException>();
    }
}
