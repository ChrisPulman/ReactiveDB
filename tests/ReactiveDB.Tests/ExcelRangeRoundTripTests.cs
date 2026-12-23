// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks range readers against workbooks produced by the original single-sheet writer.</summary>
public sealed class ExcelRangeRoundTripTests
{
    /// <summary>Written worksheet name.</summary>
    private const string Sheet = "Values";

    /// <summary>Expected range width and row count.</summary>
    private const int Two = 2;

    /// <summary>Fractional numeric fixture.</summary>
    private const double Fraction = 1.25;

    /// <summary>All range overloads retain selected cells and their physical value types.</summary>
    /// <param name="overload">Range overload selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task OriginalWriterRoundTripsThroughAllRangeOverloads(int overload)
    {
        await using var stream = new MemoryStream();
        object?[][] source = [["outside", "雪", true], ["ignored", Fraction, null]];
        await ExcelWorkbook.WriteAsync(stream, source.ToAsyncEnumerable(), Sheet, CancellationToken.None);
        stream.Position = 0;
        const string range = "$B$1:C2";
        var rows = overload switch
        {
            0 => ExcelWorkbook.ReadRangeAsync(stream, range),
            1 => ExcelWorkbook.ReadRangeAsync(stream, range, CancellationToken.None),
            Two => ExcelWorkbook.ReadRangeAsync(stream, range, Sheet),
            _ => ExcelWorkbook.ReadRangeAsync(stream, range, Sheet, CancellationToken.None),
        };
        var actual = await rows.ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(Two);
        await Assert.That(actual[0].Length).IsEqualTo(Two);
        await Assert.That(actual[1].Length).IsEqualTo(Two);
        await Assert.That(actual[0][0]).IsEqualTo("雪");
        await Assert.That(actual[0][1] is true).IsTrue();
        await Assert.That(actual[1][0]).IsEqualTo((decimal)Fraction);
        await Assert.That(actual[1][1]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A missing named sheet fails while preserving caller ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingNamedSheetIsRejected()
    {
        await using var stream = new MemoryStream();
        object?[][] source = [["value"]];
        await ExcelWorkbook.WriteAsync(stream, source.ToAsyncEnumerable(), Sheet, CancellationToken.None);
        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1", "Missing", CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
