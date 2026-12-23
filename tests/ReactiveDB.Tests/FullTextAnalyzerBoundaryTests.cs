// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct Porter stemming boundaries and pooled token buffers.</summary>
public sealed class FullTextAnalyzerBoundaryTests
{
    /// <summary>Token length well beyond the stack buffer boundary.</summary>
    private const int LongLength = 8_192;

    /// <summary>Repeated pooled calls expose stale buffer state.</summary>
    private const int Repetitions = 3;

    /// <summary>Short, nonlowercase and non-ASCII tokens retain their original string reference.</summary>
    /// <param name="word">Token outside the stemming domain or unchanged within it.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("a")]
    [Arguments("by")]
    [Arguments("RUNNING")]
    [Arguments("Running")]
    [Arguments("café")]
    [Arguments("雪")]
    [Arguments("a😀ing")]
    [Arguments("a1ing")]
    [Arguments("sky")]
    [Arguments("rate")]
    [Arguments("roll")]
    public async Task UnchangedTokensKeepTheirReference(string word) =>
        await Assert.That(FullTextPorter.Stem(word)).IsSameReferenceAs(word);

    /// <summary>Repeated y consonance and final CVC, e and ll rules follow original Porter behavior.</summary>
    /// <param name="word">Lowercase ASCII token.</param>
    /// <param name="expected">Expected final stem.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("yyyed", "yy")]
    [Arguments("yyyyed", "yyyi")]
    [Arguments("ayying", "ayi")]
    [Arguments("byying", "by")]
    [Arguments("yyy", "yyi")]
    [Arguments("yyyy", "yyyi")]
    [Arguments("hoping", "hope")]
    [Arguments("filing", "file")]
    [Arguments("snowing", "snow")]
    [Arguments("boxing", "box")]
    [Arguments("cease", "ceas")]
    [Arguments("probate", "probat")]
    [Arguments("controll", "control")]
    public async Task FinalStageBoundaryVectors(string word, string expected) =>
        await Assert.That(FullTextPorter.Stem(word)).IsEqualTo(expected);

    /// <summary>Very long tokens use independent pooled buffers and preserve unchanged references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongTokensDoNotLeakPooledState()
    {
        var prefix = new string('a', LongLength);
        var inflected = $"{prefix}ing";
        var unchanged = new string('z', LongLength);
        for (var pass = 0; pass < Repetitions; pass++)
        {
            await Assert.That(FullTextPorter.Stem(inflected)).IsEqualTo(prefix);
            await Assert.That(FullTextPorter.Stem(unchanged)).IsSameReferenceAs(unchanged);
            await Assert.That(FullTextPorter.Stem("hoping")).IsEqualTo("hope");
        }
    }
}
