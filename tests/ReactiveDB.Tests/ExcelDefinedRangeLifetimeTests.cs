// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks public defined-range execution failures and physical padding.</summary>
public sealed class ExcelDefinedRangeLifetimeTests
{
    /// <summary>Defined name selecting a rectangle extending beyond physical rows and columns.</summary>
    private const string PaddedDefinition = """<definedName name="Padded">Data!$B$1:$D$3</definedName>""";

    /// <summary>Expected selected width and height.</summary>
    private const int Extent = 3;

    /// <summary>Third selected row index.</summary>
    private const int FinalRow = 2;

    /// <summary>First selected fixture value.</summary>
    private const decimal FirstValue = 12M;

    /// <summary>Second selected fixture value.</summary>
    private const decimal SecondValue = 22M;

    /// <summary>A syntactically supported definition can refer to a sheet absent from the package.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AbsentSheetFailsDuringPublicRangeRead()
    {
        const string names = """<definedName name="MissingSheet">Missing!$A$1</definedName>""";
        await using var stream = ExcelDefinedFixture.Create(names);
        var definitions = await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None);
        await Assert.That(definitions.Count).IsEqualTo(1);
        await Assert.That(definitions[0].TryGetRange(out var sheet, out var range)).IsTrue();
        await Assert.That(sheet).IsEqualTo("Missing");
        await Assert.That(range).IsEqualTo("$A$1");
        stream.Position = 0;
        await Assert.That(async () => await definitions[0].ReadRangeAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Cancellation after discovery prevents range execution without closing the workbook.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationBeforeRangeEnumerationLeavesWorkbookOpen()
    {
        await using var stream = ExcelDefinedFixture.Create(PaddedDefinition);
        var definitions = await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None);
        stream.Position = 0;
        using var cancellation = new CancellationTokenSource();
        var rows = definitions[0].ReadRangeAsync(stream, cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Defined rectangles preserve requested coordinates and pad missing columns and rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DefinedRangePadsMissingColumnsAndRows()
    {
        await using var stream = ExcelDefinedFixture.Create(PaddedDefinition);
        var definitions = await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None);
        stream.Position = 0;
        var rows = await definitions[0].ReadRangeAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Extent);
        await Assert.That(rows[0][0]).IsEqualTo((object)FirstValue);
        await Assert.That(rows[1][0]).IsEqualTo((object)SecondValue);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index].Length).IsEqualTo(Extent);
            for (var column = 1; column < Extent; column++)
            {
                await Assert.That(rows[index][column]).IsNull();
            }
        }

        await Assert.That(rows[FinalRow][0]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
