// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks persisted analyzer settings and legacy definition compatibility.</summary>
public sealed class FullTextAnalyzerStorageTests
{
    /// <summary>Table schema shared by storage checks.</summary>
    private const string Declaration = "id INTEGER PRIMARY KEY, body VARCHAR";

    /// <summary>Legacy properties common to both definition versions.</summary>
    private const string Properties = "\"key\":\"id\",\"fields\":[\"body\"],\"version\":1,\"lower\":true,\"strip\":false";

    /// <summary>Round trips each combination and keeps default definitions in the legacy format.</summary>
    /// <param name="porter">Whether stemming is enabled.</param>
    /// <param name="stops">Whether stopwords are configured.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task SettingsRoundTrip(bool porter, bool stops)
    {
        string[]? words = stops ? ["the", "café"] : null;
        var definition = new SqlFtsDefinition("id", ["body"], FullTextTokenizer.CurrentVersion, true, false, porter, words);
        await using var stream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(stream))
        {
            SqlFtsStorage.Write(writer, definition);
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        var root = document.RootElement;
        const int modern = 2;
        await Assert.That(root.GetProperty("$fts").GetInt32()).IsEqualTo(porter || stops ? modern : 1);
        var read = SqlFtsStorage.Read(root, new(Declaration));
        await Assert.That(read.Porter).IsEqualTo(porter);
        var tokens = read.Tokenizer().Tokenize("running the", CancellationToken.None);
        await Assert.That(tokens[0].Text).IsEqualTo(porter ? "run" : "running");
        await Assert.That(tokens.Count).IsEqualTo(stops ? 1 : modern);
        if (stops)
        {
            await Assert.That(read.Stopwords).IsEquivalentTo(words!);
        }

        if (!porter && !stops)
        {
            await Assert.That(root.GetRawText()).IsEqualTo($"{{\"$fts\":1,{Properties}}}");
        }
    }

    /// <summary>Rejects missing, duplicated, mistyped and invalid analyzer settings.</summary>
    /// <param name="settings">Malformed additional JSON properties.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("\"porter\":true")]
    [Arguments("\"stopwords\":[]")]
    [Arguments("\"porter\":1,\"stopwords\":[]")]
    [Arguments("\"porter\":false,\"stopwords\":null")]
    [Arguments("\"porter\":false,\"stopwords\":\"the\"")]
    [Arguments("\"porter\":false,\"stopwords\":[1]")]
    [Arguments("\"porter\":false,\"stopwords\":[\"bad-word\"]")]
    [Arguments("\"porter\":false,\"stopwords\":[\"two words\"]")]
    [Arguments("\"porter\":false,\"stopwords\":[],\"porter\":true")]
    [Arguments("\"porter\":false,\"stopwords\":[],\"stopwords\":[]")]
    [Arguments("\"porter\":false,\"stopwords\":[],\"unknown\":true")]
    public async Task MalformedSettingsAreRejected(string settings)
    {
        using var document = JsonDocument.Parse($"{{\"$fts\":2,{Properties},{settings}}}");
        var layout = new SqlLayout(Declaration);
        await Assert.That(() => SqlFtsStorage.Read(document.RootElement, layout)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid tags and analyzer properties in legacy definitions.</summary>
    /// <param name="json">Malformed stored definition.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("{}")]
    [Arguments("""{"$fts":3}""")]
    [Arguments("""{"$fts":"1"}""")]
    [Arguments("""{"$fts":1.5}""")]
    [Arguments("""{"$fts":1,"porter":false}""")]
    [Arguments("""{"$fts":1,"stopwords":[]}""")]
    public async Task RejectInvalidEnvelope(string json)
    {
        using var document = JsonDocument.Parse(json);
        var layout = new SqlLayout(Declaration);
        await Assert.That(() => SqlFtsStorage.Read(document.RootElement, layout)).Throws<InvalidDataException>();
    }
}
