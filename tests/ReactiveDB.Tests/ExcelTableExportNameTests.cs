// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks workbook-wide validation of exported table names.</summary>
public sealed class ExcelTableExportNameTests
{
    /// <summary>Maximum table name length.</summary>
    private const int MaximumNameLength = 255;

    /// <summary>Column name used for exported tables.</summary>
    private const string ValueColumn = "Value";

    /// <summary>Rejects invalid names before writing any workbook bytes.</summary>
    /// <param name="name">Invalid table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("1Table")]
    [Arguments("Table Name")]
    [Arguments("Table-Name")]
    [Arguments("A1")]
    [Arguments("xfd1048576")]
    [Arguments("R")]
    [Arguments("c")]
    [Arguments("RC")]
    [Arguments("R1C1")]
    [Arguments("r23c")]
    [Arguments("Rc45")]
    public async Task InvalidNameIsRejectedBeforeOutput(string name)
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(
            output,
            [new ExcelWorksheet("Data", rows) { Table = new(name, [ValueColumn]) }]))
            .Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Rejects a null table name before writing a workbook.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullNameIsRejectedBeforeOutput()
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(
            output,
            [new ExcelWorksheet("Data", rows) { Table = new(null!, [ValueColumn]) }]))
            .Throws<ArgumentNullException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Rejects a table name that exceeds the length limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveNameLengthIsRejectedBeforeOutput()
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        var name = new string('a', MaximumNameLength + 1);
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(
            output,
            [new ExcelWorksheet("Data", rows) { Table = new(name, [ValueColumn]) }]))
            .Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Table names are unique across sheets without regard to case.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateNameAcrossSheetsIsRejectedBeforeOutput()
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        ExcelWorksheet[] sheets =
        [
            new("First", rows) { Table = new("Sensors", [ValueColumn]) },
            new("Second", rows) { Table = new("sENSORS", [ValueColumn]) },
        ];
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, sheets)).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Allows non-reference names including values just beyond worksheet limits.</summary>
    /// <param name="name">Valid table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Rate")]
    [Arguments("Record")]
    [Arguments("R2Cost")]
    [Arguments("RC_Value")]
    [Arguments("_x0041_")]
    [Arguments("_")]
    [Arguments("A")]
    [Arguments("_1")]
    [Arguments("Table.Name_2")]
    [Arguments("XFE1")]
    [Arguments("A1048577")]
    public async Task ValidNamesAreAccepted(string name)
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        await ExcelWorkbook.WriteSheetsAsync(
            output,
            [new ExcelWorksheet("Data", rows) { Table = new(name, [ValueColumn]) }]);
        await Assert.That(output.Length).IsGreaterThan(0L);
    }

    /// <summary>Accepts a table name exactly at the length limit in typed export.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaximumLengthNameIsAccepted()
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        var name = new string('a', MaximumNameLength);
        await ExcelWorkbook.WriteSheetsTypedAsync(
            output,
            [new ExcelWorksheet("Data", rows) { Table = new(name, [ValueColumn]) }]);
        await Assert.That(output.Length).IsGreaterThan(0L);
    }
}
