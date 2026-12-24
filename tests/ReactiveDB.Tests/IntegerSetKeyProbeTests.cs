// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks membership using projected integer batch keys.</summary>
public sealed class IntegerSetKeyProbeTests
{
    /// <summary>First column or row index.</summary>
    private const int First = 0;

    /// <summary>Second column or row index.</summary>
    private const int Second = 1;

    /// <summary>Third column or row index.</summary>
    private const int Third = 2;

    /// <summary>Fourth row index.</summary>
    private const int Fourth = 3;

    /// <summary>Index before the first column.</summary>
    private const int NegativeColumn = -1;

    /// <summary>Index immediately beyond a two-column batch.</summary>
    private const int PastPair = 2;

    /// <summary>First key component.</summary>
    private const int Alpha = 17;

    /// <summary>Second key component.</summary>
    private const int Beta = 29;

    /// <summary>Third key component.</summary>
    private const int Gamma = 41;

    /// <summary>Value differing from each key component.</summary>
    private const int Other = 53;

    /// <summary>Single projected keys ignore payload for indexing and duplicate detection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectedSingleKeyIndexesAndAccepts()
    {
        var right = new IntegerSetBatch(IntegerSetData.Batch(Alpha), IntegerSetData.Batch(Beta));
        var left = new IntegerSetBatch(IntegerSetData.Batch(Other, Other, Alpha), IntegerSetData.Batch(Beta, Beta, Gamma));
        var probe = new IntegerSetProbe(IntegerSetOperation.Intersect, [Second]);
        probe.Bind(right);
        probe.Bind(left);
        probe.AddRight(right, First);

        await Assert.That(probe.Accept(left, First)).IsTrue();
        await Assert.That(probe.Accept(left, Second)).IsFalse();
        await Assert.That(probe.Accept(left, Third)).IsFalse();

        var union = new IntegerSetProbe(IntegerSetOperation.Union, [Second]);
        union.Bind(left);
        await Assert.That(union.Accept(left, First)).IsTrue();
        await Assert.That(union.Accept(left, Second)).IsFalse();
        await Assert.That(union.Accept(left, Third)).IsTrue();
    }

    /// <summary>An omitted key list uses the only column for right-side indexing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SingleColumnWithoutProjectionIndexesRight()
    {
        var right = new IntegerSetBatch(IntegerSetData.Batch(Alpha));
        var left = new IntegerSetBatch(IntegerSetData.Batch(Alpha, Beta));
        var probe = new IntegerSetProbe(IntegerSetOperation.IntersectAll);
        probe.Bind(right);
        probe.Bind(left);
        probe.AddRight(right, First);

        await Assert.That(probe.Accept(left, First)).IsTrue();
        await Assert.That(probe.Accept(left, First)).IsFalse();
        await Assert.That(probe.Accept(left, Second)).IsFalse();
    }

    /// <summary>A reordered pair uses both selected columns and ignores the remaining payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReorderedPairIndexesBothSelectedColumns()
    {
        var right = new IntegerSetBatch(IntegerSetData.Batch(Alpha), IntegerSetData.Batch(Beta), IntegerSetData.Batch(Gamma));
        var left = new IntegerSetBatch(
            IntegerSetData.Batch(Alpha, Other, Alpha),
            IntegerSetData.Batch(Other, Beta, Beta),
            IntegerSetData.Batch(Gamma, Gamma, Other));
        var probe = new IntegerSetProbe(IntegerSetOperation.Intersect, [Third, First]);
        probe.Bind(right);
        probe.Bind(left);
        probe.AddRight(right, First);

        await Assert.That(probe.Accept(left, First)).IsTrue();
        await Assert.That(probe.Accept(left, Second)).IsFalse();
        await Assert.That(probe.Accept(left, Third)).IsFalse();
    }

    /// <summary>A reordered three-column key retains all selected components independently of payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReorderedThreeColumnKeyIndexesAllComponents()
    {
        var right = new IntegerSetBatch(IntegerSetData.Batch(Alpha), IntegerSetData.Batch(Beta), IntegerSetData.Batch(Gamma), IntegerSetData.Batch(Alpha));
        var left = new IntegerSetBatch(
            IntegerSetData.Batch(Alpha, Other, Alpha, Alpha),
            IntegerSetData.Batch(Beta, Beta, Other, Beta),
            IntegerSetData.Batch(Gamma, Gamma, Gamma, Other),
            IntegerSetData.Batch(Other, Alpha, Alpha, Alpha));
        var probe = new IntegerSetProbe(IntegerSetOperation.Intersect, [Third, First, Second]);
        probe.Bind(right);
        probe.Bind(left);
        probe.AddRight(right, First);

        await Assert.That(probe.Accept(left, First)).IsTrue();
        await Assert.That(probe.Accept(left, Second)).IsFalse();
        await Assert.That(probe.Accept(left, Third)).IsFalse();
        await Assert.That(probe.Accept(left, Fourth)).IsFalse();
    }

    /// <summary>Binding rejects indexes outside the input width, including for union-all.</summary>
    /// <param name="operation">Membership operation.</param>
    /// <param name="column">Invalid projected column index.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.Intersect, NegativeColumn)]
    [Arguments(IntegerSetOperation.Intersect, PastPair)]
    [Arguments(IntegerSetOperation.UnionAll, NegativeColumn)]
    [Arguments(IntegerSetOperation.UnionAll, PastPair)]
    public async Task BindRejectsInvalidProjectedIndexes(IntegerSetOperation operation, int column)
    {
        var batch = new IntegerSetBatch(IntegerSetData.Batch(Alpha), IntegerSetData.Batch(Beta));
        var probe = new IntegerSetProbe(operation, [column]);

        await Assert.That(() => probe.Bind(batch)).Throws<ArgumentOutOfRangeException>();
    }
}
