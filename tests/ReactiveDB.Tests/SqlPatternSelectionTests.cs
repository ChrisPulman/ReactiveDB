// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions.Enums;

namespace ReactiveDB.Tests;

/// <summary>Checks pattern selection over typed string lanes.</summary>
public sealed class SqlPatternSelectionTests
{
    /// <summary>Sample matching string.</summary>
    private const string Alpha = "alpha";

    /// <summary>Preserves the order and duplicates of explicitly selected candidates.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SelectedCandidatesRetainInputOrder()
    {
        string?[] values = [Alpha, null, "alpine", "beta", "also"];
        int[] candidates = [4, 1, 2, 3, 0, 2];
        var destination = new int[candidates.Length];
        var selection = new SqlPatternSelection("al%", string.Empty, false, false, null, false);

        var count = selection.Filter(values, new ReadOnlyMemory<int>(candidates), destination, CancellationToken.None);

        int[] expected = [4, 2, 0, 2];
        await Assert.That(count).IsEqualTo(expected.Length);
        await Assert.That(destination[..count]).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Scans all lanes in source order when no candidate selection is supplied.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NullSelectionScansSourceAndSkipsNulls()
    {
        string?[] values = [null, Alpha, "beta", "alpine", null];
        var destination = new int[values.Length];
        var selection = new SqlPatternSelection("al%", string.Empty, false, false, null, false);

        var count = selection.Filter(values, null, destination, CancellationToken.None);

        int[] expected = [1, 3];
        await Assert.That(count).IsEqualTo(expected.Length);
        await Assert.That(destination[..count]).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Null lanes remain excluded when the predicate is negated.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NegationDoesNotSelectNulls()
    {
        string?[] values = [null, Alpha, "beta", string.Empty];
        int[] candidates = [3, 0, 1, 2];
        var destination = new int[candidates.Length];
        var selection = new SqlPatternSelection("al%", string.Empty, false, false, null, true);

        var count = selection.Filter(values, new ReadOnlyMemory<int>(candidates), destination, CancellationToken.None);

        int[] expected = [3, 2];
        await Assert.That(count).IsEqualTo(expected.Length);
        await Assert.That(destination[..count]).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Distinguishes an empty selection from a full scan and handles empty sources.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EmptyInputsDoNotWriteDestination()
    {
        var selection = new SqlPatternSelection("%", string.Empty, false, false, null, false);
        int[] destination = [-1];

        var emptySelectionCount = selection.Filter(["match"], ReadOnlyMemory<int>.Empty, destination, CancellationToken.None);
        var emptySourceCount = selection.Filter([], null, destination, CancellationToken.None);

        await Assert.That(emptySelectionCount).IsEqualTo(0);
        await Assert.That(emptySourceCount).IsEqualTo(0);
        await Assert.That(destination[0]).IsEqualTo(-1);
    }

    /// <summary>Regression tests for Unicode decoding and input length checks.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidInputs()
    {
        const int tooLong = 4097;
        var percent = new SqlPatternSelection("%", string.Empty, false, false, null, false);
        string?[] malformed = [new string('\uD800', 1)];
        var destination = new int[1];
        await Assert.That(() => percent.Filter(malformed, null, destination, CancellationToken.None)).Throws<ArgumentException>();
        var expression = new SqlNamePattern("(a)", true, false);
        await Assert.That(() => expression.MatchesWhole(new('a', tooLong))).Throws<FormatException>();
    }

    /// <summary>Observes cancellation before scanning, including for an empty selection.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CanceledTokenStopsBeforeWriting()
    {
        var selection = new SqlPatternSelection("%", string.Empty, false, false, null, false);
        string?[] values = ["match"];
        int[] destination = [-1];
        var token = new CancellationToken(true);

        await Assert.That(() => selection.Filter(values, null, destination, token)).Throws<OperationCanceledException>();
        await Assert.That(() => selection.Filter(values, ReadOnlyMemory<int>.Empty, destination, token)).Throws<OperationCanceledException>();
        await Assert.That(destination[0]).IsEqualTo(-1);
    }
}
