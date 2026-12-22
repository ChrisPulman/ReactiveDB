// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Xml;

namespace ReactiveDB.Tests;

/// <summary>Verifies invalid workbook export values are rejected.</summary>
public sealed class ExcelInvalidExportTests
{
    /// <summary>First unsupported text length.</summary>
    private const int Oversize = 32_768;

    /// <summary>Rejects unsupported cell types.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsUnsupportedCell() => RejectsArgumentAsync([new object()]);

    /// <summary>Rejects non-finite floating-point cell values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNonFiniteCells()
    {
        object[] values = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        foreach (var value in values)
        {
            await RejectsArgumentAsync([value]);
        }
    }

    /// <summary>Rejects a string longer than the Excel cell limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsOverlongString() => RejectsArgumentAsync([new string('a', Oversize)]);

    /// <summary>Rejects a row wider than the Excel column limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsOverwideRow() => RejectsArgumentAsync(new object?[16_385]);

    /// <summary>Rejects a null row in the input sequence.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RejectsNullRow() => RejectsArgumentAsync(null!);

    /// <summary>Rejects characters that cannot appear in worksheet XML.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidXmlString()
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(stream, Row(["invalid\u0001text"]))).Throws<XmlException>();
    }

    /// <summary>Even empty physical rows count toward the worksheet limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsExcessRows()
    {
        const int maximumRows = 1_048_576;
        await using var stream = new MemoryStream();
        var rows = Enumerable.Repeat(Array.Empty<object?>(), maximumRows + 1).ToAsyncEnumerable();
        await Assert.That(() => ExcelWorkbook.WriteAsync(stream, rows)).Throws<ArgumentException>();
    }

    /// <summary>Asserts that a row is rejected as an invalid argument.</summary>
    /// <param name="row">Row to export.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectsArgumentAsync(object?[] row)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(stream, Row(row))).Throws<ArgumentException>();
    }

    /// <summary>Produces one row for an export attempt.</summary>
    /// <param name="row">Row to yield.</param>
    /// <returns>Asynchronous input sequence.</returns>
    private static async IAsyncEnumerable<object?[]> Row(object?[] row)
    {
        await Task.CompletedTask;
        yield return row;
    }
}
