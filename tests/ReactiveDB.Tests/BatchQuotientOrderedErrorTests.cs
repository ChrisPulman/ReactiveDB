// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quotient failures in hidden ordering keys before paging and after filtering.</summary>
public sealed class BatchQuotientOrderedErrorTests
{
    /// <summary>Serialized overflow from the row and batch execution paths.</summary>
    private const string OverflowResult = "!OverflowException";

    /// <summary>Expected visible row after the invalid candidate is filtered out.</summary>
    private const string SafeResult = "id=Int32:1;\n";

    /// <summary>Checks that every ordering candidate is evaluated even outside the selected limit.</summary>
    /// <param name="type">Signed column declaration.</param>
    /// <param name="minimum">Smallest value of that signed type.</param>
    /// <param name="ordering">Hidden primary or secondary arithmetic ordering expression.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("INTEGER", "-2147483648", "value // -1 DESC")]
    [Arguments("BIGINT", "-9223372036854775808", "value // -1 DESC")]
    [Arguments("INTEGER", "-2147483648", "id, value // -1")]
    [Arguments("BIGINT", "-9223372036854775808", "id, value // -1")]
    public async Task HiddenOrderingEvaluatesInvalidCandidateBeforeLimit(string type, string minimum, string ordering)
    {
        var db = await CreateAsync(type, minimum);
        var sql = $"SELECT id FROM t ORDER BY {ordering} LIMIT 1";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, top n, projection");

        await Assert.That(result).IsEqualTo(OverflowResult);
    }

    /// <summary>Checks that filtering removes the invalid row before hidden keys are evaluated.</summary>
    /// <param name="type">Signed column declaration.</param>
    /// <param name="minimum">Smallest value of that signed type.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("INTEGER", "-2147483648")]
    [Arguments("BIGINT", "-9223372036854775808")]
    public async Task FilteredInvalidCandidateDoesNotEvaluateHiddenKey(string type, string minimum)
    {
        const string sql = "SELECT id FROM t WHERE id = 1 ORDER BY value // -1, id LIMIT 1";
        var db = await CreateAsync(type, minimum);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, filter, top n, projection");

        await Assert.That(result).IsEqualTo(SafeResult);
    }

    /// <summary>Creates a safe selected row and a later invalid ordering candidate.</summary>
    /// <param name="type">Signed column declaration.</param>
    /// <param name="minimum">Smallest value of that signed type.</param>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync(string type, string minimum)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (id INTEGER, value {type})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t VALUES (1, 1), (2, {minimum})", CancellationToken.None);
        return db;
    }
}
