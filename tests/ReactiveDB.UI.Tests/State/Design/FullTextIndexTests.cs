// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Tests.State.Design;

/// <summary>Verifies that the options of a word search have the promised effect.</summary>
public sealed class FullTextIndexTests
{
    /// <summary>Table with text.</summary>
    private static readonly CatalogItem Notes = new(CatalogKind.Table, "notes");

    /// <summary>Verifies each option with a word that finds rows only with it, or only without it.</summary>
    /// <param name="option">Option that is chosen, or nothing.</param>
    /// <param name="ignored">Words that are ignored.</param>
    /// <param name="word">Word to find.</param>
    /// <param name="expected">Keys of the rows.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("", "", "run", "")]
    [Arguments("forms", "", "run", "1,2")]
    [Arguments("", "", "the", "1,3")]
    [Arguments("", "the, a; don't", "the", "")]
    [Arguments("", "the, a; don't", "stop", "2")]
    [Arguments("", "café", "cafe", "")]
    [Arguments("case", "", "the", "1")]
    [Arguments("accents", "", "cafe", "")]
    public async Task OptionsChangeWhatIsFound(string option, string ignored, string word, string expected)
    {
        var options = new FullTextOptions(option is "case", option is "accents", option is "forms", ignored);
        await using var session = new NativeSession(NativeStore.CreateMemory(null), "memory", "memory");
        _ = await session.ExecuteAsync(
            """
            CREATE TABLE notes(id INTEGER PRIMARY KEY, body VARCHAR);
            INSERT INTO notes VALUES (1, 'The cats are running to the café'), (2, 'A cat runs. Don''t stop'), (3, 'THE END');
            """,
            CancellationToken.None);
        _ = await session.ExecuteAsync(FullTextIndex.Create(Notes, "id", ["body"], options).Sql, CancellationToken.None);
        var found = $"SELECT COALESCE(string_agg(CAST(id AS VARCHAR), ',' ORDER BY id), '') FROM ({FullTextIndex.Search(Notes, "id", word)}) AS rows_with_word";
        await Assert.That(await DesignSource.ValueAsync(session, found)).IsEqualTo(expected);
    }
}
