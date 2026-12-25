// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Results;

/// <summary>Checks finished rows in another order.</summary>
public sealed class SortedRowsTests
{
    /// <summary>Rows that fill many pages.</summary>
    private const int ManyRows = 20_000;

    /// <summary>A step without a common divisor with <see cref="ManyRows"/>, which mixes the rows.</summary>
    private const int Step = 7919;

    /// <summary>Memory that forces almost everything into the file.</summary>
    private const long SmallMemory = 10_000;

    /// <summary>A file limit that is never reached.</summary>
    private const long LargeDisk = 1L << 30;

    /// <summary>Year of the tested dates.</summary>
    private const int Year = 2026;

    /// <summary>A small number.</summary>
    private const int Two = 2;

    /// <summary>A larger number.</summary>
    private const int Three = 3;

    /// <summary>A number in another type.</summary>
    private const long Nine = 9;

    /// <summary>The largest number.</summary>
    private const int Ten = 10;

    /// <summary>An exact number with a fraction.</summary>
    private const decimal Fraction = 1.5M;

    /// <summary>Values of every type are sorted by their meaning, and missing ones come last in both directions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComparesByMeaning()
    {
        await Assert.That(Sort([Ten, Nine, null, Fraction, (double)Two], false)).IsEqualTo("1.5,2,9,10,null");
        await Assert.That(Sort([Ten, Nine, null, Fraction, (double)Two], true)).IsEqualTo("10,9,2,1.5,null");
        const string wide = "12345678901234567890123456789012.5";
        await Assert.That(Sort([ExactDecimal.Parse(wide), Fraction, ExactDecimal.Parse($"-{wide}")], false)).IsEqualTo($"-{wide},1.5,{wide}");
        await Assert.That(Sort(["b", "A", "c", null, "a"], false)).IsEqualTo("A,a,b,c,null");
        await Assert.That(Sort([long.MaxValue, long.MaxValue - 1], false)).IsEqualTo($"{long.MaxValue - 1},{long.MaxValue}");
        var day = new DateOnly(Year, Two, 1);
        await Assert.That(Sort([day, new DateTime(Year, 1, 1, 0, 0, 0, DateTimeKind.Utc)], false)).IsEqualTo("2026-01-01,2026-02-01");
        var (days, hours) = (TimeSpan.FromDays(Two), TimeSpan.FromHours(Three));
        await Assert.That(Sort([days, hours], false)).IsEqualTo($"{CellText.Format(hours)},{CellText.Format(days)}");
        await Assert.That(Sort(["x", Three, day], false)).IsEqualTo("3,2026-02-01,x");
    }

    /// <summary>The rows of a large result are read in their new order, wherever they are stored.</summary>
    /// <param name="memory">Bytes kept in memory.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(SmallMemory)]
    [Arguments(ResultStorage.DefaultMemory)]
    public async Task ReadsInTheNewOrder(long memory)
    {
        using var directory = new TemporaryDirectory();
        using var storage = new ResultStorage(directory.Path, memory, LargeDisk);
        using var pages = new ResultPages(new(), storage);
        for (var row = 0; row < ManyRows; row++)
        {
            _ = pages.Add([(long)row * Step % ManyRows, row]);
        }

        var sorted = SortedRows.Create(pages, 0, true, CancellationToken.None);
        await Assert.That(sorted.Count).IsEqualTo(ManyRows);
        var expected = ManyRows;
        var differences = 0;
        await foreach (var row in sorted.ScanAsync(0, ManyRows, CancellationToken.None))
        {
            expected--;
            differences += (long)row[0]! == expected ? 0 : 1;
        }

        await Assert.That((expected, differences)).IsEqualTo((0, 0));
        await Eventually.HoldsAsync(() => sorted.Row(1) is not null);
        await Assert.That((long)sorted.Row(1)![0]!).IsEqualTo(ManyRows - 1 - 1);
    }

    /// <summary>Long values take little memory while they are sorted, because only their start decides, and equal starts keep their order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongValuesAreCut()
    {
        const int length = 10_000;
        var text = new string('x', length);
        await Assert.That(((string)ValueOrder.Key(text)!).Length).IsLessThan(length / Ten);
        await Assert.That(((string)ValueOrder.Key(new byte[length])!).Length).IsLessThan(length / Ten);
        using var directory = new TemporaryDirectory();
        using var storage = new ResultStorage(directory.Path, SmallMemory, LargeDisk);
        using var pages = new ResultPages(new(), storage);
        _ = pages.Add([$"{text}b"]);
        _ = pages.Add([$"{text}a"]);
        _ = pages.Add([$"w{text}"]);
        var sorted = SortedRows.Create(pages, 0, false, CancellationToken.None);
        var order = new List<char>();
        await foreach (var row in sorted.ScanAsync(0, sorted.Count, CancellationToken.None))
        {
            order.Add(((string)row[0]!)[^1]);
        }

        await Assert.That(string.Concat(order)).IsEqualTo("xba");
    }

    /// <summary>Sorting stops when it is no longer needed, because many long rows take seconds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsWhenCanceled()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(() => ValueOrder.Sort(["b", "a"], false, canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Sorts values and describes them.</summary>
    /// <param name="values">Values.</param>
    /// <param name="isDescending">Whether the largest value comes first.</param>
    /// <returns>Sorted texts, separated by commas.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Sort(object?[] values, bool isDescending) =>
        string.Join(',', Array.ConvertAll(ValueOrder.Sort(Array.ConvertAll(values, ValueOrder.Key), isDescending, CancellationToken.None), index => values[index] switch
        {
            null => "null",
            double number => number.ToString(CultureInfo.InvariantCulture),
            var value => CellText.Format(value),
        }));
}
