// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks every collation-aware operator and every rejected combination (TYPES-14).</summary>
public sealed class CollationOperatorAcceptanceTests
{
    /// <summary>Rows with an equal spelling.</summary>
    private const long Pair = 2;

    /// <summary>Diagnostic of two different explicit collations.</summary>
    private const string Conflict = "Conflicting collations.";

    /// <summary>Diagnostic of a comparison with a value that is not text.</summary>
    private const string TextOperands = "COLLATE requires text operands.";

    /// <summary>Diagnostic of a collation on a value that is not text.</summary>
    private const string Text = "COLLATE requires text.";

    /// <summary>Collations with two equal spellings, a larger value and a value that is equal only without the collation.</summary>
    private static readonly (string Name, string Left, string Right, string Larger)[] Policies =
    [
        ("binary", "a", "a", "b"),
        ("c", "a", "a", "b"),
        ("posix", "a", "a", "b"),
        ("nocase", "a", "A", "B"),
        ("noaccent", "e", "\u00e9", "\u00ed"),
        ("nfc", "\u00e9", "e\u0301", "\u00ea"),
        ("nocase.noaccent", "e", "\u00c9", "\u00cd"),
        ("nocase.nfc", "\u00e9", "E\u0301", "\u00ca"),
        ("de.primary", "o", "\u00d6", "P"),
        ("tr.nocase", "i", "\u0130", "J"),
    ];

    /// <summary>Subqueries, conditional expressions and extrema share comparison policies.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BuiltInPolicies()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT 'A' COLLATE nocase IN (SELECT 'a'), 'A' = ANY (SELECT 'a' COLLATE nocase), "
            + "'A' COLLATE nocase <> ALL (SELECT 'a'), 'A' COLLATE nocase NOT IN (SELECT 'a')",
            [[true, true, false, false]]);
        await GroupingAssertions.CheckAsync(
            "SELECT CASE 'É' COLLATE noaccent WHEN 'E' THEN 1 ELSE 0 END, nullif('é' COLLATE nfc, 'é'), "
            + "least('B' COLLATE nocase, 'a'), greatest('B', 'a' COLLATE nocase)",
            [[1, null, "a", "B"]]);
        const string source = " FROM (VALUES ('a'), ('B'), ('A')) t(v)";
        await GroupingAssertions.CheckAsync($"SELECT min(DISTINCT v COLLATE nocase), max(v COLLATE nocase){source}", [["a", "B"]]);
        await GroupingAssertions.CheckAsync($"SELECT min(v COLLATE nocase) OVER (), max(v COLLATE nocase) OVER (){source}", [["a", "B"], ["a", "B"], ["a", "B"]]);
    }

    /// <summary>Observed extrema track the original spellings across commits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObservedExtrema()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE words(v VARCHAR)", default);
        _ = await database.ExecuteSqlAsync("INSERT INTO words VALUES ('B')", default);
        var first = database.Current;
        _ = await database.ExecuteSqlAsync("INSERT INTO words VALUES ('a')", default);
        const string sql = "SELECT min(v COLLATE nocase) AS lo, max(v COLLATE nocase) AS hi FROM words";
        var snapshots = new[] { first, database.Current }.ToAsyncEnumerable();
        var results = await QueryObservationMaterializer.ObserveSnapshots(snapshots, sql, default).ToArrayAsync();
        await Assert.That(results[0].Rows[0]["lo"]).IsEqualTo("B");
        await Assert.That(results[1].Rows[0]["lo"]).IsEqualTo("a");
        await Assert.That(results[1].Rows[0]["hi"]).IsEqualTo("B");
    }

    /// <summary>Binary uniqueness permits both spellings and cannot answer a collated probe.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryUniqueKey()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE words(v VARCHAR PRIMARY KEY)", default);
        _ = await database.ExecuteSqlAsync("INSERT INTO words VALUES ('a'), ('A')", default);
        var rows = await database.Current.QuerySql("SELECT v FROM words WHERE v = 'a' COLLATE nocase", default).CountAsync();
        await Assert.That(rows).IsEqualTo((int)Pair);
    }

    /// <summary>Comparison operators use the collation of either operand and agree with hash-based operators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComparisonsAndHashesAgree()
    {
        foreach (var (name, left, right, larger) in Policies)
        {
            var policy = SqlCollation.Parse(name);
            await Assert.That(policy.GetHashCode(left)).IsEqualTo(policy.GetHashCode(right)).Because(name);
            var a = $"'{left}' COLLATE {name}";
            await GroupingAssertions.CheckAsync(
                $"SELECT {a} = '{right}', '{right}' = {a}, {a} <> '{right}', {a} != '{larger}', {a} < '{right}', {a} < '{larger}', {a} <= '{right}', "
                + $"{a} > '{right}', '{larger}' > {a}, {a} >= '{right}', {a} >= '{larger}'",
                [[true, true, false, true, false, true, true, false, true, true, false]]);
            await GroupingAssertions.CheckAsync(
                $"SELECT {a} BETWEEN '{right}' AND '{larger}', {a} NOT BETWEEN '{right}' AND '{larger}', {a} IN ('{larger}', '{right}'), {a} NOT IN ('{larger}', '{right}'), "
                + $"{a} IS DISTINCT FROM '{right}', {a} IS NOT DISTINCT FROM '{right}', {a} = NULL, {a} IS DISTINCT FROM NULL, {a} IN ('{larger}', NULL)",
                [[true, false, true, false, false, true, null, true, null]]);

            var values = $"(VALUES ('{left}'), ('{right}'), ('{larger}'), (NULL)) t(v)";
            await GroupingAssertions.CheckAsync($"SELECT v COLLATE {name} AS k, count(*) AS n FROM {values} GROUP BY k ORDER BY k", [[left, Pair], [larger, 1L], [null, 1L]]);
            await GroupingAssertions.CheckAsync($"SELECT DISTINCT v COLLATE {name} AS k FROM {values} ORDER BY k DESC", [[larger], [left], [null]]);
            await GroupingAssertions.CheckAsync($"SELECT count(DISTINCT v COLLATE {name}) AS n FROM {values}", [[Pair]]);
            await GroupingAssertions.CheckAsync($"SELECT count(*) OVER (PARTITION BY v COLLATE {name}) AS n FROM {values} ORDER BY n", [[1L], [1L], [Pair], [Pair]]);
            await GroupingAssertions.CheckAsync(
                $"SELECT t.v, r.w FROM {values} JOIN (VALUES ('{right}')) r(w) ON t.v COLLATE {name} = r.w ORDER BY t.v COLLATE {name}",
                [[left, right], [right, right]]);
            await GroupingAssertions.CheckAsync($"SELECT v COLLATE {name} AS k FROM {values} WHERE v = '{left}' UNION SELECT '{right}' COLLATE {name}", [[left]]);
            await GroupingAssertions.CheckAsync($"SELECT v COLLATE {name} AS k FROM {values} WHERE v = '{left}' INTERSECT SELECT '{right}' COLLATE {name}", [[left]]);
            await GroupingAssertions.CheckAsync($"SELECT v COLLATE {name} AS k FROM {values} WHERE v = '{left}' EXCEPT SELECT '{right}' COLLATE {name}", []);
        }
    }

    /// <summary>Operators that accept two explicit collations reject different ones with one diagnostic.</summary>
    /// <param name="sql">Statement with conflicting collations.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'a' COLLATE nocase IN (SELECT 'a' COLLATE noaccent)")]
    [Arguments("SELECT CASE 'a' COLLATE nocase WHEN 'a' COLLATE noaccent THEN 1 END")]
    [Arguments("SELECT nullif('a' COLLATE nocase, 'a' COLLATE noaccent)")]
    [Arguments("SELECT 'a' COLLATE nocase = 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase <> 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase != 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase < 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase <= 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase > 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase >= 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase BETWEEN 'a' COLLATE noaccent AND 'z'")]
    [Arguments("SELECT 'a' COLLATE nocase BETWEEN 'a' AND 'z' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase IN ('b', 'a' COLLATE noaccent)")]
    [Arguments("SELECT 'a' COLLATE nocase NOT IN ('a' COLLATE noaccent)")]
    [Arguments("SELECT 'a' COLLATE nocase IS DISTINCT FROM 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase IS NOT DISTINCT FROM 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase || 'b' COLLATE noaccent")]
    [Arguments("SELECT nullif('a' COLLATE sv, 'a' COLLATE de)")]
    [Arguments("SELECT v FROM (VALUES ('a')) l(v) JOIN (VALUES ('A')) r(w) ON v COLLATE nocase = w COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase AS k UNION SELECT 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase AS k INTERSECT SELECT 'a' COLLATE noaccent")]
    [Arguments("SELECT 'a' COLLATE nocase AS k EXCEPT SELECT 'a' COLLATE noaccent")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsConflicts(string sql) => RejectAsync(sql, Conflict);

    /// <summary>Values that are not text and unknown names fail with their exact diagnostic.</summary>
    /// <param name="sql">Unsupported combination.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1 COLLATE nocase", Text)]
    [Arguments("SELECT 1.5 COLLATE nocase", Text)]
    [Arguments("SELECT true COLLATE nocase", Text)]
    [Arguments("SELECT BLOB 'a' COLLATE nocase", Text)]
    [Arguments("SELECT [1] COLLATE nocase", Text)]
    [Arguments("SELECT DATE '2000-01-01' COLLATE nocase = 'a'", Text)]
    [Arguments("SELECT DISTINCT v COLLATE nocase AS k FROM (VALUES (1)) t(v)", Text)]
    [Arguments("SELECT count(DISTINCT v COLLATE nocase) AS n FROM (VALUES (1)) t(v)", Text)]
    [Arguments("SELECT 'a' COLLATE nocase = 1", TextOperands)]
    [Arguments("SELECT 1 = 'a' COLLATE nocase", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase <> 1", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase < 1", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase <= 1", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase > 1", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase >= 1", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase BETWEEN 1 AND 2", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase IN (1)", TextOperands)]
    [Arguments("SELECT 'a' COLLATE nocase IS DISTINCT FROM 1", TextOperands)]
    [Arguments("SELECT v FROM (VALUES (1), (2)) t(v) ORDER BY v COLLATE nocase", TextOperands)]
    [Arguments("SELECT 'a' COLLATE unknown", "Unsupported collation: unknown")]
    [Arguments("SELECT 'a' COLLATE unknown = 'a'", "Unsupported collation: unknown")]
    [Arguments("SELECT 'a' COLLATE nocase.nocase", "Unsupported collation: nocase.nocase")]
    [Arguments("SELECT 'a' COLLATE binary.nocase", "Unsupported collation: binary.nocase")]
    [Arguments("SELECT 'a' COLLATE nfc.noaccent", "Unsupported collation: nfc.noaccent")]
    [Arguments("SELECT v FROM (VALUES ('a')) t(v) ORDER BY v COLLATE unknown", "Unsupported collation: unknown")]
    [Arguments("SELECT 'a' COLLATE", "Expected a collation name.")]
    [Arguments("SELECT 'a' COLLATE sv > ALL (SELECT 'z')", "A quantified range comparison needs its collation on the subquery column.")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsUnsupportedCombinations(string sql, string message) => RejectAsync(sql, message);

    /// <summary>Checks the exception type and the complete diagnostic.</summary>
    /// <param name="sql">Rejected statement.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectAsync(string sql, string message)
    {
        var error = await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }
}
