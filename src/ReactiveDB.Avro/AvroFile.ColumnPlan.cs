// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates and binds indexed Avro field projections.</summary>
public static partial class AvroFile
{
    /// <summary>Copies a nonempty list of distinct case-sensitive field names.</summary>
    /// <param name="columns">Caller-owned requested field names.</param>
    /// <returns>An independent snapshot in requested output order.</returns>
    /// <exception cref="ArgumentNullException">The list or a field name is null.</exception>
    /// <exception cref="ArgumentException">The list is empty or a name is blank or duplicated.</exception>
    private static string[] SnapshotColumns(IReadOnlyList<string> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Count == 0)
        {
            throw new ArgumentException("An Avro projection requires at least one field.", nameof(columns));
        }

        var snapshot = new string[columns.Count];
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < snapshot.Length; index++)
        {
            var name = columns[index];
            ArgumentNullException.ThrowIfNull(name, nameof(columns));
            ArgumentException.ThrowIfNullOrWhiteSpace(name, nameof(columns));
            if (!names.Add(name))
            {
                throw new ArgumentException("Avro projection fields must be distinct.", nameof(columns));
            }

            snapshot[index] = name;
        }

        return snapshot;
    }

    /// <summary>Maps each writer field to its requested output position or the skip sentinel.</summary>
    /// <param name="schema">Validated writer record schema.</param>
    /// <param name="columns">Validated requested field snapshot.</param>
    /// <returns>One output ordinal per writer field, with minus one for excluded fields.</returns>
    /// <exception cref="ArgumentException">A requested name is absent from the writer schema.</exception>
    private static int[] BindColumns(Node schema, string[] columns)
    {
        var requested = new Dictionary<string, int>(columns.Length, StringComparer.Ordinal);
        for (var index = 0; index < columns.Length; index++)
        {
            requested.Add(columns[index], index);
        }

        var result = new int[schema.Fields.Length];
        var matched = 0;
        for (var index = 0; index < result.Length; index++)
        {
            if (requested.TryGetValue(schema.Fields[index].Name, out var ordinal))
            {
                result[index] = ordinal;
                matched++;
            }
            else
            {
                result[index] = -1;
            }
        }

        if (matched != columns.Length)
        {
            throw new ArgumentException("An Avro projection field does not exist in the writer schema.", nameof(columns));
        }

        return result;
    }
}
