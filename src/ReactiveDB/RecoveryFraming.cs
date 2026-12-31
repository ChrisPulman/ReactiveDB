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

    /// <summary>Identity-bearing checkpoint payload version, shared by every checkpoint container.</summary>
    internal const string Checkpoint = "ReactiveDB/Checkpoint2";

    /// <summary>Checkpoint payload version for a catalog with user schemas or macros. Released readers reject it.</summary>
    internal const string CatalogCheckpoint = "ReactiveDB/Checkpoint3";

    /// <summary>Original journal segment payload version.</summary>
    internal const string Journal = "ReactiveDB/WAL1";

    /// <summary>Journal payload version for a commit whose catalog has, or had, user schemas or macros. Released readers reject it.</summary>
    internal const string CatalogJournal = "ReactiveDB/WAL2";

    /// <summary>Checkpoint with the embedded time zone release after the commit identity.</summary>
    internal const string ZoneCheckpoint = "ReactiveDB/Checkpoint4";

    /// <summary>Journal with the embedded time zone release after the commit identities.</summary>
    internal const string ZoneJournal = "ReactiveDB/WAL3";

    /// <summary>Checkpoint carrying generated column declarations.</summary>
    internal const string DeclarationCheckpoint = "ReactiveDB/Checkpoint5";

    /// <summary>Journal carrying generated column declarations.</summary>
    internal const string DeclarationJournal = "ReactiveDB/WAL4";

    /// <summary>Checkpoint carrying named type declarations.</summary>
    internal const string TypeCheckpoint = "ReactiveDB/Checkpoint6";

    /// <summary>Journal carrying named type declarations.</summary>
    internal const string TypeJournal = "ReactiveDB/WAL5";

    /// <summary>Checkpoint carrying durable SQL table identities.</summary>
    internal const string ObjectCheckpoint = "ReactiveDB/Checkpoint7";

    /// <summary>Journal carrying durable SQL table identities.</summary>
    internal const string ObjectJournal = "ReactiveDB/WAL6";

    /// <summary>Checkpoint payload for catalogs with quoted relation, column, index or schema names.</summary>
    internal const string NameCheckpoint = "ReactiveDB/Checkpoint8";

    /// <summary>Journal payload for catalogs with quoted relation, column, index or schema names.</summary>
    internal const string NameJournal = "ReactiveDB/WAL7";

    /// <summary>Checkpoint payload for catalogs with spatial, vector or collated indexes.</summary>
    internal const string IndexCheckpoint = "ReactiveDB/Checkpoint9";

    /// <summary>Journal payload for catalogs with spatial, vector or collated indexes.</summary>
    internal const string IndexJournal = "ReactiveDB/WAL8";

    /// <summary>Checkpoint carrying roles, memberships and privileges.</summary>
    internal const string SecurityCheckpoint = "ReactiveDB/Checkpoint10";

    /// <summary>Journal carrying roles, memberships and privileges.</summary>
    internal const string SecurityJournal = "ReactiveDB/WAL9";

    /// <summary>Checkpoint carrying objects of extensions.</summary>
    internal const string ExtensionCheckpoint = "ReactiveDB/Checkpoint11";

    /// <summary>Journal carrying objects of extensions.</summary>
    internal const string ExtensionJournal = "ReactiveDB/WAL10";

    /// <summary>Prefix of versioned checkpoint tags.</summary>
    private const string CheckpointPrefix = "ReactiveDB/Checkpoint";

    /// <summary>Prefix of versioned journal tags.</summary>
    private const string JournalPrefix = "ReactiveDB/WAL";

    /// <summary>Newest readable checkpoint payload version. <c>ReactiveDB/1</c> is version 1.</summary>
    private const int NewestCheckpoint = 11;

    /// <summary>Newest readable journal payload version.</summary>
    private const int NewestJournal = 10;

    /// <summary>Checks the header and each unique entry.</summary>
    /// <param name="root">Persisted root.</param>
    /// <param name="journal">Whether to accept journal deltas.</param>
    /// <param name="token">Cancels catalog validation.</param>
    /// <returns>Index of the first catalog entry after the validated header.</returns>
    internal static int Validate(JsonElement root, bool journal, CancellationToken token)
    {
        const int minimum = 2;
        Require(root.ValueKind == JsonValueKind.Array);
        Require(root.GetArrayLength() >= minimum);
        Require(root[0].ValueKind == JsonValueKind.String);
        Number(root[1]);
        var first = Header(root, journal, out var catalog);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sequences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var objects = new HashSet<string>(StringComparer.Ordinal);
        var security = false;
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
                if (entry[0].ValueEquals(ExtensionObjectStore.Entry))
                {
                    ExtensionObject(root[0], entry, journal, objects);
                    continue;
                }

                ValidateTypeVersion(root[0], entry[0], journal);
                security = ValidateSecurity(root[0], entry, journal, security);
                if (entry[0].ValueEquals(SqlDefinitions.TypeEntry))
                {
                    Require(types.Add(entry[1].GetString()!));
                }
            }
            else
            {
                Name(entry[0], names);
                Table(entry, journal);
            }
        }

        return first;
    }

    /// <summary>Checks whether a validated payload was written with other time zone rules.</summary>
    /// <param name="root">Validated recovery payload.</param>
    /// <param name="journal">Whether the payload is a journal.</param>
    /// <returns>Whether the recorded release differs. A payload without a release cannot hold generated columns.</returns>
    internal static bool Foreign(JsonElement root, bool journal)
    {
        const int checkpoint = 3;
        return Zoned(root[0], journal) && !root[journal ? checkpoint + 1 : checkpoint].ValueEquals(SqlZoneRules.Version);
    }

    /// <summary>Checks an object of an extension.</summary>
    /// <param name="tag">Payload format.</param>
    /// <param name="entry">Object entry.</param>
    /// <param name="journal">Whether the payload is a journal.</param>
    /// <param name="objects">Keys found so far.</param>
    private static void ExtensionObject(JsonElement tag, JsonElement entry, bool journal, HashSet<string> objects)
    {
        Require(tag.ValueEquals(journal ? ExtensionJournal : ExtensionCheckpoint));
        Require(ExtensionObjectStore.IsValid(entry, journal));
        Require(objects.Add(entry[1].GetString()!));
    }

    /// <summary>Checks a security record or an ordinary definition.</summary>
    /// <param name="tag">Payload format.</param>
    /// <param name="entry">Definition entry.</param>
    /// <param name="journal">Whether this is a journal.</param>
    /// <param name="seen">Whether a security record was already found.</param>
    /// <returns>Whether a security record has been found.</returns>
    private static bool ValidateSecurity(JsonElement tag, JsonElement entry, bool journal, bool seen)
    {
        const int securityWidth = 3;
        if (!entry[0].ValueEquals(SqlDefinitions.SecurityEntry))
        {
            Definition(entry);
            return seen;
        }

        Require(CarriesSecurity(tag, journal));
        Require(!seen);
        Require(entry.GetArrayLength() == securityWidth);
        Require(entry[1].ValueEquals("security"));
        _ = SqlSecurityCatalog.Read(entry[2]);
        return true;
    }

    /// <summary>Checks that named type entries use a supporting payload version.</summary>
    /// <param name="tag">Payload format.</param>
    /// <param name="kind">Catalog entry kind.</param>
    /// <param name="journal">Whether the payload is a journal.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void ValidateTypeVersion(JsonElement tag, JsonElement kind, bool journal) =>
        Require(!kind.ValueEquals(SqlDefinitions.TypeEntry)
            || CarriesTypes(tag, journal));

    /// <summary>Checks the format identifier and commit identifiers.</summary>
    /// <param name="root">Recovery root value.</param>
    /// <param name="journal">Recovery journal value.</param>
    /// <param name="catalog">Whether the format version allows schema and macro entries.</param>
    /// <returns>First entry index.</returns>
    private static int Header(JsonElement root, bool journal, out bool catalog)
    {
        const int legacy = 2;
        var zoned = Zoned(root[0], journal);
        catalog = zoned || root[0].ValueEquals(journal ? CatalogJournal : CatalogCheckpoint);
        if (!journal && root[0].ValueEquals(LegacyCheckpoint))
        {
            return legacy;
        }

        if (!catalog && !root[0].ValueEquals(journal ? Journal : Checkpoint))
        {
            throw Unsupported(root[0].GetString()!, journal);
        }

        var first = ValidateIdentities(root, journal);
        return zoned ? ValidateRelease(root, first) : first;
    }

    /// <summary>Recognizes payloads carrying a zone release.</summary>
    /// <param name="tag">Format name.</param>
    /// <param name="journal">Whether the payload is a journal.</param>
    /// <returns>Whether the release is present.</returns>
    private static bool Zoned(JsonElement tag, bool journal) =>
        tag.ValueEquals(journal ? ZoneJournal : ZoneCheckpoint)
        || tag.ValueEquals(journal ? DeclarationJournal : DeclarationCheckpoint)
        || CarriesTypes(tag, journal);

    /// <summary>Recognizes payloads that can carry named types.</summary>
    /// <param name="tag">Format name.</param>
    /// <param name="journal">Whether the payload is a journal.</param>
    /// <returns>Whether the version supports named types.</returns>
    private static bool CarriesTypes(JsonElement tag, bool journal) =>
        tag.ValueEquals(journal ? TypeJournal : TypeCheckpoint)
        || tag.ValueEquals(journal ? ObjectJournal : ObjectCheckpoint)
        || tag.ValueEquals(journal ? NameJournal : NameCheckpoint)
        || tag.ValueEquals(journal ? IndexJournal : IndexCheckpoint)
        || CarriesSecurity(tag, journal);

    /// <summary>Recognizes payloads that can carry roles and privileges.</summary>
    /// <param name="tag">Format name.</param>
    /// <param name="journal">Whether the payload is a journal.</param>
    /// <returns>Whether the version supports the security catalog.</returns>
    private static bool CarriesSecurity(JsonElement tag, bool journal) =>
        tag.ValueEquals(journal ? SecurityJournal : SecurityCheckpoint) || tag.ValueEquals(journal ? ExtensionJournal : ExtensionCheckpoint);

    /// <summary>Checks commit identifiers shared by all identity-bearing envelopes.</summary>
    /// <param name="root">Recovery payload.</param>
    /// <param name="journal">Whether to check a second identity.</param>
    /// <returns>Field after the identifiers.</returns>
    private static int ValidateIdentities(JsonElement root, bool journal)
    {
        const int parentOrCommit = 2;
        const int commit = 3;
        var first = journal ? commit + 1 : commit;
        Require(root.GetArrayLength() >= first);
        Identity(root[parentOrCommit]);
        if (journal)
        {
            Identity(root[commit]);
        }

        return first;
    }

    /// <summary>Checks the form of the recorded release. Recovery accepts every release and rebuilds the values that depend on it.</summary>
    /// <param name="root">Recovery payload.</param>
    /// <param name="index">Release field position.</param>
    /// <returns>First catalog entry.</returns>
    private static int ValidateRelease(JsonElement root, int index)
    {
        Require(root.GetArrayLength() > index);
        Require(root[index].ValueKind == JsonValueKind.String);
        Require(IsRelease(root[index].GetString()));
        return index + 1;
    }

    /// <summary>Recognizes an IANA release: a year, then one or two lowercase letters.</summary>
    /// <param name="release">Recorded text.</param>
    /// <returns>Whether the text names a release.</returns>
    private static bool IsRelease(ReadOnlySpan<char> release)
    {
        const int year = 4;
        const int longest = 6;
        return release.Length is > year and <= longest
            && !release[..year].ContainsAnyExceptInRange('0', '9')
            && !release[year..].ContainsAnyExceptInRange('a', 'z');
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
        const int namedType = 4;
        var size = entry.GetArrayLength();
        if (entry[0].ValueEquals(SqlDefinitions.TypeEntry) && size != removal)
        {
            Require(size == namedType);
            Require(entry[3].ValueKind == JsonValueKind.String);
            Identity(entry[2]);
        }
        else
        {
            Require(size is removal or addition);
        }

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
