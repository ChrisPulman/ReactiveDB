// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>The metadata file of an Iceberg table: snapshots, names, schemas and settings.</summary>
internal sealed class IcebergMetadata
{
    /// <summary>Name of the main branch, which older metadata does not list.</summary>
    internal const string MainBranch = "main";

    /// <summary>Member that holds the identifier of a snapshot.</summary>
    private const string SnapshotId = "snapshot-id";

    /// <summary>Member that holds a time in milliseconds.</summary>
    private const string Timestamp = "timestamp-ms";

    /// <summary>Initializes a new instance of the <see cref="IcebergMetadata"/> class.</summary>
    private IcebergMetadata()
    {
    }

    /// <summary>Gets the snapshots, the oldest first.</summary>
    internal List<IcebergVersion> Snapshots { get; } = [];

    /// <summary>Gets the branches and tags.</summary>
    internal List<IcebergReference> References { get; } = [];

    /// <summary>Gets the times at which a snapshot became the current one.</summary>
    internal List<(DateTimeOffset Time, long Snapshot)> History { get; } = [];

    /// <summary>Gets the fields of the current schema.</summary>
    internal List<SchemaField> Schema { get; } = [];

    /// <summary>Gets the fields by identifier over every schema that the table ever had. The latest name wins.</summary>
    internal Dictionary<int, IReadOnlyList<string>> Names { get; } = [];

    /// <summary>Gets the settings of the table.</summary>
    internal List<(string Name, string Value)> Settings { get; } = [];

    /// <summary>Gets the current snapshot, or null before the first one.</summary>
    internal long? Current { get; private set; }

    /// <summary>Gets the version of the format.</summary>
    internal long? FormatVersion { get; private set; }

    /// <summary>Gets the location in which the writer stored the table.</summary>
    internal string Location { get; private set; } = string.Empty;

    /// <summary>Gets the partition fields, such as <c>day(created)</c>, or an empty string.</summary>
    internal string Partitioning { get; private set; } = string.Empty;

    /// <summary>Gets the time of the last change, or null.</summary>
    internal DateTimeOffset? Updated { get; private set; }

    /// <summary>Reads a metadata file.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The metadata.</returns>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    internal static async Task<IcebergMetadata> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        try
        {
            using var document = await JsonDocument.ParseAsync(stream, default, cancellationToken).ConfigureAwait(false);
            var metadata = new IcebergMetadata();
            metadata.Read(document.RootElement);
            return metadata;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} is damaged.", error);
        }
    }

    /// <summary>Finds the snapshot of a state.</summary>
    /// <param name="point">State.</param>
    /// <returns>The snapshot, or null when the table is empty.</returns>
    /// <exception cref="InvalidOperationException">The snapshot, branch or tag does not exist.</exception>
    internal long? Resolve(LakePoint point)
    {
        if (point.IsCurrent)
        {
            return Current;
        }

        if (point.Reference is { } name)
        {
            return References.Find(reference => reference.Name == name)?.Snapshot
                ?? throw new InvalidOperationException($"The table has no branch or tag with the name '{name}'. It may have been removed.");
        }

        return Snapshots.Exists(snapshot => snapshot.Id == point.Id)
            ? point.Id
            : throw new InvalidOperationException($"Snapshot {point.Id} no longer exists. Snapshots are removed when a table is cleaned up.");
    }

    /// <summary>Finds the snapshot that was current at a time.</summary>
    /// <param name="time">Time.</param>
    /// <returns>The snapshot, or null when the table is newer.</returns>
    internal long? At(DateTimeOffset time)
    {
        long? found = null;
        foreach (var (moment, snapshot) in History)
        {
            found = moment <= time ? snapshot : found;
        }

        return found;
    }

    /// <summary>Writes a partition or sort field, such as <c>day(created)</c>.</summary>
    /// <param name="field">Field.</param>
    /// <param name="name">Name of the source column.</param>
    /// <returns>The text.</returns>
    private static string Transform(JsonElement field, string name)
    {
        var transform = JsonRead.Text(field, "transform");
        return transform is "identity" or "" ? name : $"{transform}({name})";
    }

    /// <summary>Reads the names of nested types.</summary>
    /// <param name="value">Type.</param>
    /// <returns>A type name such as <c>int</c>, <c>struct</c> or <c>list</c>.</returns>
    private static string TypeName(JsonElement? value) => value switch
    {
        { ValueKind: JsonValueKind.Object } nested => JsonRead.Text(nested, "type"),
        { } name => JsonRead.Text(name),
        _ => string.Empty,
    };

    /// <summary>Reads one snapshot.</summary>
    /// <param name="snapshot">Entry.</param>
    /// <returns>The snapshot.</returns>
    private static IcebergVersion Snapshot(JsonElement snapshot)
    {
        var summary = JsonRead.Member(snapshot, "summary") ?? default;

        // The total counts the rows of the data files, also those that a file with deletions removes again.
        var rows = JsonRead.Number(summary, "total-delete-files") is > 0 ? null : JsonRead.Number(summary, "total-records");
        return new(
            JsonRead.Number(snapshot, SnapshotId) ?? 0,
            JsonRead.Number(snapshot, "parent-snapshot-id"),
            JsonRead.Time(snapshot, Timestamp),
            JsonRead.Text(summary, "operation"),
            rows,
            JsonRead.Number(summary, "added-records"),
            JsonRead.Number(summary, "deleted-records"),
            JsonRead.Number(summary, "total-data-files"),
            JsonRead.Text(snapshot, "manifest-list"));
    }

    /// <summary>Reads every part.</summary>
    /// <param name="root">Document.</param>
    private void Read(JsonElement root)
    {
        FormatVersion = JsonRead.Number(root, "format-version");
        Location = JsonRead.Text(root, "location").TrimEnd('/');
        Updated = JsonRead.Time(root, "last-updated-ms");
        Current = JsonRead.Number(root, "current-snapshot-id") is { } id and not -1 ? id : null;
        ReadHistory(root);
        Settings.AddRange(JsonRead.Pairs(root, "properties"));
        ReadSchemas(root);
        ReadPartitioning(root);
    }

    /// <summary>Reads the snapshots, when they became current, and the names given to them.</summary>
    /// <param name="root">Document.</param>
    private void ReadHistory(JsonElement root)
    {
        foreach (var snapshot in JsonRead.Items(root, "snapshots"))
        {
            Snapshots.Add(Snapshot(snapshot));
        }

        foreach (var entry in JsonRead.Items(root, "snapshot-log"))
        {
            if (JsonRead.Time(entry, Timestamp) is { } time && JsonRead.Number(entry, SnapshotId) is { } snapshot)
            {
                History.Add((time, snapshot));
            }
        }

        foreach (var reference in JsonRead.Members(root, "refs"))
        {
            References.Add(new(reference.Name, JsonRead.Text(reference.Value, "type") != "tag", JsonRead.Number(reference.Value, SnapshotId) ?? 0));
        }

        if (Current is { } main && !References.Exists(static reference => reference.Name == MainBranch))
        {
            References.Insert(0, new(MainBranch, true, main));
        }
    }

    /// <summary>Reads the names of every schema, and the fields of the current one.</summary>
    /// <param name="root">Document.</param>
    private void ReadSchemas(JsonElement root)
    {
        var current = JsonRead.Number(root, "current-schema-id");
        foreach (var schema in JsonRead.Items(root, "schemas"))
        {
            AddFields(schema, [], JsonRead.Number(schema, "schema-id") == current);
        }

        if (Schema.Count == 0 && JsonRead.Member(root, "schema") is { } only)
        {
            AddFields(only, [], true);
        }
    }

    /// <summary>Reads how rows are divided into files.</summary>
    /// <param name="root">Document.</param>
    private void ReadPartitioning(JsonElement root)
    {
        var current = JsonRead.Number(root, "default-spec-id");
        var parts = new List<string>();
        foreach (var spec in JsonRead.Items(root, "partition-specs"))
        {
            if (JsonRead.Number(spec, "spec-id") != current)
            {
                continue;
            }

            foreach (var field in JsonRead.Items(spec, "fields"))
            {
                var source = JsonRead.Number(field, "source-id") is { } id && Names.GetValueOrDefault((int)id) is { } column ? string.Join('.', column) : JsonRead.Text(field, "name");
                parts.Add(Transform(field, source));
            }
        }

        Partitioning = string.Join(", ", parts);
    }

    /// <summary>Adds the fields of a type and the fields inside them.</summary>
    /// <param name="type">Record, list or map.</param>
    /// <param name="path">Names above it.</param>
    /// <param name="isCurrent">Whether the fields belong to the current schema.</param>
    private void AddFields(JsonElement type, IReadOnlyList<string> path, bool isCurrent)
    {
        foreach (var field in JsonRead.Items(type, "fields"))
        {
            Add(field, "id", JsonRead.Text(field, "name"), "type", "required");
        }

        // Lists and maps give identifiers to their elements, keys and values.
        Add(type, "element-id", "element", "element", "element-required");
        Add(type, "key-id", "key", "key", string.Empty);
        Add(type, "value-id", "value", "value", "value-required");

        void Add(JsonElement field, string idMember, string name, string typeMember, string requiredMember)
        {
            if (JsonRead.Number(field, idMember) is not { } id)
            {
                return;
            }

            IReadOnlyList<string> own = [.. path, name];
            Names[(int)id] = own;
            var nested = JsonRead.Member(field, typeMember);
            if (isCurrent)
            {
                Schema.Add(new(own, TypeName(nested), JsonRead.Text(field, requiredMember) == "true", (int)id));
            }

            if (nested is { ValueKind: JsonValueKind.Object } inner)
            {
                AddFields(inner, own, isCurrent);
            }
        }
    }
}
