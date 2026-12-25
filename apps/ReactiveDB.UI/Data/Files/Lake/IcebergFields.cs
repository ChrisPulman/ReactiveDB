// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>Finds the columns that deleted values refer to. Files can use older column names than the table, so every file is asked for its own.</summary>
/// <param name="metadata">Table.</param>
internal sealed class IcebergFields(IcebergMetadata metadata)
{
    /// <summary>Names of fields by file and identifier.</summary>
    private readonly ConcurrentDictionary<string, Dictionary<int, IReadOnlyList<string>>> _files = new(StringComparer.Ordinal);

    /// <summary>Reads the field names of the files of a snapshot. Only tables with deleted values need them.</summary>
    /// <param name="list">Location of the manifest list.</param>
    /// <param name="files">Confined resolver.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Whether the table has deleted values.</returns>
    internal async ValueTask<bool> PrepareAsync(string list, TableFiles files, CancellationToken cancellationToken)
    {
        var entries = new List<IcebergEntry>();
        var hasValues = false;
        await foreach (var entry in IcebergManifests.ReadAsync(list, files, cancellationToken).ConfigureAwait(false))
        {
            hasValues |= entry.Content is IcebergContent.EqualityDeletes;
            if (entry.Content is not IcebergContent.PositionDeletes)
            {
                entries.Add(entry);
            }
        }

        if (hasValues)
        {
            await Parallel.ForEachAsync(entries, cancellationToken, (entry, token) => ReadAsync(entry, files, token)).ConfigureAwait(false);
        }

        return hasValues;
    }

    /// <summary>Finds a field in a file.</summary>
    /// <param name="path">Location in the manifest.</param>
    /// <param name="id">Field identifier.</param>
    /// <returns>Names from the column down to the field, or null when the file does not have it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IReadOnlyList<string>? Resolve(string path, int id) => _files.GetValueOrDefault(path)?.GetValueOrDefault(id);

    /// <summary>Reads the fields of one file.</summary>
    /// <param name="entry">File.</param>
    /// <param name="files">Confined resolver.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadAsync(IcebergEntry entry, TableFiles files, CancellationToken cancellationToken)
    {
        await using var stream = await files.OpenAsync(entry.Path, cancellationToken).ConfigureAwait(false);
        var fields = entry.Format.ToUpperInvariant() switch
        {
            "PARQUET" => await FileSchemas.ParquetAsync(stream, cancellationToken).ConfigureAwait(false),
            "AVRO" => await FileSchemas.AvroAsync(stream, cancellationToken).ConfigureAwait(false),
            "ORC" => await FileSchemas.OrcAsync(stream, cancellationToken).ConfigureAwait(false),
            _ => [],
        };
        var names = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var field in fields)
        {
            if (field.Id is { } id)
            {
                names[id] = field.Path;
            }
        }

        _files[entry.Path] = names.Count == 0 ? ByName(fields) : names;
    }

    /// <summary>Uses the names of the table for a file whose fields have no identifiers.</summary>
    /// <param name="fields">Fields of the file.</param>
    /// <returns>Names by identifier, without fields that the file does not have.</returns>
    private Dictionary<int, IReadOnlyList<string>> ByName(IReadOnlyList<SchemaField> fields)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            _ = known.Add(string.Join('\n', field.Path));
        }

        var names = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var (id, path) in metadata.Names)
        {
            if (known.Contains(string.Join('\n', path)))
            {
                names[id] = path;
            }
        }

        return names;
    }
}
