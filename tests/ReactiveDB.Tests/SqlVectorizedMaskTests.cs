// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable aggregate masks over loaded scan pages.</summary>
public sealed class SqlVectorizedMaskTests
{
    /// <summary>Number of rows spanning multiple validity words.</summary>
    private const int RowCount = 130;

    /// <summary>First row in the second validity word.</summary>
    private const int WordBoundary = 64;

    /// <summary>Row used for a NaN payload.</summary>
    private const int NaNRow = 65;

    /// <summary>Divisor for nullable integer values.</summary>
    private const int IntegerNullPeriod = 3;

    /// <summary>Divisor for nullable long values.</summary>
    private const int LongNullPeriod = 5;

    /// <summary>Divisor for nullable double values.</summary>
    private const int DoubleNullPeriod = 7;

    /// <summary>Divisor for nullable text values.</summary>
    private const int TextNullPeriod = 4;

    /// <summary>Long payload offset.</summary>
    private const long LongBase = 10_000_000_000;

    /// <summary>Fraction added to ordinary floating values.</summary>
    private const double Fraction = 0.5;

    /// <summary>Integer input slot.</summary>
    private const int IntegerSource = 0;

    /// <summary>Long input slot.</summary>
    private const int LongSource = 1;

    /// <summary>Double input slot.</summary>
    private const int DoubleSource = 2;

    /// <summary>Text input slot.</summary>
    private const int TextSource = 3;

    /// <summary>Integer output slot.</summary>
    private const int IntegerTarget = 4;

    /// <summary>Long output slot.</summary>
    private const int LongTarget = 5;

    /// <summary>Double output slot.</summary>
    private const int DoubleTarget = 6;

    /// <summary>Text output slot.</summary>
    private const int TextTarget = 7;

    /// <summary>COUNT(*) output slot.</summary>
    private const int CountTarget = 8;

    /// <summary>Selected rows include nulls, duplicates, and two word boundaries.</summary>
    private static readonly int[] Selected = [RowCount - 1, WordBoundary, 1, 0, WordBoundary - 1, NaNRow, WordBoundary];

    /// <summary>Copies selected non-null lanes without compacting them or changing their bits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedLanesPreserveValuesAndNulls()
    {
        using var scan = CreateScan();
        scan.LoadPage(CreatePage(), 0);
        scan.Mask(IntegerSource, IntegerTarget, Selected, CancellationToken.None);
        scan.Mask(LongSource, LongTarget, Selected, CancellationToken.None);
        scan.Mask(DoubleSource, DoubleTarget, Selected, CancellationToken.None);
        scan.Mask(TextSource, TextTarget, Selected, CancellationToken.None);
        scan.Mask(-1, CountTarget, Selected, CancellationToken.None);
        await Assert.That(scan.Count).IsEqualTo(RowCount);
        for (var row = 0; row < scan.Count; row++)
        {
            var included = Array.IndexOf(Selected, row) >= 0;
            await CheckIntegerAsync(scan, IntegerSource, IntegerTarget, row, included);
            await CheckIntegerAsync(scan, LongSource, LongTarget, row, included);
            var input = scan.Doubles(DoubleSource);
            var output = scan.Doubles(DoubleTarget);
            var valid = included && input.IsValid(row);
            await Assert.That(output.IsValid(row)).IsEqualTo(valid);
            if (valid)
            {
                await Assert.That(BitConverter.DoubleToInt64Bits(output.Value(row))).IsEqualTo(BitConverter.DoubleToInt64Bits(input.Value(row)));
            }

            var textValid = included && scan.OrderKey(TextSource, row).Valid;
            await Assert.That(scan.OrderKey(TextTarget, row).Valid).IsEqualTo(textValid);
            var text = scan.Texts(TextTarget)[row];
            await Assert.That(text).IsEqualTo(textValid ? scan.Texts(TextSource)[row] : null);
            var count = scan.Integers(CountTarget);
            await Assert.That(count.IsValid(row)).IsEqualTo(included);
            if (!included)
            {
                continue;
            }

            await Assert.That(count.Value(row)).IsEqualTo(1L);
        }
    }

    /// <summary>Remasking and loading another page clear obsolete validity and text references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedMaskAndReloadResetTargets()
    {
        using var scan = CreateScan();
        var page = CreatePage();
        scan.LoadPage(page, 0);
        scan.Mask(TextSource, TextTarget, Selected, CancellationToken.None);
        scan.Mask(IntegerSource, IntegerTarget, Selected, CancellationToken.None);
        scan.Mask(-1, CountTarget, Selected, CancellationToken.None);
        scan.Mask(TextSource, TextTarget, [0], CancellationToken.None);
        scan.Mask(IntegerSource, IntegerTarget, [0], CancellationToken.None);
        await Assert.That(scan.OrderKey(TextTarget, 1).Valid).IsFalse();
        await Assert.That(scan.Texts(TextTarget)[1]).IsNull();
        await Assert.That(scan.Integers(IntegerTarget).IsValid(WordBoundary)).IsFalse();
        scan.Mask(-1, CountTarget, [], CancellationToken.None);
        await Assert.That(scan.Integers(CountTarget).IsValid(1)).IsFalse();

        scan.LoadPage(page, 1);
        await Assert.That(scan.Count).IsEqualTo(RowCount - 1);
        await Assert.That(scan.OrderKey(TextTarget, 0).Valid).IsFalse();
        await Assert.That(scan.Texts(TextTarget)[0]).IsNull();
        await Assert.That(scan.Integers(CountTarget).IsValid(0)).IsFalse();
        scan.Mask(TextSource, TextTarget, [0], CancellationToken.None);
        await Assert.That(scan.OrderKey(TextTarget, 0).Valid).IsTrue();
        await Assert.That(scan.Texts(TextTarget)[0]).IsEqualTo(scan.Texts(TextSource)[0]);
    }

    /// <summary>Pre-cancellation rejects even an empty selection before changing an existing target.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledMaskLeavesExistingTarget()
    {
        using var scan = CreateScan();
        scan.LoadPage(CreatePage(), 0);
        scan.Mask(-1, CountTarget, [1], CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => scan.Mask(-1, CountTarget, Selected, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => scan.Mask(-1, CountTarget, [], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(scan.Integers(CountTarget).IsValid(1)).IsTrue();
        await Assert.That(scan.Integers(CountTarget).Value(1)).IsEqualTo(1L);
    }

    /// <summary>Checks an integer-backed mask without assuming values for null lanes.</summary>
    /// <param name="scan">Loaded scan.</param>
    /// <param name="source">Source slot.</param>
    /// <param name="target">Destination slot.</param>
    /// <param name="row">Physical row.</param>
    /// <param name="included">Whether the selection contains the row.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckIntegerAsync(SqlVectorizedScan scan, int source, int target, int row, bool included)
    {
        var input = scan.Integers(source);
        var output = scan.Integers(target);
        var valid = included && input.IsValid(row);
        await Assert.That(output.IsValid(row)).IsEqualTo(valid);
        if (!valid)
        {
            return;
        }

        await Assert.That(output.Value(row)).IsEqualTo(input.Value(row));
    }

    /// <summary>Creates four physical inputs and five synthetic outputs.</summary>
    /// <returns>Scan owning its pooled buffers.</returns>
    private static SqlVectorizedScan CreateScan() => new(
    [
        (IntegerSource, SqlVectorizedKind.Int32), (LongSource, SqlVectorizedKind.Int64), (DoubleSource, SqlVectorizedKind.Double), (TextSource, SqlVectorizedKind.Text),
        (-1, SqlVectorizedKind.Int32), (-1, SqlVectorizedKind.Int64), (-1, SqlVectorizedKind.Double), (-1, SqlVectorizedKind.Text),
        (-1, SqlVectorizedKind.Int64),
    ]);

    /// <summary>Creates a page with distinct null patterns and floating edge values.</summary>
    /// <returns>Rows in physical order.</returns>
    private static SqlRecord[] CreatePage()
    {
        var rows = new SqlRecord[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            object? integer = index % IntegerNullPeriod == 0 ? null : index;
            object? wide = index % LongNullPeriod == 0 ? null : LongBase + index;
            object? real = index % DoubleNullPeriod == 0 ? null : Real(index);
            object? text = index % TextNullPeriod == 0 ? null : $"row{index}";
            rows[index] = new(index, [integer, wide, real, text]);
        }

        return rows;
    }

    /// <summary>Supplies special floating point values for selected physical positions.</summary>
    /// <param name="index">Row index.</param>
    /// <returns>Test value.</returns>
    private static double Real(int index) => index switch
    {
        WordBoundary => -0D,
        NaNRow => double.NaN,
        _ => index + Fraction,
    };
}
