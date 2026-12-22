// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares function and operator forms of batch arithmetic.</summary>
public sealed class BatchQuotientFunctionTests
{
    /// <summary>Checks numeric function arguments and computed sort terms.</summary>
    /// <param name="projection">Projection and ordering clauses.</param>
    /// <param name="plan">Expected lowered operators.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("DIVIDE(a,k) AS x, MOD(a,k) AS y FROM t", "scan, computed projection")]
    [Arguments("MOD(DIVIDE(b,k),a) AS x, DIVIDE(MOD(d,k),b) AS y FROM t", "scan, computed projection")]
    [Arguments("a FROM t ORDER BY MOD(a,k), DIVIDE(b,k) LIMIT 32", "scan, top n, projection")]
    [Arguments("MOD(a,k) AS x FROM t ORDER BY x, DIVIDE(d,k) LIMIT 32", "scan, top n, computed projection")]
    public async Task OrderedAndNestedFunctions(string projection, string plan)
    {
        const int count = 4099;
        var db = await SqlVectorizedFixture.CreateAsync(count);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {projection}", plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length > 0).IsTrue();
    }
}
