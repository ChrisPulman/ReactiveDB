// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies set comparison and propagation of explicit text policies.</summary>
public sealed class SetCollationTests
{
    /// <summary>Checks distinct and bag operations using normalized text keys.</summary>
    /// <param name="operation">Set operator.</param>
    /// <param name="count">Expected row count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("UNION ALL", 2)]
    [Arguments("UNION BY NAME", 1)]
    [Arguments("UNION ALL BY NAME", 2)]
    [Arguments("INTERSECT", 1)]
    [Arguments("INTERSECT ALL", 1)]
    [Arguments("EXCEPT", 0)]
    [Arguments("EXCEPT ALL", 0)]
    public async Task Compatible(string operation, int count)
    {
        var rows = await new Database().Current.QuerySql($"SELECT 'É' COLLATE nocase.noaccent AS v {operation} SELECT 'e' COLLATE noaccent.nocase AS v", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            await Assert.That(row["v"] is "É" or "e").IsTrue();
        }
    }

    /// <summary>Retains one-sided annotations through aliases, CTEs and chained sets.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Propagation()
    {
        await GroupingAssertions.CheckAsync("SELECT v = 'a' FROM (SELECT 'A' AS v UNION ALL SELECT 'A' COLLATE nocase AS other) t", [[true], [true]]);
        await GroupingAssertions.CheckAsync("WITH t AS (SELECT 'A' COLLATE nocase AS v UNION ALL SELECT 'a' AS other) SELECT DISTINCT v FROM t", [["A"]]);
        await GroupingAssertions.CheckAsync("SELECT 'A' COLLATE nocase AS v UNION ALL SELECT 'a' AS v UNION SELECT 'a' AS v", [["A"]]);
        await GroupingAssertions.CheckAsync("SELECT v FROM (SELECT 'B' COLLATE nocase AS v UNION ALL SELECT 'a' AS other) t ORDER BY v", [["a"], ["B"]]);
        await GroupingAssertions.CheckAsync("SELECT 'B' COLLATE nocase AS v UNION ALL SELECT 'a' AS other ORDER BY v", [["a"], ["B"]]);
        await GroupingAssertions.CheckAsync("SELECT 'A' COLLATE binary AS v UNION SELECT 'a' AS other", [["A"], ["a"]]);
        await GroupingAssertions.CheckAsync("SELECT 'A' COLLATE nocase AS v WHERE FALSE UNION SELECT 'a' AS v", [["a"]]);
    }

    /// <summary>Aligns policies by label, including missing fields and reordered columns.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ByName()
    {
        await GroupingAssertions.CheckAsync("SELECT 'A' COLLATE nocase AS a, 'B' COLLATE nocase AS b UNION BY NAME SELECT 'b' AS B, 'a' AS A", [["A", "B"]]);
        await GroupingAssertions.CheckAsync("SELECT a = 'a', b = 'b' FROM (SELECT 'A' COLLATE nocase AS a UNION ALL BY NAME SELECT 'B' COLLATE nocase AS b) t", [[true, null], [null, true]]);
        await GroupingAssertions.CheckAsync("SELECT 'A' AS a UNION BY NAME SELECT 'a' COLLATE nocase AS a", [["A"]]);
    }

    /// <summary>Preserves numeric, unannotated text, unequal and null key components.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MixedKeys()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT v COLLATE nocase AS v, n FROM (VALUES ('A',1),('a',1),('B',1),(NULL,1),(NULL,1)) t(v,n) UNION SELECT 'a', 2",
            [["A", 1], ["B", 1], [null, 1], ["a", two]]);
        var comparer = new SqlSet.RowComparer(["v"], [new(SqlCollation.Parse("nocase"))]);
        var first = new Dictionary<string, object?> { ["v"] = "a" };
        var second = new Dictionary<string, object?> { ["v"] = "b" };
        await Assert.That(comparer.Equals(first, second)).IsFalse();
        second["v"] = null;
        await Assert.That(comparer.Equals(first, second)).IsFalse();
        first["v"] = null;
        await Assert.That(comparer.Equals(first, second)).IsTrue();
        await Assert.That(comparer.GetHashCode(first)).IsEqualTo(comparer.GetHashCode(second));
    }

    /// <summary>Supports callers with no origin metadata or unknown declarations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnannotatedInputs()
    {
        await GroupingAssertions.CheckAsync("SELECT 'b' AS v UNION SELECT 'a' AS other ORDER BY v", [["a"], ["b"]]);
        var rows = new Database().Current.QuerySql("SELECT 'A' AS v", CancellationToken.None);
        var plain = new SqlResult(["v"], rows);
        var combined = SqlSet.Combine(plain, plain, "UNION", CancellationToken.None);
        await Assert.That(combined.Origin!.Collations).IsNull();
        await Assert.That(await combined.Rows.CountAsync()).IsEqualTo(1);
        var policy = SqlCollation.Parse("nocase");
        var origin = new SqlOrigin(null, System.Text.RegularExpressions.Match.Empty) { Policies = [new(policy)] };
        var annotated = new SqlResult(["v"], rows, origin);
        var retained = SqlSet.Combine(plain, annotated, "UNION ALL", CancellationToken.None);
        await Assert.That(retained.Origin!.Collations![0]).IsSameReferenceAs(policy);
        var ordered = SqlCompound.Execute("(SELECT v FROM input) ORDER BY v", _ => plain, CancellationToken.None);
        await Assert.That(await ordered.Rows.CountAsync()).IsEqualTo(1);
        var binary = new SqlSet.RowComparer(["v"]);
        var first = new Dictionary<string, object?> { ["v"] = "a" };
        var second = new Dictionary<string, object?> { ["v"] = "b" };
        await Assert.That(binary.Equals(first, second)).IsFalse();
        second["v"] = "a";
        await Assert.That(binary.Equals(first, second)).IsTrue();
        await Assert.That(binary.GetHashCode(first)).IsEqualTo(binary.GetHashCode(second));
    }

    /// <summary>Conflicting explicit policies fail deterministically at binding.</summary>
    /// <param name="operation">Set operator.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("UNION")]
    [Arguments("UNION ALL")]
    [Arguments("UNION BY NAME")]
    [Arguments("UNION ALL BY NAME")]
    [Arguments("INTERSECT")]
    [Arguments("INTERSECT ALL")]
    [Arguments("EXCEPT")]
    [Arguments("EXCEPT ALL")]
    public async Task Conflicts(string operation)
    {
        var db = new Database();
        await Assert.That(() => db.Current.QuerySql(
            $"SELECT 'a' COLLATE nocase AS v WHERE FALSE {operation} SELECT 'a' COLLATE noaccent AS v WHERE FALSE",
            CancellationToken.None)).Throws<FormatException>().WithMessage("Conflicting collations.");
    }
}
