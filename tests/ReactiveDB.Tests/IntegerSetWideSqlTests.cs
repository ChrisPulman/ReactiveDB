// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks stable SQL set dispatch for multiple integer columns.</summary>
public sealed class IntegerSetWideSqlTests
{
    /// <summary>The first projected column.</summary>
    private const string FirstName = "first";

    /// <summary>The second projected column.</summary>
    private const string SecondName = "second";

    /// <summary>The third projected column.</summary>
    private const string ThirdName = "third";

    /// <summary>A shared integer value.</summary>
    private const int SharedValue = 2;

    /// <summary>A distinguishing left value.</summary>
    private const int LeftValue = 3;

    /// <summary>A distinguishing right value.</summary>
    private const int RightValue = 4;

    /// <summary>Preserves tuple equality, multiplicity, ordering, and original row identity on repeated enumeration.</summary>
    /// <param name="operation">The requested set operation.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The operation is unsupported.</exception>
    [Test]
    [Arguments(IntegerSetOperation.Union)]
    [Arguments(IntegerSetOperation.UnionAll)]
    [Arguments(IntegerSetOperation.Intersect)]
    [Arguments(IntegerSetOperation.IntersectAll)]
    [Arguments(IntegerSetOperation.Except)]
    [Arguments(IntegerSetOperation.ExceptAll)]
    public async Task PreservesStableWideRows(IntegerSetOperation operation)
    {
        var shared = CreateRow(SharedValue, null, RightValue);
        var reversed = CreateRow(null, SharedValue, RightValue);
        var differentNull = CreateRow(SharedValue, LeftValue, null);
        var leftOnly = CreateRow(LeftValue, SharedValue, RightValue);
        var sharedAgain = CreateRow(SharedValue, null, RightValue);
        var sharedLast = CreateRow(SharedValue, null, RightValue);
        var rightShared = CreateRow(SharedValue, null, RightValue);
        var rightOnly = CreateRow(RightValue, SharedValue, RightValue);
        var rightReversed = CreateRow(null, SharedValue, RightValue);
        var rightSharedAgain = CreateRow(SharedValue, null, RightValue);
        Row[] left = [shared, reversed, differentNull, sharedAgain, leftOnly, sharedLast];
        Row[] right = [rightShared, rightOnly, rightReversed, rightSharedAgain];
        Row[] expected = operation switch
        {
            IntegerSetOperation.Union => [shared, reversed, differentNull, leftOnly, rightOnly],
            IntegerSetOperation.UnionAll => [.. left, .. right],
            IntegerSetOperation.Intersect => [shared, reversed],
            IntegerSetOperation.IntersectAll => [shared, reversed, sharedAgain],
            IntegerSetOperation.Except => [differentNull, leftOnly],
            IntegerSetOperation.ExceptAll => [differentNull, leftOnly, sharedLast],
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };
        var query = SqlIntegerSet.Execute(
            left.ToAsyncEnumerable(),
            right.ToAsyncEnumerable(),
            [FirstName, SecondName, ThirdName],
            operation,
            EqualityComparer<Row>.Default,
            CancellationToken.None);

        await VerifyRows(query, expected);
        await VerifyRows(query, expected);
    }

    /// <summary>Creates an independently allocated projected row.</summary>
    /// <param name="first">The first column value.</param>
    /// <param name="second">The second column value.</param>
    /// <param name="third">The third column value.</param>
    /// <returns>The projected row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> CreateRow(int? first, int? second, int? third) =>
        new Dictionary<string, object?> { [FirstName] = first, [SecondName] = second, [ThirdName] = third };

    /// <summary>Checks ordered output using the original row references.</summary>
    /// <param name="query">The repeatable set query.</param>
    /// <param name="expected">The expected ordered row references.</param>
    /// <returns>The verification task.</returns>
    private static async Task VerifyRows(IAsyncEnumerable<Row> query, Row[] expected)
    {
        var actual = new List<Row>();
        await foreach (var row in query)
        {
            actual.Add(row);
        }

        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(ReferenceEquals(actual[index], expected[index])).IsTrue();
        }
    }
}
