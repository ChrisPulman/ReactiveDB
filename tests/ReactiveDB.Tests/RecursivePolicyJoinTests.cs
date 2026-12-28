// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation policies on recursive rows used as derived join inputs.</summary>
public sealed class RecursivePolicyJoinTests
{
    /// <summary>Matches both recursive generations using the policy of the derived input.</summary>
    /// <param name="join">Join syntax and predicate.</param>
    /// <param name="policy">Seed collation.</param>
    /// <param name="expected">Expected match count.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("JOIN {0} USING (k)", "nocase.noaccent", 2)]
    [Arguments("NATURAL JOIN {0}", "nocase.noaccent", 2)]
    [Arguments("JOIN {0} ON l.k = r.k", "nocase.noaccent", 2)]
    [Arguments("JOIN {0} USING (k)", "binary", 0)]
    [Arguments("NATURAL JOIN {0}", "binary", 0)]
    [Arguments("JOIN {0} ON l.k = r.k", "binary", 0)]
    public async Task DerivedRecursiveInputMatches(string join, string policy, int expected, CancellationToken cancellationToken)
    {
        const string right = "(SELECT k FROM (VALUES ('e'), ('x'), (NULL)) source(k)) r";
        var sql = $"WITH RECURSIVE t(k, n) AS (SELECT 'É' COLLATE {policy}, 0 UNION ALL SELECT k, n + 1 FROM t WHERE n < 1) "
            + $"SELECT l.k AS left_key, r.k AS right_key FROM (SELECT k FROM t) l {string.Format(join, right)}";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(expected);
        foreach (var row in rows)
        {
            await Assert.That(row["left_key"]).IsEqualTo("É");
            await Assert.That(row["right_key"]).IsEqualTo("e");
        }
    }

    /// <summary>Rejects incompatible policies on the recursive and other join inputs.</summary>
    /// <param name="join">Join syntax and predicate.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("JOIN {0} USING (k)")]
    [Arguments("NATURAL JOIN {0}")]
    [Arguments("JOIN {0} ON l.k = r.k")]
    public async Task ConflictingDerivedInputPolicies(string join, CancellationToken cancellationToken)
    {
        const string prefix = "WITH RECURSIVE t(k, n) AS (SELECT 'É' COLLATE nocase, 0 UNION ALL SELECT k, n + 1 FROM t WHERE n < 1) ";
        var sql = $"{prefix}SELECT l.k FROM (SELECT k FROM t) l {string.Format(join, "(SELECT 'e' COLLATE noaccent AS k) r")}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken))
            .Throws<FormatException>().WithMessage("Conflicting collations.");
    }
}
