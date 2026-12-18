// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks scalar comparison against encoded ordering and matching hash keys.</summary>
public sealed class SqlCollationScalarTests
{
    /// <summary>The case folding policy name.</summary>
    private const string NoCase = "nocase";

    /// <summary>Checks UTF8 boundaries, prefixes, supplementary scalars and malformed UTF16.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EncodedOrdering()
    {
        string[] values = [
            string.Empty, "\0", "a", "aa", "ab", "\u007f", "\u0080", "\u07ff", "\u0800", "\ud7ff", "\ue000", "\ufffd", "\uffff",
            "\U00010000", "\U00010001", "\U0010ffff", "\ud800", "\udfff", "\ud800x", "\ud800\ud800", "\udc00\ud800", "\ufffd\ufffd", "x\ud800", "x\ufffd", "x\U00010000",
        ];
        foreach (var left in values)
        {
            HashCode hash = default;
            hash.AddBytes(Encoding.UTF8.GetBytes(left));
            await Assert.That(SqlCollation.Binary.GetHashCode(left)).IsEqualTo(hash.ToHashCode());
            foreach (var right in values)
            {
                var expected = Encoding.UTF8.GetBytes(left).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(right));
                await Assert.That(Math.Sign(SqlCollation.Binary.Compare(left, right))).IsEqualTo(Math.Sign(expected));
                await Assert.That(SqlCollation.Binary.Equals(left, right)).IsEqualTo(expected == 0);
                if (expected == 0)
                {
                    await Assert.That(SqlCollation.Binary.GetHashCode(left)).IsEqualTo(SqlCollation.Binary.GetHashCode(right));
                }
            }
        }
    }

    /// <summary>Checks transformed ordering and existing malformed-input contracts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransformedContracts()
    {
        foreach (var name in new[] { NoCase, "noaccent", "nfc", "nocase.noaccent", "nocase.nfc" })
        {
            var policy = SqlCollation.Parse(name);
            await Assert.That(policy.Compare("\ue000", "\U00010000")).IsLessThan(0);
            await Assert.That(policy.Compare("\U00010000", "\ue000")).IsGreaterThan(0);
            if (name == NoCase)
            {
                await Assert.That(policy.Equals("\ud800", "\ufffd")).IsTrue();
                await Assert.That(policy.GetHashCode("\ud800")).IsEqualTo(policy.GetHashCode("\ufffd"));
            }
            else
            {
                await Assert.That(() => policy.Compare("valid", "\ud800")).Throws<ArgumentException>();
                await Assert.That(() => policy.Equals("\ud800", "\ufffd")).Throws<ArgumentException>();
                await Assert.That(() => policy.GetHashCode("\ud800")).Throws<ArgumentException>();
            }

            await Assert.That(policy.Equals("\ud800\udc00", "\U00010000")).IsTrue();
            await Assert.That(policy.GetHashCode("\ud800\udc00")).IsEqualTo(policy.GetHashCode("\U00010000"));
            await Assert.That(policy.Compare(string.Empty, "a")).IsLessThan(0);
            await Assert.That(policy.Compare("a", string.Empty)).IsGreaterThan(0);
        }
    }

    /// <summary>Checks bounded hash encoding across ordinary and surrogate block boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HashBlockBoundaries()
    {
        const int PrefixLength = 63;
        var prefix = new string('a', PrefixLength);
        foreach (var name in new[] { "binary", NoCase, "noaccent", "nfc", "nocase.noaccent", "nocase.nfc" })
        {
            var policy = SqlCollation.Parse(name);
            foreach (var suffix in new[] { "\ud800", "\ud800x", "\ud800\ud800", "\udc00", "\udc00x" })
            {
                var original = $"{prefix}{suffix}";
                var replaced = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(original));
                if (name is "binary" or NoCase)
                {
                    await Assert.That(policy.Equals(original, replaced)).IsTrue();
                    await Assert.That(policy.GetHashCode(original)).IsEqualTo(policy.GetHashCode(replaced));
                    HashCode expected = default;
                    expected.AddBytes(Encoding.UTF8.GetBytes(original));
                    await Assert.That(policy.GetHashCode(original)).IsEqualTo(expected.ToHashCode());
                }
                else
                {
                    await Assert.That(() => policy.Compare(original, replaced)).Throws<ArgumentException>();
                    await Assert.That(() => policy.GetHashCode(original)).Throws<ArgumentException>();
                }
            }

            var supplementary = $"{prefix}\U00010000tail";
            HashCode supplementaryHash = default;
            supplementaryHash.AddBytes(Encoding.UTF8.GetBytes(supplementary));
            await Assert.That(policy.GetHashCode(supplementary)).IsEqualTo(supplementaryHash.ToHashCode());
            var longText = new string('a', PrefixLength * PrefixLength);
            HashCode longHash = default;
            longHash.AddBytes(Encoding.UTF8.GetBytes(longText));
            await Assert.That(policy.GetHashCode(longText)).IsEqualTo(longHash.ToHashCode());
        }
    }
}
