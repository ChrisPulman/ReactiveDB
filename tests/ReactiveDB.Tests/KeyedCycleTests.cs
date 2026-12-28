// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises keyed members of mutually recursive components.</summary>
public sealed class KeyedCycleTests
{
    /// <summary>Second generation value.</summary>
    private const int Two = 2;

    /// <summary>Final value of the bounded generations.</summary>
    private const int Three = 3;

    /// <summary>Number of rows after unchanged candidates are removed.</summary>
    private const long ThreeRows = 3;

    /// <summary>Number of rows produced by raw duplicate propagation.</summary>
    private const long Five = 5;

    /// <summary>Returns the final keyed states for both members, including on replay.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task TwoKeyedMembers(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 3), "
            + "b(id, v) USING KEY (id) AS (SELECT 1, 0 UNION SELECT id, v + 1 FROM a WHERE v < 3) "
            + "SELECT a.id AS id, a.v AS av, b.v AS bv FROM a JOIN b ON a.id = b.id";
        await GroupingAssertions.CheckAsync(sql, [[1, Three, Three]], token);
    }

    /// <summary>Combines a keyed member with an unkeyed member that retains every generation.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task MixedKeyedAndUnkeyed(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 3), "
            + "b(id, v) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM a WHERE v < 3) "
            + "SELECT v FROM b ORDER BY v";
        await GroupingAssertions.CheckAsync(sql, [[0], [1], [Two], [Three]], token);
    }

    /// <summary>Stops forwarding unchanged keyed rows under UNION.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task UnionForwardsOnlyChanges(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION SELECT id, v FROM b), "
            + "b(id, v) AS (VALUES (1, 0), (1, 0) UNION ALL SELECT id, v FROM a) SELECT COUNT(*) AS n FROM b";
        await GroupingAssertions.CheckAsync(sql, [[ThreeRows]], token);
    }

    /// <summary>Forwards duplicate raw candidates under UNION ALL.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task UnionAllForwardsRawRows(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 2), "
            + "b(id, v) AS (VALUES (1, 0), (1, 0) UNION ALL SELECT id, v + 1 FROM a WHERE v < 2) SELECT COUNT(*) AS n FROM b";
        await GroupingAssertions.CheckAsync(sql, [[Five]], token);
    }

    /// <summary>Provides the same prior accumulated snapshot to every step in a generation.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RecurringReadsPreviousSnapshot(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL "
            + "SELECT d.id, h.v + 1 FROM b d JOIN recurring.a h ON d.id = h.id WHERE h.v < 2), "
            + "b(id, v) USING KEY (id) AS (SELECT 1, 10 UNION ALL "
            + "SELECT d.id, h.v + 1 FROM a d JOIN recurring.a h ON d.id = h.id WHERE h.v < 2) "
            + "SELECT a.v AS av, b.v AS bv FROM a JOIN b ON a.id = b.id";
        await GroupingAssertions.CheckAsync(sql, [[Two, Two]], token);
    }

    /// <summary>Reduces competing candidates before propagating a change across the cycle.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task MinimumConverges(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id, MIN(v)) AS (SELECT 1, 3 UNION SELECT id, v FROM b), "
            + "b(id, v) AS (VALUES (1, 1), (1, 2) UNION ALL SELECT id, v FROM a) SELECT id, v FROM a";
        await GroupingAssertions.CheckAsync(sql, [[1, 1]], token);
    }

    /// <summary>Allows an ordinary member to read accumulated keys from another member.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task MixedHistory(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS (SELECT 1, 0 UNION SELECT id, v FROM b), "
            + "b(id, v) AS (SELECT 1, 0 UNION SELECT id, v + 1 FROM recurring.a WHERE v < 2) SELECT id, v FROM a";
        await GroupingAssertions.CheckAsync(sql, [[1, Two]], token);
    }

    /// <summary>Supports an explicit nonmaterialized keyed member.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task NotMaterialized(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS NOT MATERIALIZED (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM b WHERE v < 3), "
            + "b(id, v) AS (SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM a WHERE v < 3) "
            + "SELECT x.id AS id, x.v AS xv, y.v AS yv FROM a x JOIN a y ON x.id = y.id";
        await GroupingAssertions.CheckAsync(sql, [[1, Three, Three]], token);
    }
}
