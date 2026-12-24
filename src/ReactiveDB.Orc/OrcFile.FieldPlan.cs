// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Plans ORC column stream reads without renumbering physical type identifiers.</summary>
public static partial class OrcFile
{
    /// <summary>Maximum physical nesting level shared by planning and stripe decoding.</summary>
    private const int MaximumFieldDepth = 64;

    /// <summary>Creates one decoder layout and one stream mask for all stripes.</summary>
    /// <param name="types">Validated physical schema.</param>
    /// <param name="projection">Captured projection.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Output root, optional mask and decoder schema.</returns>
    private static (OrcType Root, bool[]? Included, IReadOnlyList<OrcType> Layout) BindProjection(
        IReadOnlyList<OrcType> types,
        (string[]? Names, OrcFieldSelection? Fields) projection,
        CancellationToken token)
    {
        if (projection.Fields is null)
        {
            var (root, mask) = Project(types, projection.Names);
            return (root, mask, types);
        }

        OrcType[] layout = [.. types];
        var included = new bool[layout.Length];
        CheckParents(layout, included, token);
        var plan = new FieldPlan(layout, included, token);
        plan.Select(0, projection.Fields, 0);
        return (layout[0], included, layout);
    }

    /// <summary>Rejects shared identifiers before projecting two different layouts onto one stream.</summary>
    /// <param name="layout">Physical schema with forward-only references.</param>
    /// <param name="seen">Temporary storage reused as the stream mask.</param>
    /// <param name="token">Read cancellation.</param>
    /// <exception cref="FormatException">Multiple edges target one physical column.</exception>
    private static void CheckParents(OrcType[] layout, bool[] seen, CancellationToken token)
    {
        foreach (var type in layout)
        {
            token.ThrowIfCancellationRequested();
            foreach (var child in type.Children)
            {
                if (seen[(int)child])
                {
                    throw new FormatException("An ORC column cannot belong to multiple fields.");
                }

                seen[(int)child] = true;
            }
        }

        Array.Clear(seen);
    }

    /// <summary>Indexes exact struct names and checks for ambiguous fields.</summary>
    /// <param name="type">Physical struct.</param>
    /// <returns>Physical identifiers by name.</returns>
    /// <exception cref="FormatException">A name occurs twice.</exception>
    private static Dictionary<string, ulong> IndexFields(OrcType type)
    {
        var ids = new Dictionary<string, ulong>(type.Children.Count, StringComparer.Ordinal);
        for (var field = 0; field < type.Children.Count; field++)
        {
            if (!ids.TryAdd(type.FieldNames[field], type.Children[field]))
            {
                throw new FormatException("Duplicate ORC field name.");
            }
        }

        return ids;
    }

    /// <summary>Binds paths to their ancestors and the requested subtrees.</summary>
    /// <param name="layout">Private copy of physical type descriptors.</param>
    /// <param name="included">Stream selection mask.</param>
    /// <param name="token">Read cancellation.</param>
    private sealed class FieldPlan(OrcType[] layout, bool[] included, CancellationToken token)
    {
        /// <summary>Marks a physical field and resolves any requested descendants.</summary>
        /// <param name="id">Physical type index.</param>
        /// <param name="selection">Requested subtree, or null to retain the complete value.</param>
        /// <param name="depth">Physical depth including collections.</param>
        /// <exception cref="FormatException">The selected tree exceeds the depth limit.</exception>
        /// <exception cref="KeyNotFoundException">A segment cannot resolve to a struct field.</exception>
        internal void Select(int id, OrcFieldSelection? selection, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth > MaximumFieldDepth)
            {
                throw new FormatException("ORC projection exceeds the nesting limit.");
            }

            included[id] = true;
            var type = layout[id];
            if (selection is null)
            {
                foreach (var child in type.Children)
                {
                    Select((int)child, null, depth + 1);
                }

                return;
            }

            switch (type.Kind)
            {
                case StructKind:
                {
                    layout[id] = Structure(type, selection, depth);
                    break;
                }

                case ListKind:
                {
                    Select((int)type.Children[0], selection, depth + 1);
                    break;
                }

                case MapKind:
                {
                    Select((int)type.Children[0], null, depth + 1);
                    Select((int)type.Children[1], selection, depth + 1);
                    break;
                }

                default:
                    throw new KeyNotFoundException("A nested ORC path requires a struct field.");
            }
        }

        /// <summary>Restricts a struct to the requested field order.</summary>
        /// <param name="type">Original struct.</param>
        /// <param name="selection">Ordered child paths.</param>
        /// <param name="depth">Current physical depth.</param>
        /// <returns>Projected struct with original physical identifiers.</returns>
        private OrcType Structure(OrcType type, OrcFieldSelection selection, int depth)
        {
            var ids = IndexFields(type);
            var children = new ulong[selection.Names.Count];
            for (var index = 0; index < children.Length; index++)
            {
                var name = selection.Names[index];
                var child = selection[name];
                children[index] = ids[name];
                Select((int)children[index], child.Names.Count == 0 ? null : child, depth + 1);
            }

            return new(type.Kind, children, selection.Names);
        }
    }
}
