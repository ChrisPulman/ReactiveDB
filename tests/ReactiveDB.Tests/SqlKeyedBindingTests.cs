// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates recursive key binding, generation isolation and replay.</summary>
public sealed class SqlKeyedBindingTests
{
    /// <summary>Rejects invalid keys and incomplete shorthand queries.</summary>
    /// <param name="sql">Malformed query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE t(id, ID) USING KEY (id) AS (SELECT 1, 2 UNION SELECT id, id + 1 FROM t) TABLE t")]
    [Arguments("WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT 1 UNION SELECT id, v FROM t) TABLE t")]
    [Arguments("WITH RECURSIVE t(id) USING KEY (id) AS (SELECT1 UNION SELECT id FROM t) TABLE t")]
    [Arguments("TABLE")]
    [Arguments("TABLES odd")]
    [Arguments("WITH t(id) USING KEY (id) AS (SELECT 1) TABLE t")]
    [Arguments("WITH RECURSIVE t(id) USING KEY (id) AS (SELECT 1) TABLE t")]
    [Arguments("WITH RECURSIVE t(id) USING KEY (other) AS (SELECT 1 UNION SELECT id FROM t) TABLE t")]
    [Arguments("WITH RECURSIVE t(id) USING KEY (id, ID) AS (SELECT 1 UNION SELECT id FROM t) TABLE t")]
    [Arguments("WITH RECURSIVE t(id) USING KEY (id, min(id)) AS (SELECT 1 UNION SELECT id FROM t) TABLE t")]
    [Arguments("WITH RECURSIVE t(id) USING KEY (max(id)) AS (SELECT 1 UNION SELECT id FROM t) TABLE t")]
    [Arguments("WITH RECURSIVE t(id) USING KEY (id) AS (SELECT 1 UNION SELECT id, id + 1 FROM t) TABLE t")]
    public async Task RejectsInvalidShape(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Rejects references to recursive history outside the step.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HistoryIsLocal() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("TABLE recurring.tables", CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();

    /// <summary>Rereads the latest accumulated generation for a correlated existence test.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CorrelatedHistory(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE t(id) USING KEY (id) AS (SELECT 1 UNION ALL "
            + "SELECT d.id + 1 FROM t d WHERE d.id < 4 AND EXISTS (SELECT h.id FROM recurring.t h WHERE h.id = d.id)) TABLE t ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        const int count = 4;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[^1]["id"]).IsEqualTo(count);
    }

    /// <summary>Observes the completed reduction while raw candidates drive the next step.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ReadsPreviousReduction(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE t(id, v, previous) USING KEY (id, SUM(v)) AS ("
            + "SELECT 1, 1, 0 UNION ALL SELECT d.id, d.v + 1, h.v FROM t d JOIN recurring.t h ON h.id = d.id WHERE d.v < 4) TABLE t";
        var row = await new Database().Current.QuerySql(sql, token).SingleAsync(token);
        const decimal previous = 6M;
        const decimal total = 10M;
        await Assert.That(row["previous"]).IsEqualTo(previous);
        await Assert.That(row["v"]).IsEqualTo(total);
    }

    /// <summary>Separates two streamed scans of the same keyed definition.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task IndependentScans(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id) AS NOT MATERIALIZED "
            + "(SELECT 1, 1 UNION ALL SELECT id, v + 1 FROM t WHERE v < 3) SELECT a.v AS x, b.v AS y FROM t a JOIN t b ON a.id = b.id";
        using var reader = new CancellationTokenSource();
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(reader.Token);
        const int last = 3;
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["x"]).IsEqualTo(last);
        await Assert.That(rows[0]["y"]).IsEqualTo(last);
    }

    /// <summary>Combines null keys and retains a stable list of all contributed values.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ListPayload(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE t(id, v) USING KEY (id, list(v)) AS "
            + "(VALUES (NULL, 1), (NULL, 2) UNION ALL SELECT id, v FROM t WHERE false) TABLE t";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        var values = (IReadOnlyList<object?>)rows[0]["v"]!;
        const int two = 2;
        await Assert.That(values.Count).IsEqualTo(two);
        await Assert.That(values[1]).IsEqualTo(two);
    }
}
