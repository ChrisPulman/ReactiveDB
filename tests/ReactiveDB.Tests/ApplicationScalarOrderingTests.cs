// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invocation counts and retained values for volatile application ordering aliases.</summary>
public sealed class ApplicationScalarOrderingTests
{
    /// <summary>Number of ordering candidates.</summary>
    private const int CandidateCount = 3;

    /// <summary>Bundle version used by the fixture.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Uses each generated alias value for both sorting and output.</summary>
    /// <param name="suffix">Optional bounded ordering clause.</param>
    /// <param name="expectedRows">Number of retained results.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("", CandidateCount)]
    [Arguments(" LIMIT 1", 1)]
    public async Task OrderedAliasInvokesOncePerCandidate(string suffix, int expectedRows)
    {
        var calls = 0;
        var function = ApplicationScalarFunction.Create<int, int>("APP_counter", _ => ++calls);
        var db = new Database([new("business", BundleVersion, [function])]);
        _ = await db.ExecuteSqlAsync("LOAD business", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1), (1), (1)", CancellationToken.None);

        var rows = await db.Current.QuerySql($"SELECT app_COUNTER(id) AS v FROM t ORDER BY v{suffix}", CancellationToken.None).ToArrayAsync();

        await Assert.That(calls).IsEqualTo(CandidateCount);
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["v"]).IsEqualTo(index + 1);
        }

        await Assert.That(calls).IsEqualTo(CandidateCount);
    }
}
