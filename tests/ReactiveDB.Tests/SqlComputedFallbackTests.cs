// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks expressions outside computed scan lowering against row execution.</summary>
public sealed class SqlComputedFallbackTests
{
    /// <summary>Unsupported expression trees and query shapes preserve row semantics.</summary>
    /// <param name="sql">Query which must stay on the row engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT CAST(d AS DOUBLE) + 1 AS value FROM t")]
    [Arguments("SELECT ABS(d) AS value FROM t")]
    [Arguments("SELECT d % 1 AS value FROM t")]
    [Arguments("SELECT ABS(d) + 1 AS value FROM t")]
    [Arguments("SELECT (a + 1) + d AS value FROM t")]
    [Arguments("SELECT a + 1 AS value FROM t")]
    [Arguments("SELECT DISTINCT d + 1 AS value FROM t")]
    [Arguments("SELECT d + 1 AS value FROM t ORDER BY value")]
    [Arguments("SELECT d + 1 AS value FROM t WHERE a + 1 > 2")]
    public async Task UnsupportedComputationsUseRowEngine(string sql)
    {
        const int sampleRows = 25;
        var db = await SqlVectorizedFixture.CreateAsync(sampleRows);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length > 0).IsTrue();
    }
}
