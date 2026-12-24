// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eager full-text analyzer command option parsing.</summary>
public sealed class FullTextAnalyzerCommandTests
{
    /// <summary>Create command prefix.</summary>
    private const string Prefix = "PRAGMA create_fts_index('docs','id','body'";

    /// <summary>Default analyzer options retain existing behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultsRemainUnstemmedWithoutStopwords()
    {
        var command = SqlFtsCommand.Parse($"{Prefix})")!;
        await Assert.That(command.Definition!.Porter).IsFalse();
        await Assert.That(command.Definition.Stopwords).IsNull();
        await Assert.That(command.Definition.Lower).IsTrue();
        await Assert.That(command.Definition.Strip).IsTrue();
        await Assert.That(command.Overwrite).IsFalse();
    }

    /// <summary>Analyzer options compose with existing flags in either order and ignore option case.</summary>
    /// <param name="options">Option list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("stemmer='porter',stopwords='the a café',lower=false,strip_accents=false,overwrite=true")]
    [Arguments("OVERWRITE=1,STRIP_ACCENTS=0,LOWER=0,STOPWORDS='the a café',STEMMER='PoRtEr'")]
    public async Task AnalyzerOptionsComposeWithExistingFlags(string options)
    {
        var command = SqlFtsCommand.Parse($"{Prefix},{options})")!;
        var definition = command.Definition!;
        await Assert.That(definition.Porter).IsTrue();
        await Assert.That(string.Join(' ', definition.Stopwords!)).IsEqualTo("the a café");
        await Assert.That(definition.Lower).IsFalse();
        await Assert.That(definition.Strip).IsFalse();
        await Assert.That(command.Overwrite).IsTrue();
    }

    /// <summary>Explicit empty stopwords and disabled stemming are valid options.</summary>
    /// <param name="stopwords">Quoted stopword payload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("none")]
    [Arguments("")]
    public async Task ExplicitNoneOptions(string stopwords)
    {
        var command = SqlFtsCommand.Parse($"{Prefix},stemmer='NONE',stopwords='{stopwords}')")!;
        await Assert.That(command.Definition!.Porter).IsFalse();
        await Assert.That(command.Definition.Stopwords).IsNull();
    }

    /// <summary>Malformed values, duplicate options and misplaced fields fail eagerly.</summary>
    /// <param name="options">Invalid option syntax.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("stemmer='unknown'")]
    [Arguments("stemmer=porter")]
    [Arguments("stemmer=true")]
    [Arguments("stemmer='porter',STEMMER='none'")]
    [Arguments("stopwords='a',STOPWORDS='b'")]
    [Arguments("stopwords=none")]
    [Arguments("stopwords='a,b'")]
    [Arguments("stopwords='a(b)'")]
    [Arguments("stopwords='can''t'")]
    [Arguments("stopwords='a-b'")]
    [Arguments("stopwords='\u0301a'")]
    [Arguments("stemmer='none','other'")]
    public async Task InvalidAnalyzerOptionsAreRejected(string options) =>
        await Assert.That(() => SqlFtsCommand.Parse($"{Prefix},{options})")).Throws<FormatException>();
}
