// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks table column validation before workbook export writes.</summary>
public sealed class ExcelTableExportColumnTests
{
    /// <summary>Name of the first worksheet.</summary>
    private const string FirstSheet = "Data";

    /// <summary>Name of the worksheet containing the invalid table.</summary>
    private const string SecondSheet = "Other";

    /// <summary>Name of the first valid table.</summary>
    private const string FirstTable = "FirstTable";

    /// <summary>Name of the table under validation.</summary>
    private const string SecondTable = "SecondTable";

    /// <summary>Valid column name.</summary>
    private const string Column = "Alpha";

    /// <summary>First unsupported column name length.</summary>
    private const int ExcessNameLength = 256;

    /// <summary>First unsupported number of columns.</summary>
    private const int ExcessColumns = 16_385;

    /// <summary>Existing destination content checked after rejection.</summary>
    private const byte Sentinel = 0x5a;

    /// <summary>Rejects null, blank, oversized, and invalid XML column names.</summary>
    /// <param name="typed">Whether to use the typed writer.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsInvalidColumnNames(bool typed)
    {
        string?[] names = [null, string.Empty, "   ", new string('x', ExcessNameLength), "bad\u0001", "\ud800"];
        foreach (var name in names)
        {
            await AssertRejectedAsync([Column, name!], typed);
        }
    }

    /// <summary>Rejects case-insensitive duplicate column names.</summary>
    /// <param name="typed">Whether to use the typed writer.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsDuplicateNames(bool typed) =>
        AssertRejectedAsync([Column, "aLPHA"], typed);

    /// <summary>Rejects null, empty, and oversized column lists.</summary>
    /// <param name="typed">Whether to use the typed writer.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsInvalidColumnCounts(bool typed)
    {
        await AssertRejectedAsync(null!, typed);
        await AssertRejectedAsync([], typed);
        var names = new string[ExcessColumns];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = $"Column{index.ToString(CultureInfo.InvariantCulture)}";
        }

        await AssertRejectedAsync(names, typed);
    }

    /// <summary>Checks rejection before any bytes are written, even for a later sheet.</summary>
    /// <param name="columns">Invalid table columns.</param>
    /// <param name="typed">Whether to use the typed writer.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRejectedAsync(IReadOnlyList<string> columns, bool typed)
    {
        await using var output = new MemoryStream();
        output.WriteByte(Sentinel);
        output.Position = 0;
        var rows = AsyncEnumerable.Empty<object?[]>();
        await Assert.That(async () =>
        {
            ExcelWorksheet[] sheets =
            [
                new(FirstSheet, rows) { Table = new(FirstTable, [Column]) },
                new(SecondSheet, rows) { Table = new(SecondTable, columns) },
            ];
            if (typed)
            {
                await ExcelWorkbook.WriteSheetsTypedAsync(output, sheets, CancellationToken.None);
            }
            else
            {
                await ExcelWorkbook.WriteSheetsAsync(output, sheets, CancellationToken.None);
            }
        }).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(1L);
        await Assert.That(output.Position).IsEqualTo(0L);
        await Assert.That(output.ToArray()[0]).IsEqualTo(Sentinel);
        await Assert.That(output.CanWrite).IsTrue();
    }
}
