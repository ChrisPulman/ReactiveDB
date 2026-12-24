// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks complete Porter stems for derivational suffixes and their measure boundaries.</summary>
public sealed class FullTextAnalyzerDerivationTests
{
    /// <summary>Checks derivational suffixes and measure boundaries through the complete stemmer.</summary>
    /// <param name="word">Word containing the derivational suffix.</param>
    /// <param name="expected">Final stem after all later steps.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("relational", "relat")]
    [Arguments("conditional", "condit")]
    [Arguments("valenci", "valenc")]
    [Arguments("hesitanci", "hesit")]
    [Arguments("digitizer", "digit")]
    [Arguments("conformabli", "conform")]
    [Arguments("radicalli", "radic")]
    [Arguments("differentli", "differ")]
    [Arguments("vileli", "vile")]
    [Arguments("analogousli", "analog")]
    [Arguments("vietnamization", "vietnam")]
    [Arguments("predication", "predic")]
    [Arguments("operator", "oper")]
    [Arguments("feudalism", "feudal")]
    [Arguments("decisiveness", "decis")]
    [Arguments("hopefulness", "hope")]
    [Arguments("callousness", "callous")]
    [Arguments("formaliti", "formal")]
    [Arguments("sensitiviti", "sensit")]
    [Arguments("sensibiliti", "sensibl")]
    [Arguments("triplicate", "triplic")]
    [Arguments("formative", "form")]
    [Arguments("formalize", "formal")]
    [Arguments("electriciti", "electr")]
    [Arguments("electrical", "electr")]
    [Arguments("hopeful", "hope")]
    [Arguments("goodness", "good")]
    [Arguments("revival", "reviv")]
    [Arguments("allowance", "allow")]
    [Arguments("inference", "infer")]
    [Arguments("airliner", "airlin")]
    [Arguments("gyroscopic", "gyroscop")]
    [Arguments("adjustable", "adjust")]
    [Arguments("defensible", "defens")]
    [Arguments("irritant", "irrit")]
    [Arguments("replacement", "replac")]
    [Arguments("adjustment", "adjust")]
    [Arguments("dependent", "depend")]
    [Arguments("adoption", "adopt")]
    [Arguments("homologou", "homolog")]
    [Arguments("communism", "commun")]
    [Arguments("activate", "activ")]
    [Arguments("angulariti", "angular")]
    [Arguments("homologous", "homolog")]
    [Arguments("effective", "effect")]
    [Arguments("bowdlerize", "bowdler")]
    [Arguments("aizer", "aizer")]
    [Arguments("pavilion", "pavilion")]
    [Arguments("revision", "revis")]
    [Arguments("caution", "caution")]
    public async Task DerivationAndMeasureBoundaries(string word, string expected) =>
        await Assert.That(FullTextPorter.Stem(word)).IsEqualTo(expected);
}
