// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Resolves named Iceberg snapshots.</summary>
public static partial class IcebergTable
{
    /// <summary>Selects a named snapshot reference or the implicit main branch.</summary>
    /// <param name="root">Metadata root.</param>
    /// <param name="name">Case-sensitive reference name.</param>
    /// <param name="isBranch">Whether the reference is a branch, whose rows use the current table schema.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The selected identifier, or null for an empty main branch.</returns>
    /// <exception cref="FormatException">The reference is missing, malformed, or inconsistent.</exception>
    private static long? SelectReference(JsonElement root, string name, out bool isBranch, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var isMain = string.Equals(name, "main", StringComparison.Ordinal);
        isBranch = isMain;
        var selected = FindReference(root, name, ref isBranch, cancellationToken);
        if (isMain)
        {
            var current = OptionalInteger(root, "current-snapshot-id");
            if (current < -1)
            {
                throw new FormatException("Invalid Iceberg current snapshot identifier.");
            }

            current = current == -1 ? null : current;
            if (selected.HasValue && selected != current)
            {
                throw new FormatException("Iceberg main reference must match the current snapshot identifier.");
            }

            return current;
        }

        return selected ?? throw new FormatException("Requested Iceberg reference was not found.");
    }

    /// <summary>Matches a unique ordinal name without allocating a string for each reference.</summary>
    /// <param name="root">Metadata document.</param>
    /// <param name="name">Reference name.</param>
    /// <param name="isBranch">On input, whether a branch is required. On output, whether the selected reference is a branch.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The selected ID, or null if absent.</returns>
    /// <exception cref="FormatException">Malformed or duplicate reference.</exception>
    private static long? FindReference(JsonElement root, string name, ref bool isBranch, CancellationToken cancellationToken)
    {
        long? selected = null;
        if (root.TryGetProperty("refs", out var references))
        {
            if (references.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("Iceberg refs must be an object.");
            }

            foreach (var reference in references.EnumerateObject())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!reference.NameEquals(name))
                {
                    continue;
                }

                if (selected.HasValue)
                {
                    throw new FormatException("Duplicate Iceberg reference name.");
                }

                selected = ReferenceId(reference.Value, ref isBranch);
            }
        }

        return selected;
    }

    /// <summary>Validates the selected reference body.</summary>
    /// <param name="value">Reference metadata.</param>
    /// <param name="isBranch">On input, whether a branch is required. On output, whether the reference is a branch.</param>
    /// <returns>The referenced snapshot identifier.</returns>
    /// <exception cref="FormatException">Invalid reference.</exception>
    private static long ReferenceId(JsonElement value, ref bool isBranch)
    {
        var id = RequiredInteger(value, "snapshot-id");
        if (id < 0 || !value.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
        {
            throw new FormatException("Invalid Iceberg reference.");
        }

        var requiresBranch = isBranch;
        isBranch = type.ValueEquals("branch");
        if (!isBranch && (requiresBranch || !type.ValueEquals("tag")))
        {
            throw new FormatException("Invalid Iceberg reference type.");
        }

        return id;
    }
}
