// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Native text comparison policy checks.</summary>
public sealed class SqlCollationTests
{
    /// <summary>Exercises normalization, identity, ordering and invalid binding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Policies()
    {
        const string noCase = "nocase";
        foreach (var name in new[] { "binary", "C", "POSIX", "NOCASE", "noaccent", "nfc", "nocase.noaccent", "nfc.nocase" })
        {
            var policy = SqlCollation.Parse(name);
            var (source, canonical) = name switch
            {
                "NOCASE" => ("A", "a"),
                "noaccent" => ("é", "e"),
                "nfc" => ("e\u0301", "é"),
                "nocase.noaccent" => ("É", "e"),
                "nfc.nocase" => ("E\u0301", "é"),
                _ => ("A", "A"),
            };
            HashCode expected = default;
            expected.AddBytes(System.Text.Encoding.UTF8.GetBytes(canonical));
            await Assert.That(policy.Equals(source, canonical)).IsTrue().Because(name);
            await Assert.That(policy.Compare(source, canonical)).IsEqualTo(0).Because(name);
            await Assert.That(policy.GetHashCode(source)).IsEqualTo(expected.ToHashCode()).Because(name);
            await Assert.That(policy.Compare(null, null)).IsEqualTo(0);
            await Assert.That(policy.Compare(null, "a")).IsLessThan(0);
            await Assert.That(policy.Compare("a", null)).IsGreaterThan(0);
            await Assert.That(policy.Compare("\uE000", "\U00010000")).IsLessThan(0);
        }

        foreach (var name in new[] { "nocase.noaccent", "noaccent.nocase", "nocase.nfc", "nfc.nocase" })
        {
            var policy = SqlCollation.Parse(name);
            await Assert.That(policy.Equals("É", "e\u0301")).IsTrue();
            await Assert.That(policy.GetHashCode("É")).IsEqualTo(policy.GetHashCode("e\u0301"));
        }

        await Assert.That(SqlCollation.Parse("noaccent").Equals("é", "e")).IsTrue();
        await Assert.That(SqlCollation.Parse("nfc").Equals("é", "e\u0301")).IsTrue();
        await Assert.That(SqlCollation.Parse(noCase).Equals("A", "a")).IsTrue();
        await Assert.That(SqlCollation.Binary.Equals("A", "a")).IsFalse();
        await Assert.That(SqlCollation.Resolve(null, null)).IsSameReferenceAs(SqlCollation.Binary);
        await Assert.That(SqlCollation.Resolve(SqlCollation.Binary, null)).IsSameReferenceAs(SqlCollation.Binary);
        await Assert.That(SqlCollation.Resolve(null, SqlCollation.Binary)).IsSameReferenceAs(SqlCollation.Binary);
        await Assert.That(SqlCollation.Resolve(SqlCollation.Parse(noCase), SqlCollation.Parse("NOCASE")).Name).IsEqualTo(noCase);
        await Assert.That(static () => SqlCollation.Resolve(SqlCollation.Binary, SqlCollation.Parse(noCase))).Throws<FormatException>();
        foreach (var name in new[] { "unknown", "nfc.noaccent", "nocase.nocase", "binary.nocase" })
        {
            await Assert.That(() => SqlCollation.Parse(name)).Throws<FormatException>();
        }

        await Assert.That(static () => SqlCollation.Parse(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlCollation.Binary.GetHashCode(null!)).Throws<ArgumentNullException>();
    }
}
