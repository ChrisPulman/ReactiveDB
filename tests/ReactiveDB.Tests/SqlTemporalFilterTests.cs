// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal filter lowering against the row engine and scalar reference.</summary>
public sealed class SqlTemporalFilterTests
{
    /// <summary>Timestamp column declaration.</summary>
    private const string Timestamp = "TIMESTAMP";

    /// <summary>Declines malformed and untyped literals without comparing their backing integers.</summary>
    /// <param name="filter">Predicate sent to the batch binder.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = DATE 'not-a-date'")]
    [Arguments("a = 0")]
    [Arguments("a IN (DATE '1970-01-01',0)")]
    [Arguments("a = DATE")]
    [Arguments("date = '1970-01-01'")]
    public async Task RejectsInvalidBounds(string filter)
    {
        var plan = SqlVectorizedPredicate.Parse(filter, static name => name == "a" ? 0 : -1, out _, storage: static _ => SqlVectorizedKind.Date);
        await Assert.That(plan).IsNull();
    }

    /// <summary>Exercises typed literals, null semantics and both infinity endpoints.</summary>
    /// <param name="predicate">Predicate with a temporal type placeholder.</param>
    /// <param name="count">Expected selected rows.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a < $TYPE '1970-01-01'", 3)]
    [Arguments("a <= $TYPE '1970-01-01'", 4)]
    [Arguments("a = $TYPE '1970-01-01'", 1)]
    [Arguments("a <> $TYPE '1970-01-01'", 5)]
    [Arguments("a > $TYPE '1970-01-01'", 2)]
    [Arguments("a >= $TYPE '1970-01-01'", 3)]
    [Arguments("$TYPE '1970-01-01' > a", 3)]
    [Arguments("$TYPE '1970-01-01' <= a", 3)]
    [Arguments("a BETWEEN $TYPE '1970-01-01' AND $TYPE 'infinity'", 3)]
    [Arguments("a NOT BETWEEN $TYPE '1970-01-01' AND $TYPE 'infinity'", 3)]
    [Arguments("a IN ($TYPE '1970-01-01', $TYPE 'infinity', NULL)", 2)]
    [Arguments("a NOT IN ($TYPE '1970-01-01', $TYPE 'infinity', NULL)", 0)]
    [Arguments("a NOT IN ($TYPE '1970-01-01', $TYPE 'infinity')", 4)]
    [Arguments("a IS DISTINCT FROM $TYPE '1970-01-01'", 6)]
    [Arguments("a IS NOT DISTINCT FROM $TYPE '1970-01-01'", 1)]
    [Arguments("a IS DISTINCT FROM NULL", 6)]
    [Arguments("a IS NOT DISTINCT FROM NULL", 1)]
    [Arguments("a IS NULL", 1)]
    [Arguments("a IS NOT NULL", 6)]
    [Arguments("a = $TYPE '-infinity'", 1)]
    [Arguments("a = $TYPE 'infinity'", 1)]
    public async Task LiteralPredicates(string predicate, int count)
    {
        foreach (var type in new[] { "DATE", Timestamp })
        {
            var db = await CreateAsync(type);
            await CheckAsync(db, predicate.Replace("$TYPE", type, StringComparison.Ordinal), count, SqlVectorizedFixture.FilteredAggregate);
        }
    }

    /// <summary>Checks comparisons of two columns with matching temporal types.</summary>
    /// <param name="predicate">Column comparison.</param>
    /// <param name="count">Expected selected rows.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a = b", 3)]
    [Arguments("a <> b", 3)]
    [Arguments("a < b", 1)]
    [Arguments("a <= b", 4)]
    [Arguments("a > b", 2)]
    [Arguments("a >= b", 5)]
    [Arguments("a IS DISTINCT FROM b", 3)]
    [Arguments("a IS NOT DISTINCT FROM b", 4)]
    public async Task ColumnPredicates(string predicate, int count)
    {
        foreach (var type in new[] { "DATE", Timestamp })
        {
            await CheckAsync(await CreateAsync(type), predicate, count, SqlVectorizedFixture.FilteredAggregate);
        }
    }

    /// <summary>Checks that adjacent negative epoch microseconds remain distinct.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NegativeEpochMicrosecond()
    {
        var db = await CreateAsync(Timestamp);
        await CheckAsync(db, "a = TIMESTAMP '1969-12-31 23:59:59.999999'", 1, SqlVectorizedFixture.FilteredAggregate);
        const int later = 3;
        await CheckAsync(db, "TIMESTAMP '1969-12-31 23:59:59.999999' < a", later, SqlVectorizedFixture.FilteredAggregate);
    }

    /// <summary>Checks conservative fallback when temporal kinds do not match.</summary>
    /// <param name="predicate">Mixed temporal comparison.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("d = TIMESTAMP '1970-01-01'")]
    [Arguments("TIMESTAMP '1970-01-01' = d")]
    [Arguments("s = DATE '1970-01-01'")]
    [Arguments("DATE '1970-01-01' = s")]
    [Arguments("d = s")]
    [Arguments("d IS NOT DISTINCT FROM s")]
    public async Task MixedKindsFallback(string predicate)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DATE, s TIMESTAMP)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (DATE '1970-01-01', TIMESTAMP '1970-01-01'), (NULL, NULL)", CancellationToken.None);
        const int both = 2;
        await CheckAsync(db, predicate, predicate.Contains("DISTINCT", StringComparison.Ordinal) ? both : 1, SqlVectorizedFixture.None);
    }

    /// <summary>Creates null, finite and infinite values with unequal column pairs.</summary>
    /// <param name="type">Temporal declaration.</param>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync(string type)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (a {type}, b {type})", CancellationToken.None);
        var earlier = type == "DATE" ? "1969-12-30" : "1969-12-30 23:59:59.999999";
        var before = type == "DATE" ? "1969-12-31" : "1969-12-31 23:59:59.999999";
        var after = type == "DATE" ? "1970-01-02" : "1970-01-01 00:00:00.000001";
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t VALUES ({type} '-infinity', {type} '-infinity'), "
            + $"({type} '{earlier}', {type} '1970-01-01'), ({type} '{before}', {type} '{earlier}'), "
            + $"({type} '1970-01-01', {type} '1970-01-01'), ({type} '{after}', {type} '1970-01-01'), "
            + $"({type} 'infinity', {type} 'infinity'), (NULL, NULL)",
            CancellationToken.None);
        return db;
    }

    /// <summary>Checks concrete output and the physical plan on all execution paths.</summary>
    /// <param name="db">Source database.</param>
    /// <param name="predicate">Condition under test.</param>
    /// <param name="count">Expected rows.</param>
    /// <param name="plan">Expected physical plan.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(Database db, string predicate, int count, string plan)
    {
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", plan);
        await Assert.That(actual).IsEqualTo($"n=Int64:{count};\n");
    }
}
