// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Managed canonical normalization regression checks.</summary>
public sealed class UnicodeCanonicalTests
{
    /// <summary>Checks recursive decomposition, stable ordering, exclusions and Hangul.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Forms()
    {
        const string asciiText = "ASCII";
        foreach (var (input, nfc, nfd) in new (string, string, string)[]
        {
            (string.Empty, string.Empty, string.Empty), (asciiText, asciiText, asciiText), ("é", "é", "e\u0301"),
            ("\u212B", "Å", "A\u030A"), ("\u0344", "\u0308\u0301", "\u0308\u0301"),
            ("각", "각", "\u1100\u1161\u11A8"), ("가", "가", "\u1100\u1161"),
            ("\u1100\u1161\u11A8", "각", "\u1100\u1161\u11A8"),
            ("a\u0315\u0300", "à\u0315", "a\u0300\u0315"),
            ("a\u0315\u0300\u0301", "à\u0301\u0315", "a\u0300\u0301\u0315"),
            ("\u0315\u0300", "\u0300\u0315", "\u0300\u0315"),
            ("a\u0305\u0301", "a\u0305\u0301", "a\u0305\u0301"),
            ("😀", "😀", "😀"), ("\U0001D15E", "\U0001D157\U0001D165", "\U0001D157\U0001D165"),
        })
        {
            await Assert.That(UnicodeCanonical.Compose(input)).IsEqualTo(nfc);
            await Assert.That(UnicodeCanonical.Decompose(input)).IsEqualTo(nfd);
        }
    }

    /// <summary>Rejects null and malformed UTF-16 consistently in both forms.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => UnicodeCanonical.Compose(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => UnicodeCanonical.Decompose(null!)).Throws<ArgumentNullException>();
        foreach (var value in new[] { "\uD800", "\uDC00", "\uD800a" })
        {
            await Assert.That(() => UnicodeCanonical.Compose(value)).Throws<ArgumentException>();
            await Assert.That(() => UnicodeCanonical.Decompose(value)).Throws<ArgumentException>();
        }
    }
}
