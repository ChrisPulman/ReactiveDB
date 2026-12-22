// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that cached casts respect the current big integer digit limit.</summary>
public sealed class BigLimitCacheTests
{
    /// <summary>Allowed digits.</summary>
    private const int AllowedDigits = 6;

    /// <summary>Pair count.</summary>
    private const int PairCount = 2;

    /// <summary>Restricted digits.</summary>
    private const int RestrictedDigits = 5;

    /// <summary>Triple count.</summary>
    private const int TripleCount = 3;

    /// <summary>Reevaluates identical constant projections when the digit limit changes.</summary>
    /// <param name="throughView">Whether to query a stored view definition.</param>
    /// <param name="startRestricted">Whether the first execution rejects the value.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CachedConstantUsesCurrentLimit(bool throughView, bool startRestricted)
    {
        const string projection = "SELECT TRY_CAST('123456' AS BIGNUM)::TEXT AS result";
        var db = new Database();
        var token = CancellationToken.None;
        if (throughView)
        {
            _ = await db.ExecuteSqlAsync($"CREATE VIEW limited_number AS {projection}", token);
        }

        var sql = throughView ? "SELECT result FROM limited_number" : projection;
        for (var transition = 0; transition < TripleCount; transition++)
        {
            var restricted = (transition % PairCount == 0) == startRestricted;
            _ = await db.ExecuteSqlAsync($"SET bignum_max_digits = {(restricted ? RestrictedDigits : AllowedDigits)}", token);
            for (var repeat = 0; repeat < PairCount; repeat++)
            {
                var row = await db.Current.QuerySql(sql, token).SingleAsync();
                if (restricted)
                {
                    await Assert.That(row["result"]).IsNull();
                }
                else
                {
                    await Assert.That(row["result"]).IsEqualTo("123456");
                }
            }
        }
    }
}
