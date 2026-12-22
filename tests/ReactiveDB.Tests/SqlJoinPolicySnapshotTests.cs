// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks persisted view collation at join boundaries.</summary>
public sealed class SqlJoinPolicySnapshotTests
{
    /// <summary>Persisted view with original text and comparison policy.</summary>
    private const string View = "CREATE VIEW folded AS SELECT v COLLATE NOCASE AS k, tick FROM (VALUES ('MiXeD', 2)) t(v,tick)";

    /// <summary>Equality join over the persisted view.</summary>
    private const string Equality = "SELECT f.k AS original FROM folded f JOIN (VALUES ('mixed')) r(k) ON f.k = r.k";

    /// <summary>Nearest-time join partitions using the persisted comparison policy.</summary>
    private const string AsOf = "SELECT f.k AS original FROM folded f ASOF JOIN (VALUES ('mixed', 1), ('other', 2)) r(k,tick) ON f.k = r.k AND f.tick >= r.tick";

    /// <summary>Original spelling retained by the projection.</summary>
    private const string Original = "MiXeD";

    /// <summary>Checks matching and original spelling before and after checkpoint recovery.</summary>
    /// <param name="sql">Join query.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(Equality)]
    [Arguments(AsOf)]
    public async Task CollatedView_CheckpointReopen_PreservesJoinPolicy(string sql)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "joins.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync(View, token);
                var row = await file.Current.QuerySql(sql, token).SingleAsync(token);
                await Assert.That(row["original"]).IsEqualTo(Original);
                await file.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            var recovered = await reopened.Current.QuerySql(sql, token).SingleAsync(token);
            await Assert.That(recovered["original"]).IsEqualTo(Original);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
