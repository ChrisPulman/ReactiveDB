// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recursive set semantics and binding.</summary>
public sealed class RecursiveUnionTests
{
    /// <summary>Checks the result of each recursive generation.</summary>
    /// <param name="definition">Recursive body.</param>
    /// <param name="expected">Ascending single-digit keys with multiplicity.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 5", "12345")]
    [Arguments("VALUES (1), (1) UNION ALL SELECT n + 1 FROM t WHERE n < 3", "112233")]
    [Arguments("VALUES (1), (1) UNION SELECT n + 1 FROM t WHERE n < 3", "123")]
    [Arguments("SELECT 1 UNION SELECT e.destination FROM t r JOIN (VALUES (1, 2), (2, 3), (3, 1), (2, 4)) e(source, destination) ON r.n = e.source", "1234")]
    [Arguments("SELECT i FROM range(0) r(i) UNION ALL SELECT n FROM t", "")]
    public async Task RecursiveKeys(string definition, string expected, CancellationToken cancellationToken)
    {
        var sql = $"WITH RECURSIVE t(n) AS ({definition}) SELECT n FROM t ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(expected[index] - '0');
        }
    }

    /// <summary>Carries multiple columns and uses a second definition to aggregate results.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task CarriesState()
    {
        const string sql = "WITH RECURSIVE t(n, total) AS (SELECT 1, 1 AS s UNION ALL SELECT n + 1, total + n + 1 FROM t WHERE n < 4), r AS (SELECT MAX(total) AS peak FROM t) SELECT peak FROM r";
        const int expected = 10;
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["peak"]).IsEqualTo(expected);
    }

    /// <summary>Stops an open-ended stream and supports materialized finite recursion.</summary>
    /// <param name="sql">Query returning the first three integers.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("WITH RECURSIVE t AS (SELECT 1 AS n UNION ALL SELECT n + 1 AS n FROM t) SELECT n FROM t LIMIT 3")]
    [Arguments("with recursive t(n) as materialized (select 1 union all select n + 1 from T where n < 3) select n from t")]
    [Arguments("WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3), s AS (SELECT 'FROM s' AS x) SELECT n FROM t")]
    public async Task StreamAndMaterialize(string sql, CancellationToken cancellationToken)
    {
        const int expected = 3;
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(expected);
        for (var index = 0; index < expected; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(index + 1);
        }
    }

    /// <summary>Rejects invalid recursion shapes.</summary>
    /// <param name="definition">Definition body.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("SELECT n FROM t")]
    [Arguments("SELECT 1 EXCEPT SELECT n FROM t")]
    [Arguments("SELECT 1 UNION BY NAME SELECT n FROM t")]
    [Arguments("SELECT 1 UNION SELECT n FROM t LIMIT 1")]
    [Arguments("SELECT 1 UNION SELECT n, n AS other FROM t")]
    [Arguments("SELECT n FROM t UNION SELECT 1")]
    public async Task InvalidShape(string definition)
    {
        var sql = $"WITH RECURSIVE t(n) AS ({definition}) SELECT n FROM t";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
