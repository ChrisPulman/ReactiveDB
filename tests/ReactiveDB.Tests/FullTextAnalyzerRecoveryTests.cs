// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks analyzer options survive journal and checkpoint recovery and subsequent mutations.</summary>
public sealed class FullTextAnalyzerRecoveryTests
{
    /// <summary>Original running document.</summary>
    private const int FirstId = 1;

    /// <summary>Replacement running document.</summary>
    private const int SecondId = 2;

    /// <summary>Newly inserted running document.</summary>
    private const int ThirdId = 3;

    /// <summary>Both analyzer settings persist through either recovery route and continue to apply to writes.</summary>
    /// <param name="checkpoint">Whether to checkpoint the initial index before reopening.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AnalyzerSettingsRecoverAndMaintainIndex(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("analyzer.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE docs(id INTEGER PRIMARY KEY, body VARCHAR)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO docs VALUES (1,'the café running'), (2,'jumped')", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("PRAGMA create_fts_index('docs','id','body',stemmer='porter',stopwords='the café')", CancellationToken.None);
            if (checkpoint)
            {
                await database.CheckpointAsync(CancellationToken.None);
            }
        }

        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Matches(reopened.Current, "run", [FirstId]);
            await Matches(reopened.Current, "the", []);
            await Matches(reopened.Current, "cafe", []);
            _ = await reopened.ExecuteSqlAsync("UPDATE docs SET body='jumped' WHERE id=1", CancellationToken.None);
            _ = await reopened.ExecuteSqlAsync("UPDATE docs SET body='the café running' WHERE id=2", CancellationToken.None);
            _ = await reopened.ExecuteSqlAsync("INSERT INTO docs VALUES (3,'café runs')", CancellationToken.None);
            await Matches(reopened.Current, "run", [SecondId, ThirdId]);
            await Matches(reopened.Current, "cafe", []);
            await reopened.CheckpointAsync(CancellationToken.None);
            _ = await reopened.ExecuteSqlAsync("DELETE FROM docs WHERE id=2", CancellationToken.None);
        }

        await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Matches(recovered.Current, "running", [ThirdId]);
        await Matches(recovered.Current, "the", []);
        await Matches(recovered.Current, "café", []);
    }

    /// <summary>Checks ordered matches from the recovered SQL index.</summary>
    /// <param name="snapshot">Current durable snapshot.</param>
    /// <param name="term">Trusted test query term.</param>
    /// <param name="expected">Matching identifiers.</param>
    /// <returns>Verification completion.</returns>
    private static async Task Matches(DatabaseSnapshot snapshot, string term, int[] expected)
    {
        var rows = await snapshot.QuerySql(
            $"SELECT id FROM docs WHERE fts_main_docs.match_bm25(id, '{term}') IS NOT NULL ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }
}
