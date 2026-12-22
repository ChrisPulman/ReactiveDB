// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks hidden arithmetic keys interleaved with direct sort terms.</summary>
public sealed class SqlSecondaryHiddenTests
{
    /// <summary>Full-sort lowering plan.</summary>
    private const string SortPlan = "scan, sort, projection";

    /// <summary>Bounded-sort lowering plan.</summary>
    private const string TopPlan = "scan, top n, projection";

    /// <summary>Order combining visible and hidden keys.</summary>
    private const string Order = " ORDER BY label, a + b DESC, priority, c - d, id";

    /// <summary>Expected complete projection.</summary>
    private const string AllRows = "id=Int32:4;\nid=Int32:3;\nid=Int32:2;\nid=Int32:1;\nid=Int32:6;\nid=Int32:7;\nid=Int32:5;\n";

    /// <summary>Expected page of the projection.</summary>
    private const string PageRows = "id=Int32:3;\nid=Int32:2;\nid=Int32:1;\n";

    /// <summary>Sorts by text, two hidden DOUBLE expressions and a direct term without leaking keys.</summary>
    /// <param name="suffix">Optional paging clause.</param>
    /// <param name="plan">Expected lowered operators.</param>
    /// <param name="expected">Visible ordered rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("", SortPlan, AllRows)]
    [Arguments(" LIMIT 3 OFFSET 1", TopPlan, PageRows)]
    public async Task MultipleHiddenKeys(string suffix, string plan, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, label TEXT, a DOUBLE, b DOUBLE, priority INTEGER, c DOUBLE, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,'a',2,1,2,3,1),(2,'a',1,2,1,5,1),"
            + "(3,'a',2,1,1,2,1),(4,'a',4,1,9,1,1),(5,'b',9,1,1,1,1),"
            + "(6,'a',1,1,1,1,1),(7,'b',9,1,1,0,1)", CancellationToken.None);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t{Order}{suffix}", plan);
        await Assert.That(result).IsEqualTo(expected);
    }
}
