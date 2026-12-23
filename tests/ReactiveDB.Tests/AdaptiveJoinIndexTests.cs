// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks adaptive join buckets independently of SQL execution.</summary>
public sealed class AdaptiveJoinIndexTests
{
    /// <summary>Second zero-based row position and numeric sample.</summary>
    private const int SecondRow = 2;

    /// <summary>Third zero-based row position and numeric sample.</summary>
    private const int ThirdRow = 3;

    /// <summary>Fourth zero-based row position and numeric sample.</summary>
    private const int FourthRow = 4;

    /// <summary>Fifth zero-based row position and numeric sample.</summary>
    private const int FifthRow = 5;

    /// <summary>Sixth zero-based row position.</summary>
    private const int SixthRow = 6;

    /// <summary>Initial mixed-build numeric key.</summary>
    private const int BuildKey = 7;

    /// <summary>Initial cancelled-promotion key.</summary>
    private const int CancelledKey = 8;

    /// <summary>Other mixed-build numeric key.</summary>
    private const int OtherKey = 9;

    /// <summary>Numeric key absent from the index.</summary>
    private const int MissingKey = 99;

    /// <summary>Text key used alongside numeric values.</summary>
    private const string TextKey = "alpha";

    /// <summary>Empty indexes have no bucket or matching row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyIndex_HasNoMatchesOrHeads()
    {
        var index = new AdaptiveJoinIndex(new NumericComparer());
        await Assert.That(index.First(1, CancellationToken.None)).IsEqualTo(-1);
        await Assert.That(index.First(1L, CancellationToken.None)).IsEqualTo(-1);
        await Assert.That(index.First("missing", CancellationToken.None)).IsEqualTo(-1);
        await Assert.That(string.Join(",", index.Heads(CancellationToken.None))).IsEqualTo(string.Empty);
    }

    /// <summary>Homogeneous integer buckets preserve insertion and duplicate order.</summary>
    /// <param name="useLong">Whether to build long keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TypedKeys_PreserveHeadsAndDuplicateChains(bool useLong)
    {
        var index = new AdaptiveJoinIndex(new NumericComparer());
        object Key(int value) => useLong ? (object)(long)value : value;
        foreach (var value in new[] { ThirdRow, 1, ThirdRow, SecondRow, 1, ThirdRow })
        {
            index.Add(Key(value), CancellationToken.None);
        }

        await Assert.That(string.Join(",", index.Heads(CancellationToken.None))).IsEqualTo("0,1,3");
        await Assert.That(index.First(Key(ThirdRow), CancellationToken.None)).IsEqualTo(0);
        await Assert.That(index.Next(0)).IsEqualTo(SecondRow);
        await Assert.That(index.Next(SecondRow)).IsEqualTo(FifthRow);
        await Assert.That(index.Next(FifthRow)).IsEqualTo(-1);
        await Assert.That(index.First(Key(1), CancellationToken.None)).IsEqualTo(1);
        await Assert.That(index.Next(1)).IsEqualTo(FourthRow);
        await Assert.That(index.Next(FourthRow)).IsEqualTo(-1);
        await Assert.That(index.First(Key(SecondRow), CancellationToken.None)).IsEqualTo(ThirdRow);
        await Assert.That(index.Next(ThirdRow)).IsEqualTo(-1);
        await Assert.That(index.First(Key(MissingKey), CancellationToken.None)).IsEqualTo(-1);
    }

    /// <summary>Mixed build keys promote integer storage and merge equal numeric keys.</summary>
    /// <param name="useLong">Whether the initial keys are longs.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MixedBuild_PreservesRowsAndComparerEquality(bool useLong)
    {
        var index = new AdaptiveJoinIndex(new NumericComparer());
        var first = useLong ? (object)(long)BuildKey : BuildKey;
        var other = useLong ? (object)(long)OtherKey : OtherKey;
        index.Add(first, CancellationToken.None);
        index.Add(other, CancellationToken.None);
        index.Add(first, CancellationToken.None);
        index.Add((decimal)BuildKey, CancellationToken.None);
        index.Add(TextKey, CancellationToken.None);
        index.Add((double)OtherKey, CancellationToken.None);
        index.Add(TextKey, CancellationToken.None);
        await Assert.That(string.Join(",", index.Heads(CancellationToken.None))).IsEqualTo("0,1,4");
        await Assert.That(index.First((double)BuildKey, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(index.Next(0)).IsEqualTo(SecondRow);
        await Assert.That(index.Next(SecondRow)).IsEqualTo(ThirdRow);
        await Assert.That(index.Next(ThirdRow)).IsEqualTo(-1);
        await Assert.That(index.First((decimal)OtherKey, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(index.Next(1)).IsEqualTo(FifthRow);
        await Assert.That(index.Next(FifthRow)).IsEqualTo(-1);
        await Assert.That(index.First(TextKey, CancellationToken.None)).IsEqualTo(FourthRow);
        await Assert.That(index.Next(FourthRow)).IsEqualTo(SixthRow);
        await Assert.That(index.Next(SixthRow)).IsEqualTo(-1);
        await Assert.That(index.First("absent", CancellationToken.None)).IsEqualTo(-1);
    }

    /// <summary>Probes with another numeric type promote populated typed storage.</summary>
    /// <param name="useLong">Whether to build long keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MixedProbe_PromotesWithoutLosingBuckets(bool useLong)
    {
        var index = new AdaptiveJoinIndex(new NumericComparer());
        var key = useLong ? (object)(long)FourthRow : FourthRow;
        index.Add(key, CancellationToken.None);
        index.Add(key, CancellationToken.None);
        await Assert.That(index.First((decimal)FourthRow, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(index.Next(0)).IsEqualTo(1);
        await Assert.That(index.Next(1)).IsEqualTo(-1);
        index.Add((double)FourthRow, CancellationToken.None);
        await Assert.That(index.Next(1)).IsEqualTo(SecondRow);
        await Assert.That(index.Next(SecondRow)).IsEqualTo(-1);
        await Assert.That(index.First((decimal)FifthRow, CancellationToken.None)).IsEqualTo(-1);
        await Assert.That(string.Join(",", index.Heads(CancellationToken.None))).IsEqualTo("0");
    }

    /// <summary>Object storage uses the supplied comparer from its first key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObjectFirst_UsesComparerForNumericAndTextKeys()
    {
        var index = new AdaptiveJoinIndex(new NumericComparer());
        foreach (var key in new object[] { (decimal)SecondRow, "text", SecondRow, (long)SecondRow, "text", (double)ThirdRow })
        {
            index.Add(key, CancellationToken.None);
        }

        await Assert.That(string.Join(",", index.Heads(CancellationToken.None))).IsEqualTo("0,1,5");
        await Assert.That(index.First((double)SecondRow, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(index.Next(0)).IsEqualTo(SecondRow);
        await Assert.That(index.Next(SecondRow)).IsEqualTo(ThirdRow);
        await Assert.That(index.Next(ThirdRow)).IsEqualTo(-1);
        await Assert.That(index.Next(1)).IsEqualTo(FourthRow);
        await Assert.That(index.First(ThirdRow, CancellationToken.None)).IsEqualTo(FifthRow);
    }

    /// <summary>Pre-cancelled promotion leaves populated typed storage available.</summary>
    /// <param name="useLong">Whether to build long keys.</param>
    /// <param name="promoteOnAdd">Whether to promote while adding rather than probing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Promotion_PreCancelled_PreservesExistingRows(bool useLong, bool promoteOnAdd)
    {
        var index = new AdaptiveJoinIndex(new NumericComparer());
        var key = useLong ? (object)(long)CancelledKey : CancelledKey;
        index.Add(key, CancellationToken.None);
        index.Add(key, CancellationToken.None);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        if (promoteOnAdd)
        {
            await Assert.That(() => index.Add((decimal)CancelledKey, source.Token)).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(() => index.First((decimal)CancelledKey, source.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That(index.First(key, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(index.Next(0)).IsEqualTo(1);
        await Assert.That(index.Next(1)).IsEqualTo(-1);
        await Assert.That(index.First((decimal)CancelledKey, CancellationToken.None)).IsEqualTo(0);
        index.Add((decimal)CancelledKey, CancellationToken.None);
        await Assert.That(index.Next(1)).IsEqualTo(SecondRow);
        await Assert.That(index.Next(SecondRow)).IsEqualTo(-1);
        await Assert.That(string.Join(",", index.Heads(CancellationToken.None))).IsEqualTo("0");
    }

    /// <summary>Numeric values compare through decimal conversion; other keys use ordinary equality.</summary>
    private sealed class NumericComparer : IEqualityComparer<object>
    {
        /// <inheritdoc/>
        public new bool Equals(object? x, object? y) => IsNumeric(x) && IsNumeric(y)
            ? Convert.ToDecimal(x, System.Globalization.CultureInfo.InvariantCulture) == Convert.ToDecimal(y, System.Globalization.CultureInfo.InvariantCulture)
            : object.Equals(x, y);

        /// <inheritdoc/>
        public int GetHashCode(object obj) => IsNumeric(obj)
            ? Convert.ToDecimal(obj, System.Globalization.CultureInfo.InvariantCulture).GetHashCode()
            : obj.GetHashCode();

        /// <summary>Identifies numeric types exercised by these tests.</summary>
        /// <param name="value">Candidate key.</param>
        /// <returns>Whether decimal comparison applies.</returns>
        private static bool IsNumeric(object? value) => value is int or long or decimal or double;
    }
}
