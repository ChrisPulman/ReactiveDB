// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lazy enumeration of large blank worksheet ranges.</summary>
public sealed class ExcelRangeLazyTests
{
    /// <summary>Number of columns in the complete Excel grid.</summary>
    private const int GridWidth = 16_384;

    /// <summary>Number of rows in the small reuse range.</summary>
    private const int ReuseRows = 2;

    /// <summary>Disposing a partially read worksheet releases its entry before a second scan.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyExitFromPhysicalRow()
    {
        await using var input = ExcelRangeFixture.Create("<row><c><v>1</v></c></row><row/>");
        var rows = ExcelWorkbook.ReadRangeAsync(input, "A1:A2");
        await using (var cursor = rows.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[0]).IsEqualTo(1M);
        }

        input.Position = 0;
        await Assert.That(await ExcelWorkbook.ReadRangeAsync(input, "A2").CountAsync()).IsEqualTo(1);
    }

    /// <summary>Reading two rows of the full grid produces separate blanks and releases the stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullGridStopsAfterTwoBlankRows()
    {
        await using var stream = ExcelRangeFixture.Create(string.Empty);
        await using (var cursor = ExcelWorkbook.ReadRangeAsync(stream, "A1:XFD1048576", CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            var first = cursor.Current;
            await Assert.That(first.Length).IsEqualTo(GridWidth);
            await Assert.That(Array.TrueForAll(first, static value => value is null)).IsTrue();

            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            var second = cursor.Current;
            await Assert.That(second.Length).IsEqualTo(GridWidth);
            await Assert.That(Array.TrueForAll(second, static value => value is null)).IsTrue();
            await Assert.That(ReferenceEquals(first, second)).IsFalse();
            first[0] = "changed";
            await Assert.That(second[0]).IsNull();
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadRangeAsync(stream, "A1:B2", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ReuseRows);
        await Assert.That(rows[0].Length).IsEqualTo(ReuseRows);
        await Assert.That(Array.TrueForAll(rows[0], static value => value is null)).IsTrue();
        await Assert.That(Array.TrueForAll(rows[1], static value => value is null)).IsTrue();
    }
}
