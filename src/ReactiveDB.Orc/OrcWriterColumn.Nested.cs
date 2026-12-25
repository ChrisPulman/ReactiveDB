// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Emits compact child streams for non-null nested values.</summary>
internal sealed partial class OrcWriterColumn
{
    /// <summary>Writes the physical payload for a present container.</summary>
    /// <param name="value">Value in the same representation returned by the reader.</param>
    /// <exception cref="InvalidDataException">The shape or tag is invalid.</exception>
    private void WriteNested(object value)
    {
        switch (value)
        {
            case object?[] list when _column.Kind == OrcColumnKind.List:
            {
                Length(list.Length);
                foreach (var item in list)
                {
                    Children[0].Add(item);
                }

                break;
            }

            case Dictionary<object, object?> map when _column.Kind == OrcColumnKind.Map:
            {
                WriteMap(map);
                break;
            }

            case Dictionary<string, object?> fields when _column.Kind == OrcColumnKind.Struct:
            {
                WriteFields(fields);
                break;
            }

            case OrcUnion variant when _column.Kind == OrcColumnKind.Union && variant.Tag < Children.Length:
            {
                _data.Byte(variant.Tag);
                Children[variant.Tag].Add(variant.Value);
                break;
            }

            default:
            {
                throw new InvalidDataException("Invalid nested ORC value or union tag.");
            }
        }
    }

    /// <summary>Emits parallel key and value sequences in enumeration order.</summary>
    /// <param name="map">Key/value pairs.</param>
    /// <exception cref="InvalidDataException">Key equality differs from the reader.</exception>
    private void WriteMap(Dictionary<object, object?> map)
    {
        if (map.Comparer != EqualityComparer<object>.Default)
        {
            throw new InvalidDataException("ORC maps require default key equality.");
        }

        Length(map.Count);
        foreach (var pair in map)
        {
            Children[0].Add(pair.Key);
            Children[1].Add(pair.Value);
        }
    }

    /// <summary>Uses schema order independently of dictionary insertion order.</summary>
    /// <param name="fields">Named values.</param>
    /// <exception cref="InvalidDataException">The fields do not match the schema.</exception>
    private void WriteFields(Dictionary<string, object?> fields)
    {
        if (fields.Count != Children.Length || (fields.Comparer != StringComparer.Ordinal && fields.Comparer != EqualityComparer<string>.Default))
        {
            throw new InvalidDataException("ORC structures require the declared fields and ordinal names.");
        }

        foreach (var child in Children)
        {
            if (!fields.TryGetValue(child.Column.Name, out var item))
            {
                throw new InvalidDataException("Missing ORC structure field.");
            }

            child.Add(item);
        }
    }

    /// <summary>Checks the total expanded size before consuming any items.</summary>
    /// <param name="count">Collection length.</param>
    /// <exception cref="InvalidDataException">Too many child entries in this stripe.</exception>
    private void Length(int count)
    {
        if (count > OrcFile.MaxValues - _elements)
        {
            throw new InvalidDataException("ORC collection exceeds the stripe element limit.");
        }

        _elements += count;
        _data.Unsigned((ulong)count);
    }
}
