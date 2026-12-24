// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks window reductions over reordered and repeated selected lanes.</summary>
public sealed class IntegerWindowSelectionTests
{
    /// <summary>Last physical position in the first validity word.</summary>
    private const int LastFirstWord = 63;

    /// <summary>First physical position in the second validity word.</summary>
    private const int FirstSecondWord = 64;

    /// <summary>Second physical position in the second validity word.</summary>
    private const int SecondSecondWord = 65;

    /// <summary>Number of physical values.</summary>
    private const int PhysicalCount = 66;

    /// <summary>First valid value.</summary>
    private const int Five = 5;

    /// <summary>Repeated value on the first word boundary.</summary>
    private const int Seven = 7;

    /// <summary>Value on the second word boundary.</summary>
    private const int Eleven = 11;

    /// <summary>Two logical rows.</summary>
    private const int Two = 2;

    /// <summary>Three logical rows.</summary>
    private const int Three = 3;

    /// <summary>Frame sum of twelve.</summary>
    private const int Twelve = 12;

    /// <summary>Frame sum of fourteen.</summary>
    private const int Fourteen = 14;

    /// <summary>Frame sum of sixteen.</summary>
    private const int Sixteen = 16;

    /// <summary>Frame sum of eighteen.</summary>
    private const int Eighteen = 18;

    /// <summary>Frame sum of nineteen.</summary>
    private const int Nineteen = 19;

    /// <summary>Average of six.</summary>
    private const double Six = 6D;

    /// <summary>Average of eight.</summary>
    private const double Eight = 8D;

    /// <summary>Average of nine.</summary>
    private const double Nine = 9D;

    /// <summary>Count of selected values in the first batch.</summary>
    private const int Split = 3;

    /// <summary>Selected physical positions, including duplicate valid and null entries.</summary>
    private static readonly int[] Selection = [SecondSecondWord, FirstSecondWord, LastFirstWord, LastFirstWord, 0, FirstSecondWord, SecondSecondWord];

    /// <summary>Validity bits set at physical positions zero, 63 and 65.</summary>
    private static readonly ulong[] Validity = [0x8000000000000001UL, Two];

    /// <summary>Expected aggregate values in logical selection order.</summary>
    private static readonly IntegerWindow[] Expected =
    [
        new(Two, 1, Eleven, Eleven, Eleven),
        new(Three, Two, Eighteen, Seven, Eleven),
        new(Three, Two, Fourteen, Seven, Seven),
        new(Three, Three, Nineteen, Five, Seven),
        new(Three, Two, Twelve, Five, Seven),
        new(Three, Two, Sixteen, Five, Eleven),
        new(Two, 1, Eleven, Eleven, Eleven),
    ];

    /// <summary>Expected averages, including a three-value frame containing the repeated lane.</summary>
    private static readonly double?[] Averages = [Eleven, Nine, Seven, (double)Nineteen / Three, Six, Eight, Eleven];

    /// <summary>Preserves selection order, duplicates and nulls across bitmap and batch boundaries.</summary>
    /// <param name="streamed">Whether to split the logical input across asynchronous batches.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SelectedWindows_FollowLogicalOrder(bool streamed)
    {
        var values = Values();
        IntegerWindow[] actual;
        if (streamed)
        {
            IntegerBatch[] batches =
            [
                new(values, Validity, Selection.AsMemory(0, Split)),
                new(values, Validity, Selection.AsMemory(Split)),
            ];
            actual = await batches.ToAsyncEnumerable().WindowsAsync(1, 1, CancellationToken.None).ToArrayAsync();
        }
        else
        {
            actual = new IntegerWindow[Selection.Length];
            new IntegerBatch(values, Validity, Selection).WriteWindows(1, 1, actual);
        }

        await Assert.That(actual.Length).IsEqualTo(Expected.Length);
        for (var index = 0; index < Expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(Expected[index]);
            await Assert.That(actual[index].Average).IsEqualTo(Averages[index]);
        }
    }

    /// <summary>Repeated null lanes contribute row counts while every numeric result remains null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedNulls_KeepEmptyAggregates()
    {
        int[] selection = [FirstSecondWord, FirstSecondWord];
        var batch = new IntegerBatch(Values(), Validity, selection);
        var windows = new IntegerWindow[selection.Length];
        batch.WriteWindows(1, 1, windows);
        foreach (var window in windows)
        {
            await Assert.That(window.RowCount).IsEqualTo(Two);
            await Assert.That(window.Count).IsEqualTo(0);
            await Assert.That(window.Sum).IsNull();
            await Assert.That(window.Minimum).IsNull();
            await Assert.That(window.Maximum).IsNull();
            await Assert.That(window.Average).IsNull();
        }
    }

    /// <summary>Creates physical values spanning two validity words.</summary>
    /// <returns>Physical column values.</returns>
    private static int[] Values()
    {
        var values = new int[PhysicalCount];
        values[0] = Five;
        values[LastFirstWord] = Seven;
        values[SecondSecondWord] = Eleven;
        return values;
    }
}
