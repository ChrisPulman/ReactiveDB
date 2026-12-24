// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>An ordered snapshot of requested ORC field paths.</summary>
internal sealed class OrcFieldSelection
{
    /// <summary>Maximum number of segments in a requested path.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Direct children keyed by literal ordinal field name.</summary>
    private readonly Dictionary<string, OrcFieldSelection> _children = [];

    /// <summary>Direct child names in first-request order.</summary>
    private readonly List<string> _names = [];

    /// <summary>Whether this node selects the entire field.</summary>
    private bool _terminal;

    /// <summary>Initializes a new instance of the <see cref="OrcFieldSelection"/> class.</summary>
    private OrcFieldSelection() => Names = _names.AsReadOnly();

    /// <summary>Gets direct child names in first-request order.</summary>
    internal IReadOnlyList<string> Names { get; }

    /// <summary>Gets a direct child by its exact field name.</summary>
    /// <param name="name">Literal child name.</param>
    /// <returns>The child selection.</returns>
    internal OrcFieldSelection this[string name] => _children[name];

    /// <summary>Copies and validates requested paths into an ordered selection tree.</summary>
    /// <param name="paths">Requested literal field paths.</param>
    /// <returns>The independent selection snapshot.</returns>
    /// <exception cref="ArgumentNullException">The outer path list is null.</exception>
    /// <exception cref="ArgumentException">A path is invalid, duplicated, or overlaps a selected ancestor.</exception>
    internal static OrcFieldSelection Snapshot(IReadOnlyList<IReadOnlyList<string>> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var root = new OrcFieldSelection();
        foreach (var path in paths)
        {
            if (path is null || path.Count == 0 || path.Count > MaximumDepth)
            {
                throw new ArgumentException("Field paths must contain between one and 64 segments.", nameof(paths));
            }

            Insert(root, path);
        }

        return root;
    }

    /// <summary>Adds one validated path before the selection is published.</summary>
    /// <param name="root">Selection root under construction.</param>
    /// <param name="path">Path to add.</param>
    /// <exception cref="ArgumentException">A segment is null, or the path duplicates or overlaps another.</exception>
    private static void Insert(OrcFieldSelection root, IReadOnlyList<string> path)
    {
        var current = root;
        foreach (var segment in path)
        {
            if (current._terminal)
            {
                throw new ArgumentException("A selected field cannot also have selected descendants.", nameof(path));
            }

            if (segment is null)
            {
                throw new ArgumentException("Field path segments cannot be null.", nameof(path));
            }

            ref var child = ref CollectionsMarshal.GetValueRefOrAddDefault(current._children, segment, out var exists);
            if (!exists)
            {
                child = new();
                current._names.Add(segment);
            }

            current = child!;
        }

        if (current._terminal || current._children.Count != 0)
        {
            throw new ArgumentException("Field paths cannot be duplicated or overlap.", nameof(path));
        }

        current._terminal = true;
    }
}
