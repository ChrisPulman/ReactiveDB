// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks required zone metadata does not bypass subsequent recovery entry validation.</summary>
public sealed class ZoneMetadataEntryTests
{
    /// <summary>Checkpoint commit identity.</summary>
    private const string Identity = "00000000-0000-0000-0000-000000000001";

    /// <summary>Journal parent commit identity.</summary>
    private const string Parent = "00000000-0000-0000-0000-000000000002";

    /// <summary>Recovery envelope kinds.</summary>
    private static readonly bool[] EnvelopeKinds = [false, true];

    /// <summary>New zone-aware headers accept the required version followed by a well-framed table.</summary>
    /// <param name="journal">Whether to validate a journal envelope.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ValidEntryAfterZoneMetadata(bool journal)
    {
        var table = journal ? "[\"items\",0,[],[]]" : "[\"items\",0,[]]";
        using var document = JsonDocument.Parse(Payload(journal, table));
        _ = RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None);
        await Assert.That(document.RootElement.ValueKind).IsEqualTo(JsonValueKind.Array);
    }

    /// <summary>Extra metadata and malformed catalog entries are rejected after a valid required zone version.</summary>
    /// <param name="entries">Invalid trailing envelope elements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"2025b\"")]
    [Arguments("null")]
    [Arguments("{}")]
    [Arguments("[]")]
    [Arguments("[\"\\u0000schema\",\"s\",7]")]
    [Arguments("[\"\\u0000schema\",null,\"s\"]")]
    [Arguments("[\"items\",-1,[]]")]
    public async Task InvalidEntriesRemainRejected(string entries)
    {
        foreach (var journal in EnvelopeKinds)
        {
            using var document = JsonDocument.Parse(Payload(journal, entries));
            await Assert.That(() => RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Table names remain case-insensitively unique after zone metadata shifts the entry offset.</summary>
    /// <param name="journal">Whether to validate journal table records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DuplicateTablesRemainRejected(bool journal)
    {
        var entries = journal ? "[\"items\",0,[],[]],[\"ITEMS\",0,[],[]]" : "[\"items\",0,[]],[\"ITEMS\",0,[]]";
        using var document = JsonDocument.Parse(Payload(journal, entries));
        await Assert.That(() => RecoveryFraming.Validate(document.RootElement, journal, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a zone-aware envelope with metadata immediately following its commit identities.</summary>
    /// <param name="journal">Whether the envelope contains a parent identity.</param>
    /// <param name="entries">Raw trailing entry JSON.</param>
    /// <returns>The recovery payload.</returns>
    private static string Payload(bool journal, string entries) => journal
        ? $"[\"ReactiveDB/WAL3\",1,\"{Parent}\",\"{Identity}\",\"2025b\",{entries}]"
        : $"[\"ReactiveDB/Checkpoint4\",1,\"{Identity}\",\"2025b\",{entries}]";
}
