// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Boolean truth predicates across scalar and vector execution.</summary>
public sealed class BooleanTruthTests
{
    /// <summary>Two full batches and a partial tail divisible into truth states.</summary>
    private const int RecordCount = 4101;

    /// <summary>Rows per truth state.</summary>
    private const int StateCount = 1367;

    /// <summary>Expected filter operators.</summary>
    private const string FilterPlan = "scan, filter, projection";

    /// <summary>Scalar truth result column.</summary>
    private const string ResultColumn = "result";

    /// <summary>Every truth predicate returns a nonnull Boolean and selects the correct null-inclusive states.</summary>
    /// <param name="predicate">SQL truth predicate.</param>
    /// <param name="whenTrue">Result for true input.</param>
    /// <param name="whenFalse">Result for false input.</param>
    /// <param name="whenNull">Result for null input.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("b IS TRUE", true, false, false)]
    [Arguments("b IS FALSE", false, true, false)]
    [Arguments("b IS NOT TRUE", false, true, true)]
    [Arguments("b IS NOT FALSE", true, false, true)]
    [Arguments("b IS DISTINCT FROM TRUE", false, true, true)]
    [Arguments("b IS DISTINCT FROM FALSE", true, false, true)]
    [Arguments("b IS NOT DISTINCT FROM TRUE", true, false, false)]
    [Arguments("b IS NOT DISTINCT FROM FALSE", false, true, false)]
    public async Task TruthTablesAndVectorSelection(string predicate, bool whenTrue, bool whenFalse, bool whenNull)
    {
        var database = new Database();
        var scalar = await database.Current.QuerySql(
            $"SELECT {predicate} AS result FROM (VALUES (TRUE), (FALSE), (NULL::BOOLEAN)) input(b)",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(scalar[0][ResultColumn]).IsEqualTo(whenTrue);
        await Assert.That(scalar[1][ResultColumn]).IsEqualTo(whenFalse);
        await Assert.That(scalar[2][ResultColumn]).IsEqualTo(whenNull);
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, b BOOLEAN)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT i, CASE WHEN i % 3 = 0 THEN TRUE WHEN i % 3 = 1 THEN FALSE ELSE NULL END FROM range({RecordCount}) input(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t WHERE {predicate}", FilterPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var states = (whenTrue ? 1 : 0) + (whenFalse ? 1 : 0) + (whenNull ? 1 : 0);
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(states * StateCount);
    }
}
