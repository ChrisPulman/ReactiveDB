// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed text selection masks and cancellation directly.</summary>
public sealed class VectorTextSelectionTests
{
    /// <summary>Leaves unrelated functions with similar names to the scalar binder.</summary>
    /// <param name="name">Unrecognized function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("OCTET_LENGTH")]
    [Arguments("LOWER")]
    public async Task UnsupportedMeasurement(string name) =>
        await Assert.That(SqlTextMeasure.Resolve(name)).IsNull();

    /// <summary>Preserves noncontiguous candidate order and rejects either null operand.</summary>
    /// <param name="negated">Whether to invert non-null matches.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ColumnSelection(bool negated)
    {
        using var scan = CreateScan();
        var selection = new SqlTextSelection(0, 1, string.Empty, static (left, right) => left.Contains(right, StringComparison.Ordinal), negated);
        const int capacity = 4;
        const int last = 3;
        int[] candidates = [last, 1, 0, 2];
        var output = new int[capacity];
        var count = selection.Filter(scan, candidates, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo(1);
        await Assert.That(output[0]).IsEqualTo(negated ? last : 0);
    }

    /// <summary>Uses a literal operand and rejects a canceled empty selection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralAndCancellation()
    {
        using var scan = CreateScan();
        var selection = new SqlTextSelection(0, -1, "a", static (left, right) => left.StartsWith(right, StringComparison.Ordinal), false);
        var output = new int[scan.Count];
        var count = selection.Filter(scan, null, output, CancellationToken.None);
        const int matches = 2;
        await Assert.That(count).IsEqualTo(matches);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(() => selection.Filter(scan, ReadOnlyMemory<int>.Empty, output, canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Observes cancellation raised during an earlier selection chunk.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationBetweenChunks()
    {
        const int candidatesCount = 257;
        using var scan = CreateScan();
        using var canceled = new CancellationTokenSource();
        var selection = new SqlTextSelection(
            0,
            -1,
            string.Empty,
            (_, _) =>
            {
                canceled.Cancel();
                return true;
            },
            false);
        var candidates = new int[candidatesCount];
        var output = new int[candidatesCount];
        await Assert.That(() => selection.Filter(scan, candidates, output, canceled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Builds a batch with matching, null and mismatching operands.</summary>
    /// <returns>A caller-owned typed scan.</returns>
    private static SqlVectorizedScan CreateScan()
    {
        var scan = new SqlVectorizedScan([(0, SqlVectorizedKind.Text), (1, SqlVectorizedKind.Text)]);
        const int secondNull = 2;
        const int mismatch = 3;
        SqlRecord[] rows = [new(0, ["abc", "a"]), new(1, [null, "a"]), new(secondNull, ["abc", null]), new(mismatch, ["xyz", "a"])];
        scan.LoadPage(rows, 0);
        return scan;
    }
}
