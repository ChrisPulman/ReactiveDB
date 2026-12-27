// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks spellings, identities and rejected names of locale collations.</summary>
public sealed class LocaleCollationNameTests
{
    /// <summary>Gives equivalent spellings one canonical name that parses to the same policy.</summary>
    /// <param name="spelling">Accepted spelling.</param>
    /// <param name="canonical">Canonical name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SV", "sv")]
    [Arguments("sv_SE", "sv")]
    [Arguments("de_DE", "de")]
    [Arguments("de.tertiary", "de")]
    [Arguments("de_AT.nocase", "de.secondary")]
    [Arguments("de.Secondary", "de.secondary")]
    [Arguments("tr.noaccent", "tr.noaccent")]
    [Arguments("cs.nocase.noaccent", "cs.primary")]
    [Arguments("cs.noaccent.nocase", "cs.primary")]
    [Arguments("cs_CZ.PRIMARY", "cs.primary")]
    [Arguments("root", "root")]
    public async Task Canonical(string spelling, string canonical)
    {
        var policy = SqlCollation.Parse(spelling);
        var parsed = SqlCollation.Parse(policy.Name);
        await Assert.That(policy.Name).IsEqualTo(canonical);
        await Assert.That(policy.IsLocale).IsTrue();
        await Assert.That(policy.DataVersion).IsEqualTo(SqlCollation.LocaleDataVersion);
        await Assert.That(parsed.Name).IsEqualTo(canonical);
        await Assert.That(parsed.Identity).IsEqualTo(policy.Identity);
        await Assert.That(SqlCollation.Resolve(policy, parsed)).IsSameReferenceAs(policy);
    }

    /// <summary>Rejects unknown locales and duplicate, conflicting or misplaced modifiers.</summary>
    /// <param name="name">Rejected name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("xx")]
    [Arguments("fr_CA")]
    [Arguments("sv_XX")]
    [Arguments("sv-SE")]
    [Arguments("no")]
    [Arguments("sv.")]
    [Arguments("sv.unknown")]
    [Arguments("sv.nfc")]
    [Arguments("sv.binary")]
    [Arguments("sv.nocase.nocase")]
    [Arguments("sv.noaccent.noaccent")]
    [Arguments("sv.primary.primary")]
    [Arguments("sv.primary.secondary")]
    [Arguments("sv.tertiary.nocase")]
    [Arguments("sv.nocase.primary")]
    [Arguments("nocase.sv")]
    [Arguments("sv.de")]
    public async Task Rejected(string name) =>
        await Assert.That(() => SqlCollation.Parse(name)).Throws<FormatException>().WithMessage($"Unsupported collation: {name}");

    /// <summary>Rejects different explicit policies even when their locales share one order.</summary>
    /// <param name="first">First policy.</param>
    /// <param name="second">Second policy.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("sv", "de")]
    [Arguments("en", "fr")]
    [Arguments("sv", "sv.nocase")]
    [Arguments("sv", "nocase")]
    [Arguments("binary", "root")]
    public async Task Conflicts(string first, string second) =>
        await Assert.That(() => SqlCollation.Resolve(SqlCollation.Parse(first), SqlCollation.Parse(second))).Throws<FormatException>().WithMessage("Conflicting collations.");

    /// <summary>Pins the persistent identity.</summary>
    /// <param name="name">Collation name.</param>
    /// <param name="identity">Complete identity.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("sv", "locale=sv;strength=tertiary;normalization=nfd;case=lower-first;data=cldr-46")]
    [Arguments("da", "locale=da;strength=tertiary;normalization=nfd;case=upper-first;data=cldr-46")]
    [Arguments("sv.nocase", "locale=sv;strength=secondary;normalization=nfd;case=ignored;data=cldr-46")]
    [Arguments("sv.noaccent", "locale=sv;strength=primary;normalization=nfd;case=lower-first;data=cldr-46")]
    [Arguments("sv.primary", "locale=sv;strength=primary;normalization=nfd;case=ignored;data=cldr-46")]
    [Arguments("binary", "locale=none;strength=binary;normalization=none;case=binary;data=1")]
    [Arguments("nocase.nfc", "locale=none;strength=binary;normalization=nfc;case=ignored;data=1")]
    public async Task Identity(string name, string identity) => await Assert.That(SqlCollation.Parse(name).Identity).IsEqualTo(identity);

    /// <summary>Leaves the policies without locale data unchanged.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BuiltInPolicies()
    {
        const byte localeVersion = 2;
        var policy = SqlCollation.Parse("nocase");
        await Assert.That(policy.IsLocale).IsFalse();
        await Assert.That(policy.DataVersion).IsEqualTo("1");
        await Assert.That(policy.SortKey("A")).IsEquivalentTo(new byte[] { 1, (byte)'a' }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(SqlCollation.Parse("sv").SortKey("A")[0]).IsEqualTo(localeVersion);
    }
}
