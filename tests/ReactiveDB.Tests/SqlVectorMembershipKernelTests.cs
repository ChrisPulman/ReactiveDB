// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed vector membership selection and SQL null behavior.</summary>
public sealed class SqlVectorMembershipKernelTests
{
    /// <summary>Input value whose adjacent binary value can round differently across runtimes.</summary>
    private const double Fraction = 0.1D;

    /// <summary>Text literal used for ordinal matching.</summary>
    private const string Lowercase = "a";

    /// <summary>Expected selected physical rows for matching integers and text.</summary>
    private const string Selected = "4,0";

    /// <summary>No selected rows.</summary>
    private const string Empty = "";

    /// <summary>Second integer and physical slot.</summary>
    private const int Second = 2;

    /// <summary>Third integer and physical row.</summary>
    private const int Third = 3;

    /// <summary>Fourth physical row.</summary>
    private const int Fourth = 4;

    /// <summary>Physical rows in deliberately reordered candidate order.</summary>
    private static readonly int[] Candidates = [Fourth, 1, Second, 0];

    /// <summary>Matching candidates preserve physical positions and input order.</summary>
    /// <param name="inputKind">Column kind.</param>
    /// <param name="negated">Whether membership is negated.</param>
    /// <param name="includeNull">Whether the literal set includes null.</param>
    /// <param name="expected">Expected physical row indices.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)SqlVectorizedKind.Int32, false, false, Selected)]
    [Arguments((int)SqlVectorizedKind.Int32, true, false, "2")]
    [Arguments((int)SqlVectorizedKind.Int32, false, true, Selected)]
    [Arguments((int)SqlVectorizedKind.Int32, true, true, Empty)]
    [Arguments((int)SqlVectorizedKind.Text, false, false, Selected)]
    [Arguments((int)SqlVectorizedKind.Text, true, false, "2")]
    [Arguments((int)SqlVectorizedKind.Text, false, true, Selected)]
    [Arguments((int)SqlVectorizedKind.Text, true, true, Empty)]
    [Arguments((int)SqlVectorizedKind.Double, false, false, "2,0")]
    [Arguments((int)SqlVectorizedKind.Double, true, false, "4")]
    [Arguments((int)SqlVectorizedKind.Double, false, true, "2,0")]
    [Arguments((int)SqlVectorizedKind.Double, true, true, Empty)]
    public async Task CandidatesAndNulls(int inputKind, bool negated, bool includeNull, string expected)
    {
        using var scan = CreateScan();
        var kind = (SqlVectorizedKind)inputKind;
        var predicate = CreatePredicate(kind, negated);
        if (includeNull)
        {
            predicate.AddNull();
        }

        // Decimal conversion of adjacent doubles differs between target runtimes.
        if (kind == SqlVectorizedKind.Double && SqlComparison.Compare(double.BitIncrement(Fraction), Fraction) != 0)
        {
            expected = (negated, includeNull) switch
            {
                (true, true) => Empty,
                (true, false) => "4,2",
                _ => "0",
            };
        }

        var destination = new int[Candidates.Length];
        var count = predicate.Filter(scan, Slot(kind), Candidates, destination, CancellationToken.None);
        await Assert.That(string.Join(",", destination.AsSpan(0, count).ToArray())).IsEqualTo(expected);
    }

    /// <summary>Full batches include NaNs, omit nulls and apply ordinal text comparison.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullBatchMatchesAndNegates()
    {
        using var scan = CreateScan();
        var destination = new int[scan.Count];
        var integer = CreatePredicate(SqlVectorizedKind.Int32, false);
        var count = integer.Filter(scan, 0, null, destination, CancellationToken.None);
        await Assert.That(string.Join(",", destination.AsSpan(0, count).ToArray())).IsEqualTo("0,4");
        var text = CreatePredicate(SqlVectorizedKind.Text, true);
        count = text.Filter(scan, Slot(SqlVectorizedKind.Text), null, destination, CancellationToken.None);
        await Assert.That(string.Join(",", destination.AsSpan(0, count).ToArray())).IsEqualTo("2,3");
        var real = new SqlVectorMembership(false);
        real.AddDouble(double.NaN);
        count = real.Filter(scan, 1, null, destination, CancellationToken.None);
        await Assert.That(string.Join(",", destination.AsSpan(0, count).ToArray())).IsEqualTo("3");
    }

    /// <summary>All-null literals do not probe an absent type domain and cancel before returning.</summary>
    /// <param name="inputKind">Input column type.</param>
    /// <param name="negated">Whether membership is negated.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)SqlVectorizedKind.Int32, false)]
    [Arguments((int)SqlVectorizedKind.Int32, true)]
    [Arguments((int)SqlVectorizedKind.Double, false)]
    [Arguments((int)SqlVectorizedKind.Double, true)]
    [Arguments((int)SqlVectorizedKind.Text, false)]
    [Arguments((int)SqlVectorizedKind.Text, true)]
    public async Task AllNullAndCancellation(int inputKind, bool negated)
    {
        using var scan = CreateScan();
        var kind = (SqlVectorizedKind)inputKind;
        var predicate = new SqlVectorMembership(negated);
        predicate.AddNull();
        var destination = new int[scan.Count];
        await Assert.That(predicate.Filter(scan, Slot(kind), Candidates, destination, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(() => predicate.Filter(scan, Slot(kind), Candidates, destination, new(true))).Throws<OperationCanceledException>();
        var nonempty = CreatePredicate(kind, negated);
        await Assert.That(() => nonempty.Filter(scan, Slot(kind), Candidates, destination, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Creates matching literal sets for each column type.</summary>
    /// <param name="kind">Input type.</param>
    /// <param name="negated">Negated membership.</param>
    /// <returns>Configured predicate.</returns>
    private static SqlVectorMembership CreatePredicate(SqlVectorizedKind kind, bool negated)
    {
        var predicate = new SqlVectorMembership(negated);
        switch (kind)
        {
            case SqlVectorizedKind.Int32:
            {
                predicate.Add(1L);
                break;
            }

            case SqlVectorizedKind.Double:
            {
                predicate.AddDouble(Fraction);
                break;
            }

            default:
            {
                predicate.Add(Lowercase);
                break;
            }
        }

        return predicate;
    }

    /// <summary>Maps the requested type to its physical slot.</summary>
    /// <param name="kind">Input type.</param>
    /// <returns>Slot index.</returns>
    private static int Slot(SqlVectorizedKind kind) => kind switch
    {
        SqlVectorizedKind.Int32 => 0,
        SqlVectorizedKind.Double => 1,
        _ => Second,
    };

    /// <summary>Loads mixed nullable values into a typed batch.</summary>
    /// <returns>Caller-owned scan.</returns>
    private static SqlVectorizedScan CreateScan()
    {
        var scan = new SqlVectorizedScan([(0, SqlVectorizedKind.Int32), (1, SqlVectorizedKind.Double), (Second, SqlVectorizedKind.Text)]);
        SqlRecord[] records =
        [
            new(0, [1, Fraction, Lowercase]),
            new(1, [null, null, null]),
            new(Second, [Second, double.BitIncrement(Fraction), "A"]),
            new(Third, [Third, double.NaN, "b"]),
            new(Fourth, [1, -0.0D, Lowercase]),
        ];
        scan.LoadPage(records, 0);
        return scan;
    }
}
