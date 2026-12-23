// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks valid Excel range addresses at column and row boundaries.</summary>
public sealed class ExcelRangeAddressTests
{
    /// <summary>Value in the final selected cell.</summary>
    private const string Last = "last";

    /// <summary>Two rows spanning the Z to AA column transition.</summary>
    private const string TransitionRows = "<row r='2'><c r='Z2' t='inlineStr'><is><t>left</t></is></c>"
        + "<c r='AA2' t='inlineStr'><is><t>right</t></is></c></row>"
        + "<row r='3'><c r='AA3' t='inlineStr'><is><t>last</t></is></c></row>";

    /// <summary>First row and the bottom-right legal cell.</summary>
    private const string EdgeRows = "<row r='1'><c r='A1' t='inlineStr'><is><t>first</t></is></c></row>"
        + "<row r='1048576'><c r='XFD1048576' t='inlineStr'><is><t>last</t></is></c></row>";

    /// <summary>Case-insensitive and mixed absolute references select the same cells.</summary>
    /// <param name="range">Valid two-dimensional range.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Z2:AA3")]
    [Arguments("$Z$2:$AA$3")]
    [Arguments("$z2:aA$3")]
    [Arguments("z$2:$aa3")]
    public async Task TransitionAcrossZAndAa(string range)
    {
        await using var source = ExcelRangeFixture.Create(TransitionRows);
        var rows = await ExcelWorkbook.ReadRangeAsync(source, range, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0].Length).IsEqualTo(count);
        await Assert.That(rows[1].Length).IsEqualTo(count);
        await Assert.That(rows[0][0]).IsEqualTo("left");
        await Assert.That(rows[0][1]).IsEqualTo("right");
        await Assert.That(rows[1][0]).IsNull();
        await Assert.That(rows[1][1]).IsEqualTo(Last);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Single-cell and equivalent repeated bounds accept the last legal Excel address.</summary>
    /// <param name="range">Bottom-right address in a valid spelling.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("XFD1048576")]
    [Arguments("$xFd$1048576")]
    [Arguments("xFD1048576:XFD1048576")]
    public async Task MaximumAddress(string range)
    {
        await using var source = ExcelRangeFixture.Create(EdgeRows);
        var rows = await ExcelWorkbook.ReadRangeAsync(source, range, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsEqualTo(Last);
    }

    /// <summary>A mixed-case range ending at XFD retains a missing preceding cell.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MaximumAddressAsRangeEndpoint()
    {
        await using var source = ExcelRangeFixture.Create(EdgeRows);
        var rows = await ExcelWorkbook.ReadRangeAsync(source, "xFc1048576:$XfD$1048576", CancellationToken.None).ToArrayAsync();
        const int width = 2;
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Length).IsEqualTo(width);
        await Assert.That(rows[0][0]).IsNull();
        await Assert.That(rows[0][1]).IsEqualTo(Last);
    }
}
