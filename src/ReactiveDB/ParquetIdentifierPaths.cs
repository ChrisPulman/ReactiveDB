// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Translates physical paths using the original collection shapes before pruning.</summary>
/// <param name="schema">Complete validated schema.</param>
/// <param name="parents">Physical parent indices.</param>
internal sealed class ParquetIdentifierPaths(List<ParquetSchemaRow> schema, int[] parents)
{
    /// <summary>Logical edge for a materialized map key.</summary>
    internal const string MapKey = "key";

    /// <summary>Overrides for wrappers and ordered map components.</summary>
    private readonly Dictionary<int, string?> _names = [];

    /// <summary>Records logical wrappers and retains physical structure for partially selected collections.</summary>
    /// <param name="index">Original schema position.</param>
    /// <param name="pruned">Whether this subtree lost a leaf.</param>
    /// <param name="children">Number of retained direct children.</param>
    /// <returns>A schema entry for the decoder.</returns>
    internal ParquetSchemaRow Project(int index, bool pruned, int children)
    {
        var field = schema[index] with { ChildCount = children };
        var shape = ParquetCollectionShape.Resolve(schema, index);
        if (pruned)
        {
            // A reduced map need not have a key. A legacy repeated struct can also
            // become indistinguishable from a one-child LIST wrapper after pruning.
            return field with { ConvertedType = null, LogicalType = null };
        }

        if (shape is not null)
        {
            _names[shape.RepeatedIndex] = null;
            if (shape.ElementIndex is { } element)
            {
                _names[element] = null;
            }
            else
            {
                _names[shape.KeyIndex!.Value] = shape.ValueIndex.HasValue ? MapKey : null;
                if (shape.ValueIndex is { } value)
                {
                    _names[value] = "value";
                }
            }
        }

        return field;
    }

    /// <summary>Constructs one exact path without synthetic collection components.</summary>
    /// <param name="index">Original field position.</param>
    /// <returns>Decoded field names in root-first order.</returns>
    internal IReadOnlyList<string> Path(int index)
    {
        var path = new List<string>(schema[index].Depth);
        for (var current = index; current > 0; current = parents[current])
        {
            var name = _names.TryGetValue(current, out var replacement) ? replacement : schema[current].Name;
            if (name is not null)
            {
                path.Add(name);
            }
        }

        path.Reverse();
        return path;
    }
}
