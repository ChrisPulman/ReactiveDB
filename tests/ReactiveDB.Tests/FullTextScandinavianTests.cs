// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks pinned Scandinavian suffix algorithms and persisted analyzer identity.</summary>
public sealed class FullTextScandinavianTests
{
    /// <summary>Swedish analyzer identity.</summary>
    private const string Swedish = "swedish";

    /// <summary>Norwegian analyzer identity.</summary>
    private const string Norwegian = "norwegian";

    /// <summary>Durable test schema.</summary>
    private const string Declaration = "id INTEGER PRIMARY KEY, body VARCHAR";

    /// <summary>Swedish reference root.</summary>
    private const string SwedishRoot = "jaktkarl";

    /// <summary>Norwegian reference root.</summary>
    private const string NorwegianRoot = "havnedistrikt";

    /// <summary>Swedish inflected form.</summary>
    private const string SwedishInflected = "jaktkarlarne";

    /// <summary>Published Snowball vocabulary and boundary cases exercise each algorithm step.</summary>
    /// <param name="language">Algorithm.</param>
    /// <param name="word">Input.</param>
    /// <param name="expected">Stem.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Swedish, SwedishInflected, SwedishRoot)]
    [Arguments(Swedish, "friskt", "frisk")]
    [Arguments(Swedish, "klocklikt", "klocklik")]
    [Arguments(Swedish, "hopplöst", "hopplös")]
    [Arguments(Swedish, "hoppfullt", "hoppfull")]
    [Arguments(Swedish, "rolig", "rol")]
    [Arguments(Swedish, "jaktens", "jakt")]
    [Arguments(Swedish, "kaos", "kaos")]
    [Arguments(Swedish, "xyzs", "xyzs")]
    [Arguments(Swedish, "abs", "abs")]
    [Arguments(Swedish, "aa", "aa")]
    [Arguments(Swedish, "", "")]
    [Arguments(Swedish, "RUNNING", "RUNNING")]
    [Arguments(Swedish, "café", "café")]
    [Arguments(Swedish, "åäö", "åäö")]
    [Arguments(Norwegian, "havnedistriktene", NorwegianRoot)]
    [Arguments(Norwegian, "opningsbalansen", "opningsbalans")]
    [Arguments(Norwegian, "operativt", "operativ")]
    [Arguments(Norwegian, "opparbeidelse", "opparbeid")]
    [Arguments(Norwegian, "havnemessig", "havnemess")]
    [Arguments(Norwegian, "arbeidert", "arbeider")]
    [Arguments(Norwegian, "arbeiderte", "arbeider")]
    [Arguments(Norwegian, "parks", "park")]
    [Arguments(Norwegian, "taks", "taks")]
    [Arguments(Norwegian, "bils", "bil")]
    [Arguments(Norwegian, "bars", "bar")]
    [Arguments(Norwegian, "aaas", "aaas")]
    [Arguments(Norwegian, "æøå", "æøå")]
    public async Task PublishedVocabulary(string language, string word, string expected) =>
        await Assert.That(FullTextScandinavian.Stem(word, language)).IsEqualTo(expected);

    /// <summary>Language identity round trips and generated SQL preserves the selection.</summary>
    /// <param name="language">Selected language.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Swedish)]
    [Arguments(Norwegian)]
    public async Task DefinitionRoundTrip(string language)
    {
        var command = SqlFtsCommand.Parse($"PRAGMA create_fts_index('docs','id','body',stemmer='{language.ToUpperInvariant()}',strip_accents=0)")!;
        var definition = command.Definition!;
        await Assert.That(definition.Language).IsEqualTo(language);
        await Assert.That(SqlFtsCommand.Parse(definition.Statement("docs"))!.Definition!.Language).IsEqualTo(language);
        await using var stream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(stream))
        {
            SqlFtsStorage.Write(writer, definition);
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        var recovered = SqlFtsStorage.Read(document.RootElement, new(Declaration));
        await Assert.That(recovered.Language).IsEqualTo(language);
        var tokenizer = recovered.Tokenizer();
        var text = language == Swedish ? "JAKTKARLARNE" : "HAVNEDISTRIKTENE";
        await Assert.That(tokenizer.Tokenize(text, CancellationToken.None)[0].Text).IsEqualTo(language == Swedish ? SwedishRoot : NorwegianRoot);
    }

    /// <summary>Unknown versions and identities cannot silently use an unrelated analyzer.</summary>
    /// <param name="settings">Invalid analyzer metadata.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("\"stemmer\":\"french\",\"stemmerVersion\":1")]
    [Arguments("\"stemmer\":1,\"stemmerVersion\":1")]
    [Arguments("\"stemmer\":\"swedish\",\"stemmerVersion\":0")]
    [Arguments("\"stemmer\":\"swedish\",\"stemmerVersion\":-1")]
    [Arguments("\"stemmer\":\"swedish\",\"stemmerVersion\":999999999999999999")]
    [Arguments("\"stemmer\":\"swedish\",\"stemmerVersion\":\"1\"")]
    [Arguments("\"stemmer\":\"swedish\"")]
    public async Task RejectsUnknownMetadata(string settings)
    {
        using var document = JsonDocument.Parse($$"""
            {"$fts":3,"key":"id","fields":["body"],"version":1,"lower":true,"strip":false,
             "porter":false,"stopwords":[],{{settings}}}
            """);
        await Assert.That(() => SqlFtsStorage.Read(document.RootElement, new(Declaration))).Throws<InvalidDataException>();
    }

    /// <summary>Stored analyzers cannot request both English and a Scandinavian algorithm.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsConflictingAnalyzers()
    {
        using var document = JsonDocument.Parse("""
            {"$fts":3,"key":"id","fields":["body"],"version":1,"lower":true,"strip":false,
             "porter":true,"stopwords":[],"stemmer":"swedish","stemmerVersion":1}
            """);
        await Assert.That(() => SqlFtsStorage.Read(document.RootElement, new(Declaration))).Throws<InvalidDataException>();
    }

    /// <summary>Stopwords share language stemming and retain source token positions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LanguageStopwordsAndLocations()
    {
        const int position = 2;
        const int length = 6;
        const int offset = 24;
        var tokenizer = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, true, false, [SwedishInflected], language: Swedish);
        var tokens = tokenizer.Tokenize("JAKTKARLAR jaktkarlarne blomma", CancellationToken.None);
        await Assert.That(tokens.Count).IsEqualTo(1);
        await Assert.That(tokens[0]).IsEqualTo(new("blomm", offset, length, position));
    }

    /// <summary>A recognized language from another algorithm revision rebuilds using the installed analyzer.</summary>
    /// <param name="language">Selected analyzer.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Swedish)]
    [Arguments(Norwegian)]
    public async Task RevisionMismatchRebuilds(string language)
    {
        const int otherRevision = 999;
        const double saturation = 1.2;
        const double normalization = 0.75;
        var stored = $$"""
            {"$fts":3,"key":"id","fields":["body"],"version":1,"lower":true,"strip":false,
             "porter":false,"stopwords":[],"stemmer":"{{language}}","stemmerVersion":{{otherRevision}}}
            """;
        using var document = JsonDocument.Parse(stored);
        var recovered = SqlFtsStorage.Read(document.RootElement, new(Declaration));
        var text = language == Swedish ? SwedishInflected : "havnedistriktene";
        var root = language == Swedish ? SwedishRoot : NorwegianRoot;
        var rebuilt = new FullTextExpressionIndex([new KeyValuePair<object, string>(1, text)], recovered.Tokenizer(), CancellationToken.None);
        var results = rebuilt.Search(FullTextQueryParser.Parse(root, CancellationToken.None), saturation, normalization, CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Key).IsEqualTo(1);
        await using var stream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(stream))
        {
            SqlFtsStorage.Write(writer, recovered);
        }

        using var rewritten = JsonDocument.Parse(stream.ToArray());
        await Assert.That(rewritten.RootElement.GetProperty("stemmerVersion").GetInt32()).IsEqualTo(1);
    }

    /// <summary>Seeded indexed searches equal independent vocabulary membership before and after recovery.</summary>
    /// <param name="language">Selected language.</param>
    /// <param name="checkpoint">Whether recovery starts from a checkpoint.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Swedish, false)]
    [Arguments(Swedish, true)]
    [Arguments(Norwegian, false)]
    [Arguments(Norwegian, true)]
    public async Task SeededSearchAndRecovery(string language, bool checkpoint)
    {
        const uint seed = 1977;
        const uint multiplier = 1_664_525;
        const uint increment = 1_013_904_223;
        const int documentCount = 40;
        string[] terms = language == Swedish ? [SwedishRoot, "jaktkarlar", SwedishInflected, "blomma"] : [NorwegianRoot, "havnedistriktene", "havnedistrikter", "blomst"];
        var state = seed;
        var expected = new List<int>();
        using var root = new TransferRoot();
        var path = root.Combine("scandinavian.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE docs(id INTEGER PRIMARY KEY, body VARCHAR)", CancellationToken.None);
            for (var id = 0; id < documentCount; id++)
            {
                state = unchecked((state * multiplier) + increment);
                var selected = (int)(state % (uint)terms.Length);
                if (selected != terms.Length - 1)
                {
                    expected.Add(id);
                }

                _ = await database.ExecuteSqlAsync($"INSERT INTO docs VALUES({id},'{terms[selected]}')", CancellationToken.None);
            }

            _ = await database.ExecuteSqlAsync($"PRAGMA create_fts_index('docs','id','body',stemmer='{language}',strip_accents=0)", CancellationToken.None);
            await Matches(database.Current, terms[0], expected);
            if (checkpoint)
            {
                await database.CheckpointAsync(CancellationToken.None);
            }
        }

        await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Matches(recovered.Current, terms[0], expected);
        _ = await recovered.ExecuteSqlAsync("UPDATE docs SET body='other' WHERE id=0", CancellationToken.None);
        _ = expected.Remove(0);
        await Matches(recovered.Current, terms[0], expected);
    }

    /// <summary>Checks exact ordered membership without using analyzer output as the expected result.</summary>
    /// <param name="snapshot">Captured database.</param>
    /// <param name="term">Fixture vocabulary root.</param>
    /// <param name="expected">Independent membership.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task Matches(DatabaseSnapshot snapshot, string term, List<int> expected)
    {
        var rows = await snapshot.QuerySql($"SELECT id FROM docs WHERE fts_main_docs.match_bm25(id,'{term}') IS NOT NULL ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Count);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index]);
        }
    }
}
