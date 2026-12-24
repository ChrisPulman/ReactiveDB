// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Porter inflection through the complete stemming pipeline.</summary>
public sealed class FullTextAnalyzerInflectionTests
{
    /// <summary>Applies plural, past-tense, participle and terminal-y rules with their original conditions.</summary>
    /// <param name="word">Lowercase source word.</param>
    /// <param name="expected">Expected final stem.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("caresses", "caress")]
    [Arguments("ponies", "poni")]
    [Arguments("ties", "ti")]
    [Arguments("skies", "ski")]
    [Arguments("caress", "caress")]
    [Arguments("cats", "cat")]
    [Arguments("feed", "feed")]
    [Arguments("seed", "seed")]
    [Arguments("agreed", "agre")]
    [Arguments("plastered", "plaster")]
    [Arguments("bled", "bled")]
    [Arguments("motoring", "motor")]
    [Arguments("sing", "sing")]
    [Arguments("conflated", "conflat")]
    [Arguments("troubled", "troubl")]
    [Arguments("sized", "size")]
    [Arguments("hopping", "hop")]
    [Arguments("tanned", "tan")]
    [Arguments("falling", "fall")]
    [Arguments("hissing", "hiss")]
    [Arguments("fizzed", "fizz")]
    [Arguments("filing", "file")]
    [Arguments("hoped", "hope")]
    [Arguments("happy", "happi")]
    [Arguments("boy", "boi")]
    [Arguments("sky", "sky")]
    [Arguments("cry", "cry")]
    [Arguments("by", "by")]
    [Arguments("y", "y")]
    public async Task Stem_InflectionCases(string word, string expected) =>
        await Assert.That(FullTextPorter.Stem(word)).IsEqualTo(expected);
}
