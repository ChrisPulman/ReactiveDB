// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Validates recovery envelopes before catalog reconstruction.</summary>
internal static class RecoveryFraming
{
    /// <summary>Original readable checkpoint payload version, without a persisted commit identity.</summary>
    internal const string LegacyCheckpoint = "ReactiveDB/1";

    /// <summary>Current checkpoint payload version, shared by every checkpoint container.</summary>
    internal const string Checkpoint = "ReactiveDB/Checkpoint2";

    /// <summary>Checkpoint payload version for a catalog with user schemas or macros. Released readers reject it.</summary>
    internal const string CatalogCheckpoint = "ReactiveDB/Checkpoint3";

    /// <summary>Current journal segment payload version.</summary>
    internal const string Journal = "ReactiveDB/WAL1";

    /// <summary>Journal payload version for a commit whose catalog has, or had, user schemas or macros. Released readers reject it.</summary>
    internal const string CatalogJournal = "ReactiveDB/WAL2";

    /// <summary>Prefix of versioned checkpoint tags.</summary>
    private const string CheckpointPrefix = "ReactiveDB/Checkpoint";

    /// <summary>Prefix of versioned journal tags.</summary>
    private const string JournalPrefix = "ReactiveDB/WAL";

    /// <summary>Newest readable checkpoint payload version. <c>ReactiveDB/1</c> is version 1.</summary>
    private const int NewestCheckpoint = 3;

    /// <summary>Newest readable journal payload version.</summary>
    private const int NewestJournal = 2;

    /// <summary>Checks the header and each unique entry.</summary>
    /// <param name="root">Persisted root.</param>
    /// <param name="journal">Whether to accept journal deltas.</param>
    /// <param name="token">Cancels catalog validation.</param>
    internal static void Validate(JsonElement root, bool journal, CancellationToken token)
    {
        const int minimum = 2;
        Require(root.ValueKind == JsonValueKind.Array);
        Require(root.GetArrayLength() >= minimum);
        Require(root[0].ValueKind == JsonValueKind.String);
        Number(root[1]);
        var first = Header(root, journal, out var catalog);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sequences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var index = 0;
        foreach (var entry in root.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            index++;
            if (index <= first)
            {
                continue;
            }

            Require(entry.ValueKind == JsonValueKind.Array);
            Require(entry.GetArrayLength() > 0);
            if (entry[0].ValueKind == JsonValueKind.Null)
            {
                Sequence(entry, sequences, journal);
            }
            else if (SqlDefinitions.IsEntry(entry))
            {
                Require(catalog);
                Definition(entry);
            }
            else
            {
                Name(entry[0], names);
                Table(entry, journal);
            }
        }
    }

    /// <summary>Checks the format identifier and commit identifiers.</summary>
    /// <param name="root">Recovery root value.</param>
    /// <param name="journal">Recovery journal value.</param>
    /// <param name="catalog">Whether the format version allows schema and macro entries.</param>
    /// <returns>First entry index.</returns>
    private static int Header(JsonElement root, bool journal, out bool catalog)
    {
        const int legacy = 2;
        const int checkpoint = 3;
        const int segment = 4;
        catalog = root[0].ValueEquals(journal ? CatalogJournal : CatalogCheckpoint);
        if (!journal && root[0].ValueEquals(LegacyCheckpoint))
        {
            return legacy;
        }

        if (!catalog && !root[0].ValueEquals(journal ? Journal : Checkpoint))
        {
            throw Unsupported(root[0].GetString()!, journal);
        }

        var first = journal ? segment : checkpoint;
        Require(root.GetArrayLength() >= first);
        Identity(root[legacy]);
        if (journal)
        {
            Identity(root[checkpoint]);
        }

        return first;
    }

    /// <summary>Describes an unknown format tag, naming the supported range when the tag is from a newer version.</summary>
    /// <param name="tag">Stored format tag.</param>
    /// <param name="journal">Whether the payload is a journal segment.</param>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException Unsupported(string tag, bool journal)
    {
        var prefix = journal ? JournalPrefix : CheckpointPrefix;
        var newest = journal ? NewestJournal : NewestCheckpoint;
        if (tag.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(tag.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            && version > newest)
        {
            var kind = journal ? "journal segment" : "checkpoint";
            return new($"Trying to read a ReactiveDB {kind} with format version {version}, but this version of ReactiveDB can only read {kind} versions 1 to {newest}.");
        }

        return Malformed();
    }

    /// <summary>Checks a commit identity.</summary>
    /// <param name="element">Recovery element value.</param>
    private static void Identity(JsonElement element)
    {
        Require(element.ValueKind == JsonValueKind.String);
        Require(element.TryGetGuid(out _));
    }

    /// <summary>Checks a nonnegative version.</summary>
    /// <param name="element">Recovery element value.</param>
    private static void Number(JsonElement element)
    {
        Require(element.ValueKind == JsonValueKind.Number);
        Require(element.TryGetInt64(out var value));
        Require(value >= 0);
    }

    /// <summary>Checks a unique catalog name.</summary>
    /// <param name="element">Recovery element value.</param>
    /// <param name="names">Recovery names value.</param>
    private static void Name(JsonElement element, HashSet<string> names)
    {
        Require(element.ValueKind == JsonValueKind.String);
        Require(!string.IsNullOrWhiteSpace(element.GetString()));
        Require(names.Add(element.GetString()!));
    }

    /// <summary>Checks sequence framing.</summary>
    /// <param name="entry">Recovery entry value.</param>
    /// <param name="names">Recovery names value.</param>
    /// <param name="journal">Recovery journal value.</param>
    private static void Sequence(JsonElement entry, HashSet<string> names, bool journal)
    {
        const int deletion = 2;
        const int fields = 7;
        const int current = 8;
        var size = entry.GetArrayLength();
        Require(size >= deletion);
        Name(entry[1], names);
        if (journal && size == deletion)
        {
            return;
        }

        Require(size is fields or current);
    }

    /// <summary>Checks a schema or macro entry: a name, followed by the definition unless the entry removes it.</summary>
    /// <param name="entry">Recovery entry value.</param>
    private static void Definition(JsonElement entry)
    {
        const int removal = 2;
        const int addition = 3;
        var size = entry.GetArrayLength();
        Require(size is removal or addition);
        Require(!string.IsNullOrWhiteSpace(entry[1].ValueKind == JsonValueKind.String ? entry[1].GetString() : null));
        Require(size == removal || entry[removal].ValueKind == JsonValueKind.String);
    }

    /// <summary>Checks the exact outer field count for table records.</summary>
    /// <param name="entry">Recovery entry value.</param>
    /// <param name="journal">Recovery journal value.</param>
    private static void Table(JsonElement entry, bool journal)
    {
        const int view = 2;
        const int typed = 3;
        const int sql = 4;
        const int sqlDelta = 5;
        var size = entry.GetArrayLength();
        if (journal && size == 1)
        {
            return;
        }

        Require(size >= view);
        switch (entry[1].ValueKind)
        {
            case JsonValueKind.Array:
            {
                Require(size == view);
                break;
            }

            case JsonValueKind.String:
            {
                Require(size is sql or sqlDelta);
                Number(entry[view]);
                break;
            }

            case JsonValueKind.Null:
            {
                Require(journal);
                Require(size is sqlDelta or (sqlDelta + 1));
                Number(entry[view]);
                break;
            }

            default:
            {
                Require(size == typed || (journal && size == sql));
                Number(entry[1]);
                break;
            }
        }
    }

    /// <summary>Rejects a malformed field.</summary>
    /// <param name="valid">Recovery valid value.</param>
    /// <exception cref="InvalidDataException">The field is invalid.</exception>
    private static void Require(bool valid)
    {
        if (!valid)
        {
            throw Malformed();
        }
    }

    /// <summary>Creates the malformed-payload failure.</summary>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException Malformed() => new("Malformed recovery payload.");
}
