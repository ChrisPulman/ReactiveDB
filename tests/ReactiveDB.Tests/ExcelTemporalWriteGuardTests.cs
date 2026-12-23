// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks typed temporal workbook writer input guards.</summary>
public sealed class ExcelTemporalWriteGuardTests
{
    /// <summary>The supported worksheet name.</summary>
    private const string Sheet = "Data";

    /// <summary>The first unsupported typed workbook sheet count.</summary>
    private const int TooManySheets = 4092;

    /// <summary>Unsupported timezone-bearing and pre-epoch temporal values cannot become spreadsheet serials.</summary>
    /// <param name="kind">Invalid temporal representation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("clock-max")]
    [Arguments("offset")]
    [Arguments("utc")]
    [Arguments("local")]
    [Arguments("early-date")]
    [Arguments("early-timestamp")]
    [Arguments("negative-duration")]
    public async Task InvalidTemporalValues(string kind)
    {
        object value = kind switch
        {
            "clock-max" => TimeOnly.MaxValue,
            "offset" => DateTimeOffset.UnixEpoch,
            "utc" => DateTime.UnixEpoch,
            "local" => DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Local),
            "early-date" => DateOnly.MinValue,
            "early-timestamp" => DateTime.MinValue,
            _ => TimeSpan.FromTicks(-1),
        };
        await using var output = new MemoryStream();
        await Assert.That(async () => await ExcelWorkbook.WriteTypedAsync(output, Rows(value), Sheet, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>The original text writer still rejects durations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LegacyDuration()
    {
        await using var output = new MemoryStream();
        object?[][] rows = [[TimeSpan.Zero]];
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(output, rows.ToAsyncEnumerable())).Throws<ArgumentException>();
    }

    /// <summary>Typed workbook names use the same strict worksheet validation as legacy writing.</summary>
    /// <param name="name">Invalid worksheet name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("a:b")]
    [Arguments("a/b")]
    [Arguments("'Data")]
    [Arguments("12345678901234567890123456789012")]
    public async Task InvalidNames(string name)
    {
        await using var output = new MemoryStream();
        await Assert.That(async () => await ExcelWorkbook.WriteTypedAsync(output, AsyncEnumerable.Empty<object?[]>(), name, CancellationToken.None))
            .Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Sheet counts account for typed-style package parts and reject empty or excessive workbooks.</summary>
    /// <param name="count">Invalid worksheet count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(TooManySheets)]
    public async Task InvalidSheetCount(int count)
    {
        var sheets = new ExcelWorksheet[count];
        for (var index = 0; index < count; index++)
        {
            sheets[index] = new($"S{index.ToString(CultureInfo.InvariantCulture)}", AsyncEnumerable.Empty<object?[]>());
        }

        await using var output = new MemoryStream();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsTypedAsync(output, sheets, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Duplicate sheet names and unsupported destinations fail before writing output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateNamesAndDestinationGuards()
    {
        var rows = AsyncEnumerable.Empty<object?[]>();
        ExcelWorksheet[] duplicate = [new(Sheet, rows), new("dAtA", rows)];
        await using var output = new MemoryStream();
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsTypedAsync(output, duplicate, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
        await using var readOnly = new MemoryStream([], writable: false);
        await Assert.That(async () => await ExcelWorkbook.WriteTypedAsync(readOnly, rows, Sheet, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await ExcelWorkbook.WriteTypedAsync(null!, rows, Sheet, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExcelWorkbook.WriteTypedAsync(output, null!, Sheet, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>Produces one unsupported temporal cell.</summary>
    /// <param name="value">Temporal input.</param>
    /// <returns>The input row.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(object value)
    {
        await Task.CompletedTask;
        yield return [value];
    }
}
