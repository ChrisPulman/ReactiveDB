// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks multi-sheet export argument validation before output.</summary>
public sealed class ExcelSheetArgumentsTests
{
    /// <summary>First unsupported worksheet count.</summary>
    private const int ExcessSheets = 4093;

    /// <summary>Valid worksheet name used in argument tests.</summary>
    private const string Data = "Data";

    /// <summary>Rejects null arguments and sheet members before starting the archive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArguments()
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        ExcelWorksheet[] valid = [new(Data, rows)];
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(null!, valid)).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, null!)).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, [null!])).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, [new(null!, rows)])).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, [new(Data, null!)])).Throws<ArgumentNullException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Checks every worksheet name, including case-insensitive duplicates, before output.</summary>
    /// <param name="name">Invalid or duplicate later worksheet name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("12345678901234567890123456789012")]
    [Arguments("'Data")]
    [Arguments("Data'")]
    [Arguments("a:b")]
    [Arguments("a\\b")]
    [Arguments("a/b")]
    [Arguments("a?b")]
    [Arguments("a*b")]
    [Arguments("a[b")]
    [Arguments("a]b")]
    [Arguments("gOOD")]
    public async Task InvalidNamesAreRejectedBeforeOutput(string name)
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        ExcelWorksheet[] sheets = [new("Good", rows), new(name, rows)];
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, sheets)).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Rejects zero or too many worksheets before writing the ZIP header.</summary>
    /// <param name="count">Number of worksheet definitions.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(ExcessSheets)]
    public async Task InvalidSheetCount(int count)
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        var sheets = new ExcelWorksheet[count];
        for (var index = 0; index < sheets.Length; index++)
        {
            sheets[index] = new($"Sheet{index}", rows);
        }

        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, sheets)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Rejects a read-only destination without modifying its existing contents.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyDestination()
    {
        const byte sentinel = 7;
        await using var output = new MemoryStream([sentinel], writable: false);
        ExcelWorksheet[] sheets = [new(Data, AsyncEnumerable.Empty<object?[]>())];
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(output, sheets)).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(1L);
        await Assert.That(output.ToArray()[0]).IsEqualTo(sentinel);
    }
}
