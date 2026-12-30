// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL key equivalence in comparisons and physical grouping paths.</summary>
public sealed class ComparisonAcceptanceTests
{
    /// <summary>Binding failure for distinct explicit policies.</summary>
    private const string Conflict = "Conflicting collations.";

    /// <summary>Expected truth for equal keys, independent of the implementation.</summary>
    private static readonly (string Operator, bool Equal)[] Comparisons =
    [
        ("=", true), ("<>", false), ("!=", false), ("<", false), (">", false), ("<=", true), (">=", true),
        ("IS DISTINCT FROM", false), ("IS NOT DISTINCT FROM", true),
    ];

    /// <summary>Checks every comparison spelling, range and membership against a shared equality key.</summary>
    /// <param name="name">Comparison policy.</param>
    /// <param name="first">Stored spelling.</param>
    /// <param name="second">Equivalent spelling.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("binary", "😀", "😀")]
    [Arguments("c", "a", "a")]
    [Arguments("posix", "a", "a")]
    [Arguments("nocase", "A", "a")]
    [Arguments("noaccent", "é", "e")]
    [Arguments("nfc", "é", "e\u0301")]
    [Arguments("nocase.noaccent", "É", "e")]
    [Arguments("noaccent.nocase", "É", "e")]
    [Arguments("nocase.nfc", "É", "e\u0301")]
    [Arguments("nfc.nocase", "É", "e\u0301")]
    [Arguments("tr.secondary", "İ", "i")]
    [Arguments("de.primary", "Ä", "a")]
    [Arguments("root.tertiary", "é", "e\u0301")]
    [Arguments("en.noaccent", "é", "e")]
    public async Task CollatedOperators(string name, string first, string second)
    {
        var policy = SqlCollation.Parse(name);
        await Assert.That(policy.Equals(first, second)).IsTrue();
        await Assert.That(policy.GetHashCode(first)).IsEqualTo(policy.GetHashCode(second));
        var left = $"'{first}' COLLATE {name}";
        var right = $"'{second}'";
        var snapshot = new Database().Current;
        foreach (var (op, expected) in Comparisons)
        {
            var sql = $"SELECT {left} {op} {right} AS a, {right} {op} {left} AS b, typeof({left} {op} {right}) AS t";
            var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
            await Assert.That(row["a"]).IsEqualTo(expected);
            await Assert.That(row["b"]).IsEqualTo(expected);
            await Assert.That(row["t"]).IsEqualTo("BOOLEAN");
        }

        await GroupingAssertions.CheckAsync(
            $"SELECT 'a' COLLATE {name} < 'b', 'a' COLLATE {name} > 'b', 'b' COLLATE {name} <= 'a', 'b' COLLATE {name} >= 'a', "
            + $"'a' COLLATE {name} = 'b', 'a' COLLATE {name} != 'b', 'a' COLLATE {name} <> 'b', 'a' COLLATE {name} IS DISTINCT FROM 'b'",
            [[true, false, false, true, false, true, true, true]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT {left} BETWEEN {right} AND {right}, {left} NOT BETWEEN {right} AND {right}, {left} IN ({right}, NULL), {left} NOT IN ({right}, NULL)",
            [[true, false, true, false]]);
    }

    /// <summary>Checks both the supported and rejected placements of quantified locale policies.</summary>
    /// <param name="quantifier">Comparison quantifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ANY")]
    [Arguments("ALL")]
    [Arguments("SOME")]
    public async Task QuantifiedCollations(string quantifier)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE words (v VARCHAR)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO words VALUES ('Ä')", token);
        foreach (var (op, expected) in Comparisons)
        {
            if (op.StartsWith("IS", StringComparison.Ordinal))
            {
                break;
            }

            var sql = $"SELECT v FROM words WHERE v COLLATE de.primary {op} {quantifier} (SELECT 'a' COLLATE de.primary)";
            var rows = await db.Current.QuerySql(sql, token).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(expected ? 1 : 0);
            var leftOnly = $"SELECT v FROM words WHERE v COLLATE de.primary {op} {quantifier} (SELECT 'a')";
            if (quantifier == "ALL" ? op is "<>" or "!=" : op == "=")
            {
                await Assert.That((await db.Current.QuerySql(leftOnly, token).ToArrayAsync()).Length).IsEqualTo(expected ? 1 : 0);
            }
            else
            {
                await RejectAsync(db.Current, leftOnly, "A quantified range comparison needs its locale collation on the subquery column.");
            }

            await RejectAsync(db.Current, sql.Replace("'a' COLLATE de.primary", "'a' COLLATE sv", StringComparison.Ordinal), Conflict);
        }
    }

    /// <summary>Checks rejected policy combinations and operand categories with exact diagnostics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedCollations()
    {
        var snapshot = new Database().Current;
        const string fold = "nocase";
        const string strip = "noaccent";
        foreach (var name in new[] { "unknown", "fr_ca", fold, strip, "nfc", "binary", "c", "posix" })
        {
            foreach (var suffix in new[] { "binary", "c", "posix", fold, strip, "nfc" })
            {
                if ((name, suffix) is (fold, strip or "nfc") or (strip or "nfc", fold))
                {
                    continue;
                }

                var chain = $"{name}.{suffix}";
                await RejectAsync(snapshot, $"SELECT 'a' COLLATE {chain}", $"Unsupported collation: {chain}");
            }
        }

        foreach (var name in new[] { "unknown", "fr_ca", "en.primary.nocase", "en.secondary.noaccent", "en.tertiary.primary", "en.nocase.nocase", "en.noaccent.noaccent" })
        {
            await RejectAsync(snapshot, $"SELECT 'a' COLLATE {name}", $"Unsupported collation: {name}");
        }

        foreach (var (op, _) in Comparisons)
        {
            await RejectAsync(snapshot, $"SELECT 'a' COLLATE nocase {op} 'a' COLLATE nfc", Conflict);
            await RejectAsync(snapshot, $"SELECT 'a' COLLATE nocase {op} 1", "COLLATE requires text operands.");
            await RejectAsync(snapshot, $"SELECT 1 {op} 'a' COLLATE nocase", "COLLATE requires text operands.");
        }

        foreach (var suffix in new[] { "IN ('a' COLLATE nfc)", "NOT IN ('a' COLLATE nfc)", "BETWEEN 'a' COLLATE nfc AND 'b'", "NOT BETWEEN 'a' AND 'b' COLLATE nfc" })
        {
            await RejectAsync(snapshot, $"SELECT 'a' COLLATE nocase {suffix}", Conflict);
        }

        await RejectAsync(snapshot, "SELECT 1 COLLATE nocase", "COLLATE requires text.");
        await RejectAsync(snapshot, "SELECT 'a' COLLATE", "Expected a collation name.");
    }

    /// <summary>Compares hash groups with independently sorted window peer groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FloatingPointGroups()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE numbers (d DOUBLE)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO numbers VALUES ('NaN'), ('-0.0'), (NULL), ('Infinity'), ('-Infinity'), ('0.0'), ('NaN'), (NULL), ('Infinity'), ('0.0')", token);
        const string hash = "SELECT d, count(*) AS n FROM numbers GROUP BY d ORDER BY d NULLS LAST";
        const string ordered = "SELECT d, count(*) OVER (ORDER BY d NULLS LAST GROUPS BETWEEN CURRENT ROW AND CURRENT ROW) AS n, "
            + "dense_rank() OVER (ORDER BY d NULLS LAST) AS r FROM numbers ORDER BY d NULLS LAST";
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {hash}", "vectorized")).IsEqualTo(SqlVectorizedFixture.Grouped);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {ordered}", "window_execution")).IsEqualTo("row");
        var groups = await db.Current.QuerySql(hash, token).ToArrayAsync();
        var peers = await db.Current.QuerySql(ordered, token).ToArrayAsync();
        const int pair = 2;
        const int zeros = 3;
        (double? Key, long Count)[] expected = [(double.NegativeInfinity, 1), (-0.0, zeros), (double.PositiveInfinity, pair), (double.NaN, pair), (null, pair)];
        await Assert.That(groups.Length).IsEqualTo(expected.Length);
        var offset = 0;
        for (var index = 0; index < expected.Length; index++)
        {
            var (key, count) = expected[index];
            await Assert.That(Equals(groups[index]["d"], key)).IsTrue();
            await Assert.That(groups[index]["n"]).IsEqualTo(count);
            if (key == 0)
            {
                await Assert.That(BitConverter.DoubleToInt64Bits((double)groups[index]["d"]!)).IsEqualTo(long.MinValue);
            }

            for (var peer = 0; peer < count; peer++)
            {
                var row = peers[offset];
                offset++;
                await Assert.That(Equals(row["d"], key)).IsTrue();
                await Assert.That(row["n"]).IsEqualTo(count);
                await Assert.That(row["r"]).IsEqualTo(index + 1L);
            }
        }

        await Assert.That(offset).IsEqualTo(peers.Length);
    }

    /// <summary>Requires an exact exception category and diagnostic.</summary>
    /// <param name="snapshot">Input database.</param>
    /// <param name="sql">Rejected query.</param>
    /// <param name="message">Expected diagnostic.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(DatabaseSnapshot snapshot, string sql, string message) =>
        await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>().WithMessage(message);
}
