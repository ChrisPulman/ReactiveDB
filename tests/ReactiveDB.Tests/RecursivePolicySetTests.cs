// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks set operations consuming collated recursive results.</summary>
public sealed class RecursivePolicySetTests
{
    /// <summary>Finite recursive rows with a case-insensitive label.</summary>
    private const string RecursiveRows = "WITH RECURSIVE t(label, n) AS ("
        + "SELECT v COLLATE nocase, n FROM (VALUES ('A', 1), ('a', 1), ('B', 2)) s(v, n) "
        + "UNION ALL SELECT label, n + 1 FROM t WHERE n < 2) ";

    /// <summary>Output label column.</summary>
    private const string Label = "label";

    /// <summary>Preserves the recursive column policy and bag multiplicity.</summary>
    /// <param name="operation">Set operator.</param>
    /// <param name="firstCount">Expected number of rows with n equal to one.</param>
    /// <param name="secondCount">Expected number of rows with n equal to two.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("INTERSECT ALL", 1, 0)]
    [Arguments("EXCEPT ALL", 1, 3)]
    public async Task BagOperations(string operation, int firstCount, int secondCount, CancellationToken cancellationToken)
    {
        var sql = RecursiveRows + $"SELECT label, n FROM t {operation} SELECT 'a' AS other, 1 AS value";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(firstCount + secondCount);
        const int two = 2;
        var first = 0;
        var secondA = 0;
        var secondB = 0;
        foreach (var row in rows)
        {
            if (Equals(row["n"], 1) && string.Equals((string?)row[Label], "a", StringComparison.OrdinalIgnoreCase))
            {
                first++;
            }
            else if (Equals(row["n"], two) && string.Equals((string?)row[Label], "a", StringComparison.OrdinalIgnoreCase))
            {
                secondA++;
            }
            else if (Equals(row["n"], two) && string.Equals((string?)row[Label], "b", StringComparison.OrdinalIgnoreCase))
            {
                secondB++;
            }
        }

        await Assert.That(first).IsEqualTo(firstCount);
        await Assert.That(secondA).IsEqualTo(secondCount > 0 ? two : 0);
        await Assert.That(secondB).IsEqualTo(secondCount > 0 ? 1 : 0);
    }

    /// <summary>Aligns a recursive column policy by name when the right side reverses labels.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task UnionByName(CancellationToken cancellationToken)
    {
        const string sql = $"{RecursiveRows}SELECT label, n FROM t UNION BY NAME SELECT 2 AS n, 'b' AS label";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        const int expected = 3;
        await Assert.That(rows.Length).IsEqualTo(expected);
        const int two = 2;
        var first = 0;
        var secondA = 0;
        var secondB = 0;
        foreach (var row in rows)
        {
            if (Equals(row["n"], 1) && string.Equals((string?)row[Label], "a", StringComparison.OrdinalIgnoreCase))
            {
                first++;
            }
            else if (Equals(row["n"], two) && string.Equals((string?)row[Label], "a", StringComparison.OrdinalIgnoreCase))
            {
                secondA++;
            }
            else if (Equals(row["n"], two) && string.Equals((string?)row[Label], "b", StringComparison.OrdinalIgnoreCase))
            {
                secondB++;
            }
        }

        await Assert.That(first).IsEqualTo(1);
        await Assert.That(secondA).IsEqualTo(1);
        await Assert.That(secondB).IsEqualTo(1);
    }
}
