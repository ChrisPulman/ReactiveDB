// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks end-to-end worksheet targeting for defined ranges.</summary>
public sealed class ExcelDefinedRangeReadTests
{
    /// <summary>Number of defined names in the fixture.</summary>
    private const int NameCount = 3;

    /// <summary>Number of rows and columns in the local rectangle.</summary>
    private const int Dimension = 2;

    /// <summary>Value on the second worksheet.</summary>
    private const decimal OtherValue = 99M;

    /// <summary>Values in the first worksheet rectangle.</summary>
    private const decimal TopLeft = 11M;

    /// <summary>Upper right value.</summary>
    private const decimal TopRight = 12M;

    /// <summary>Lower left value.</summary>
    private const decimal BottomLeft = 21M;

    /// <summary>Lower right value.</summary>
    private const decimal BottomRight = 22M;

    /// <summary>Defined names targeting both sheets and one unsupported expression.</summary>
    private const string Names = "<definedName name='Global'>'O''Brien 2'!$A$1</definedName>"
        + "<definedName name='Local' localSheetId='0'>Data!$A$1:$B$2</definedName>"
        + "<definedName name='Calculated'>SUM(Data!$A$1)</definedName>";

    /// <summary>Reads global and local ranges from their declared worksheets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinedNamesReadTargetedWorksheets()
    {
        await using var stream = ExcelDefinedFixture.Create(Names);
        var names = await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(NameCount);
        await Assert.That(names[0].Name).IsEqualTo("Global");
        await Assert.That(names[0].Scope).IsNull();
        stream.Position = 0;
        var global = await names[0].ReadRangeAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(global.Length).IsEqualTo(1);
        await Assert.That(global[0].Length).IsEqualTo(1);
        await Assert.That(global[0][0]).IsEqualTo(OtherValue);
        await Assert.That(stream.CanRead).IsTrue();

        await Assert.That(names[1].Name).IsEqualTo("Local");
        await Assert.That(names[1].Scope).IsEqualTo("Data");
        stream.Position = 0;
        var local = await names[1].ReadRangeAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(local.Length).IsEqualTo(Dimension);
        await Assert.That(local[0].Length).IsEqualTo(Dimension);
        await Assert.That(local[1].Length).IsEqualTo(Dimension);
        await Assert.That(local[0][0]).IsEqualTo(TopLeft);
        await Assert.That(local[0][1]).IsEqualTo(TopRight);
        await Assert.That(local[1][0]).IsEqualTo(BottomLeft);
        await Assert.That(local[1][1]).IsEqualTo(BottomRight);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects unsupported expressions before a range enumeration starts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedExpressionIsRejectedEagerly()
    {
        await using var stream = ExcelDefinedFixture.Create(Names);
        var names = await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None);
        var unsupported = names[NameCount - 1];
        await Assert.That(unsupported.Name).IsEqualTo("Calculated");
        stream.Position = 0;
        await Assert.That(() => unsupported.ReadRangeAsync(stream, CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(stream.Position).IsEqualTo(0L);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
