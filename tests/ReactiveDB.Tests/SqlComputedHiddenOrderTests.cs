// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic sort expressions outside the visible output.</summary>
public sealed class SqlComputedHiddenOrderTests
{
    /// <summary>Scopes without scalar expression binding reject arithmetic and malformed terms.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnboundTerms()
    {
        await Assert.That(static () => SqlOrder.Bind("id + 2", ["id"])).Throws<FormatException>();
        await Assert.That(static () => SqlOrder.Bind("id ASC DESC", ["id"], arithmetic: true)).Throws<FormatException>();
    }

    /// <summary>Orders on raw expressions without exposing the temporary calculation.</summary>
    /// <param name="sql">Ordered projection.</param>
    /// <param name="plan">Expected operators.</param>
    /// <param name="expected">Serialized output.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT id FROM t ORDER BY 3 * d DESC NULLS FIRST, id", "scan, sort, projection", "id=Int32:2;\nid=Int32:3;\nid=Int32:1;\n")]
    [Arguments("SELECT id FROM t WHERE id > 0 ORDER BY (d + 2) / id LIMIT 1", "scan, filter, top n, projection", "id=Int32:3;\n")]
    [Arguments("SELECT id / 2 AS half FROM t ORDER BY d * id LIMIT 1", "scan, top n, computed projection", "half=Double:0.5;\n")]
    public async Task HiddenKeys(string sql, string plan, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 2), (2, NULL), (3, 4)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result).IsEqualTo(expected);
    }
}
