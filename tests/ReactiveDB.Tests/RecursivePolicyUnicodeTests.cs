// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Unicode collation policies on recursive set and key comparisons.</summary>
public sealed class RecursivePolicyUnicodeTests
{
    /// <summary>Coalesces a recursive candidate with its canonically equivalent seed.</summary>
    /// <param name="policy">Text comparison policy.</param>
    /// <param name="seed">Initial text.</param>
    /// <param name="candidate">Text produced by the recursive step.</param>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("nfc", "é", "e\u0301")]
    [Arguments("noaccent", "é", "e")]
    [Arguments("nocase.noaccent", "É", "e")]
    public async Task UnionUsesUnicodePolicy(string policy, string seed, string candidate, CancellationToken token)
    {
        var sql = $"WITH RECURSIVE t(v) AS (SELECT '{seed}' COLLATE {policy} UNION SELECT '{candidate}' FROM t) SELECT v FROM t";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(seed);
    }

    /// <summary>Null and numeric key components still distinguish recursive set rows.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task UnionRetainsDistinctMixedKeys(CancellationToken token)
    {
        const int expectedRows = 4;
        const int expectedPerGroup = 2;
        const long secondKey = 2;
        const string sql = "WITH RECURSIVE t(v, n) AS ("
            + "SELECT v COLLATE nocase.noaccent, n FROM (VALUES ('É', 1), ('e', 1), ('e', 2), (NULL, 1), (NULL, 1), (NULL, 2)) s(v,n) "
            + "UNION SELECT v, n FROM t) SELECT v, n FROM t";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        var nullTexts = 0;
        var nonNullTexts = 0;
        var firstKeys = 0;
        var secondKeys = 0;
        foreach (var row in rows)
        {
            if (row["v"] is null)
            {
                nullTexts++;
            }
            else
            {
                nonNullTexts++;
            }

            var key = Convert.ToInt64(row["n"], System.Globalization.CultureInfo.InvariantCulture);
            if (key == 1)
            {
                firstKeys++;
            }
            else if (key == secondKey)
            {
                secondKeys++;
            }
        }

        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(nullTexts).IsEqualTo(expectedPerGroup);
        await Assert.That(nonNullTexts).IsEqualTo(expectedPerGroup);
        await Assert.That(firstKeys).IsEqualTo(expectedPerGroup);
        await Assert.That(secondKeys).IsEqualTo(expectedPerGroup);
    }

    /// <summary>Updates equivalent Unicode keys while retaining distinct null and numeric keys.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task KeyedRecursionUsesUnicodeAndMixedKeys(CancellationToken token)
    {
        const int expectedRows = 3;
        const int expectedTextRows = 2;
        const string sql = "WITH RECURSIVE t(v, n, payload) USING KEY (v, n) AS ("
            + "SELECT v COLLATE nocase.noaccent, n, 0 FROM (VALUES ('É', 1), ('É', 2), (NULL, 1)) s(v,n) "
            + "UNION ALL SELECT CASE WHEN v IS NULL THEN NULL ELSE 'e' END, n, payload + 1 FROM t WHERE payload < 1) "
            + "SELECT v, n, payload FROM t";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        var nullTexts = 0;
        var normalizedTexts = 0;
        var updatedPayloads = 0;
        foreach (var row in rows)
        {
            if (row["v"] is null)
            {
                nullTexts++;
            }
            else if (Equals(row["v"], "e"))
            {
                normalizedTexts++;
            }

            if (Convert.ToInt64(row["payload"], System.Globalization.CultureInfo.InvariantCulture) == 1)
            {
                updatedPayloads++;
            }
        }

        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(nullTexts).IsEqualTo(1);
        await Assert.That(normalizedTexts).IsEqualTo(expectedTextRows);
        await Assert.That(updatedPayloads).IsEqualTo(expectedRows);
    }
}
