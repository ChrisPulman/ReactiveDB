// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks that comparison, equality, hashing and sort keys use one order, and that the order is pinned.</summary>
public sealed class LocaleCollationAgreementTests
{
    /// <summary>Hash of the embedded table; a change needs a new data version so that persisted orderings are rebuilt.</summary>
    private const string DataHash = "2E34335E635AA996988CC451737572898AD6B369768E84F8ACFC679C68D66FE1";

    /// <summary>Text fragments that interact with tailorings, normalization and surrogates.</summary>
    private static readonly string[] Fragments =
    [
        "a", "A", "aa", "å", "\u030A", "\u0323", "\u0301", "c", "h", "Ch", "č", "I", "ı", "i", "İ", "\u0307", "ö", "Ø", "þ", "l", "·", "ß", "ﬁ", "Ａ",
        "\uD800", "\uDC00", "\U0001F600", "\U0001D400", "א", "あ", "中", "각", "\0", " ", "-", "7", "\uFFFF", "\u0486", "\U000E0100", "ʒ",
    ];

    /// <summary>Compares generated texts in every way for each locale.</summary>
    /// <param name="name">Collation name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("root")]
    [Arguments("sv.nocase")]
    [Arguments("da")]
    [Arguments("da.noaccent")]
    [Arguments("nb.primary")]
    [Arguments("fi")]
    [Arguments("pl.noaccent")]
    [Arguments("cs")]
    [Arguments("tr")]
    public async Task Corpus(string name)
    {
        const int count = 160;
        var policy = SqlCollation.Parse(name);
        var texts = Texts(count);
        var keys = Array.ConvertAll(texts, policy.SortKey);
        var failures = new List<string>();
        for (var left = 0; left < count; left++)
        {
            for (var right = 0; right < count; right++)
            {
                var order = Math.Sign(policy.Compare(texts[left], texts[right]));
                var consistent = order == Math.Sign(keys[left].AsSpan().SequenceCompareTo(keys[right]))
                    && order == -Math.Sign(policy.Compare(texts[right], texts[left]))
                    && policy.Equals(texts[left], texts[right]) == (order == 0)
                    && (order != 0 || policy.GetHashCode(texts[left]) == policy.GetHashCode(texts[right]));
                if (!consistent)
                {
                    failures.Add($"{left}:{right}");
                }
            }
        }

        await Assert.That(failures).IsEmpty();
    }

    /// <summary>Handles texts longer than the stack storage.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LongText()
    {
        const int length = 5000;
        var policy = SqlCollation.Parse("da");
        var text = new string('å', length);
        var longer = $"{text}a";
        await Assert.That(policy.Compare(text, longer)).IsLessThan(0);
        await Assert.That(policy.Equals(text, text.Normalize(NormalizationForm.FormD))).IsTrue();
        await Assert.That(policy.GetHashCode(text)).IsEqualTo(policy.GetHashCode(text.Normalize(NormalizationForm.FormD)));
        await Assert.That(policy.SortKey(text).AsSpan().SequenceCompareTo(policy.SortKey(longer))).IsLessThan(0);
        await Assert.That(policy.Equals(string.Empty, "\0")).IsTrue();
    }

    /// <summary>Returns the same keys whatever culture the caller uses.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IgnoresCurrentCulture()
    {
        var policy = SqlCollation.Parse("sv.nocase");
        var texts = Texts(Fragments.Length);
        var expected = Array.ConvertAll(texts, policy.SortKey);
        var original = CultureInfo.CurrentCulture;
        var keys = new List<byte[][]>();
        try
        {
            foreach (var culture in new[] { "tr-TR", "de-DE", "da-DK" })
            {
                CultureInfo.CurrentCulture = new(culture);
                keys.Add(Array.ConvertAll(texts, SqlCollation.Parse("SV.NOCASE").SortKey));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        foreach (var actual in keys)
        {
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(Convert.ToHexString(actual[index])).IsEqualTo(Convert.ToHexString(expected[index]));
            }
        }
    }

    /// <summary>Pins the embedded data and its version.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PinnedData()
    {
        await using var stream = SqlLocaleTable.Open();
        var data = new byte[stream.Length];
        await stream.ReadExactlyAsync(data);
        await Assert.That(Convert.ToHexString(SHA256.HashData(data))).IsEqualTo(DataHash);
        await Assert.That(Encoding.ASCII.GetString(data).StartsWith($"{SqlCollation.LocaleDataVersion} uca-16.0.0 ", StringComparison.Ordinal)).IsTrue();
        await Assert.That(SqlCollation.LocaleDataVersion).IsEqualTo("cldr-46");
    }

    /// <summary>Builds deterministic texts of up to four fragments.</summary>
    /// <param name="count">Number of texts.</param>
    /// <returns>Texts.</returns>
    private static string[] Texts(int count)
    {
        const uint multiplier = 1_664_525;
        const uint increment = 1_013_904_223;
        const int shift = 16;
        const int longest = 4;
        var state = 1U;
        var result = new string[count];
        for (var index = 0; index < count; index++)
        {
            var builder = new StringBuilder();
            for (var part = 0; part <= index % longest; part++)
            {
                state = unchecked((state * multiplier) + increment);
                _ = builder.Append(Fragments[(int)((state >> shift) % (uint)Fragments.Length)]);
            }

            result[index] = builder.ToString();
        }

        return result;
    }
}
