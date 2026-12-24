// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds equality field identifiers to immutable record component paths.</summary>
internal sealed class IcebergEqualityBinding
{
    /// <summary>The maximum supported field component depth.</summary>
    private const int MaximumDepth = 64;

    /// <summary>The copied component paths, with null entries for absent data fields.</summary>
    private readonly string[]?[] _paths;

    /// <summary>Initializes a new instance of the <see cref="IcebergEqualityBinding"/> class.</summary>
    /// <param name="path">The data or delete file path.</param>
    /// <param name="ids">The ordered equality field identifiers.</param>
    /// <param name="resolve">Resolves identifiers within the file schema.</param>
    /// <param name="deleteFile">Whether every identifier must exist in the file.</param>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="FormatException">A resolved path is invalid or duplicated.</exception>
    internal IcebergEqualityBinding(string path, int[] ids, Func<string, int, IReadOnlyList<string>?> resolve, bool deleteFile)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(resolve);
        _paths = new string[]?[ids.Length];
        for (var index = 0; index < ids.Length; index++)
        {
            var copy = CopyPath(resolve(path, ids[index]), deleteFile);
            if (copy is not null)
            {
                ValidateUniquePath(copy, index);
            }

            _paths[index] = copy;
        }
    }

    /// <summary>Reads the bound equality values from a record.</summary>
    /// <param name="row">The record whose component names are compared ordinally.</param>
    /// <param name="destination">The destination for values in equality identifier order.</param>
    /// <exception cref="ArgumentNullException">The row or destination is null.</exception>
    /// <exception cref="ArgumentException">The destination cannot hold every equality field.</exception>
    /// <exception cref="FormatException">A present field path is missing or crosses a non-record value.</exception>
    internal void Read(IReadOnlyDictionary<string, object?> row, object?[] destination)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(destination);
        if (destination.Length < _paths.Length)
        {
            throw new ArgumentException("The destination cannot hold every equality field.", nameof(destination));
        }

        for (var index = 0; index < _paths.Length; index++)
        {
            destination[index] = _paths[index] is { } components ? ReadValue(row, components) : null;
        }
    }

    /// <summary>Copies and validates a resolved schema path.</summary>
    /// <param name="components">The resolved components, or null for an absent field.</param>
    /// <param name="deleteFile">Whether the field must be present.</param>
    /// <returns>The copied path, or null for an absent data field.</returns>
    /// <exception cref="FormatException">The path is invalid or a delete field is absent.</exception>
    private static string[]? CopyPath(IReadOnlyList<string>? components, bool deleteFile)
    {
        if (components is null)
        {
            if (deleteFile)
            {
                throw new FormatException("An Iceberg equality delete field is absent from its file schema.");
            }

            return null;
        }

        if (components.Count is < 1 or > MaximumDepth)
        {
            throw new FormatException("An Iceberg equality field path must contain between one and 64 components.");
        }

        var copy = new string[components.Count];
        for (var component = 0; component < copy.Length; component++)
        {
            copy[component] = components[component];
            if (string.IsNullOrEmpty(copy[component]))
            {
                throw new FormatException("An Iceberg equality field path contains an invalid component.");
            }
        }

        return copy;
    }

    /// <summary>Reads one field without allocating an intermediate record.</summary>
    /// <param name="row">The source record.</param>
    /// <param name="components">The validated field components.</param>
    /// <returns>The field value, including null for a null ancestor.</returns>
    /// <exception cref="FormatException">The path is missing or crosses a non-record value.</exception>
    private static object? ReadValue(IReadOnlyDictionary<string, object?> row, string[] components)
    {
        object? value = row;
        foreach (var component in components)
        {
            if (value is null)
            {
                return null;
            }

            if (value is not IReadOnlyDictionary<string, object?> record)
            {
                throw new FormatException("An Iceberg equality field path crosses a non-record value.");
            }

            if (!record.TryGetValue(component, out value))
            {
                throw new FormatException("An Iceberg equality field path is missing from the record.");
            }
        }

        return value;
    }

    /// <summary>Rejects aliases that bind two equality identifiers to the same path.</summary>
    /// <param name="copy">The new component path.</param>
    /// <param name="count">The number of previously bound paths.</param>
    /// <exception cref="FormatException">The component path is already bound.</exception>
    private void ValidateUniquePath(string[] copy, int count)
    {
        for (var previous = 0; previous < count; previous++)
        {
            if (_paths[previous] is { } existing && existing.SequenceEqual(copy, StringComparer.Ordinal))
            {
                throw new FormatException("Iceberg equality field paths must be unique.");
            }
        }
    }
}
