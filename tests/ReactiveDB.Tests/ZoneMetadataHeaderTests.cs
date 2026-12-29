// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks the persisted timezone release in recovery envelope headers.</summary>
public sealed class ZoneMetadataHeaderTests
{
    /// <summary>Identity of the recovered commit.</summary>
    private const string Identity = "00000000-0000-0000-0000-000000000002";

    /// <summary>Identity of the parent commit.</summary>
    private const string Parent = "00000000-0000-0000-0000-000000000001";

    /// <summary>Accepts the supported release after commit identities and before entries.</summary>
    /// <param name="journal">Whether the envelope is a WAL segment.</param>
    /// <param name="entry">Optional valid table entry.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, "")]
    [Arguments(true, "")]
    [Arguments(false, ",[\"view\",[]]")]
    [Arguments(true, ",[\"view\",[]]")]
    public async Task AcceptsSupportedRelease(bool journal, string entry)
    {
        using var document = JsonDocument.Parse($"{Header(journal)},\"2025b\"{entry}]");
        var firstEntry = RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None);
        await Assert.That(document.RootElement[firstEntry - 1].GetString()).IsEqualTo("2025b");
    }

    /// <summary>Accepts every well-formed release and recognizes one that differs from the embedded release.</summary>
    /// <param name="release">Recorded release.</param>
    /// <param name="foreign">Whether the stored rules can differ.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("2025b", false)]
    [Arguments("2024a", true)]
    [Arguments("2031ab", true)]
    public async Task RecognizesOtherRelease(string release, bool foreign)
    {
        foreach (var journal in new[] { false, true })
        {
            using var document = JsonDocument.Parse($"{Header(journal)},\"{release}\"]");
            _ = RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None);
            await Assert.That(RecoveryFraming.Foreign(document.RootElement, journal)).IsEqualTo(foreign);
        }
    }

    /// <summary>Rejects absent, malformed or misplaced release headers for both formats.</summary>
    /// <param name="suffix">Fields after the commit identities.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(",[\"view\",[]]")]
    [Arguments(",null")]
    [Arguments(",true")]
    [Arguments(",123")]
    [Arguments(",[]")]
    [Arguments(",{}")]
    [Arguments(",\"\"")]
    [Arguments(",\" \"")]
    [Arguments(",\"2024\"")]
    [Arguments(",\"2024abc\"")]
    [Arguments(",\"202xa\"")]
    [Arguments(",\"2025B\"")]
    [Arguments(",[\"view\",[]],\"2025b\"")]
    public async Task RejectsInvalidRelease(string suffix)
    {
        foreach (var journal in new[] { false, true })
        {
            using var document = JsonDocument.Parse($"{Header(journal)}{suffix}]");
            await Assert.That(() => RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Builds the fields preceding the required timezone release.</summary>
    /// <param name="journal">Whether the envelope is a WAL segment.</param>
    /// <returns>The JSON prefix through the commit identities.</returns>
    private static string Header(bool journal) => journal
        ? $"[\"ReactiveDB/WAL3\",1,\"{Parent}\",\"{Identity}\""
        : $"[\"ReactiveDB/Checkpoint4\",1,\"{Identity}\"";
}
