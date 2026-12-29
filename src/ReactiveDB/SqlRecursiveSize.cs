// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Charges logical candidate bytes incrementally, including shared subtrees.</summary>
/// <param name="remaining">Remaining byte budget.</param>
/// <param name="token">Enumeration cancellation.</param>
internal ref struct SqlRecursiveSize(long remaining, CancellationToken token)
{
    /// <summary>Row and container header or a fixed-width scalar.</summary>
    private const int Header = 16;

    /// <summary>Bytes in one value slot.</summary>
    private const int Slot = 8;

    /// <summary>Unused byte budget.</summary>
    private long _remaining = remaining;

    /// <summary>Measures one row without allocating a serialization buffer.</summary>
    /// <param name="names">Bound column layout.</param>
    /// <param name="row">Candidate row.</param>
    /// <param name="remaining">Remaining byte budget.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Logical bytes spent.</returns>
    internal static long Measure(string[] names, IReadOnlyDictionary<string, object?> row, long remaining, CancellationToken token)
    {
        var counter = new SqlRecursiveSize(remaining, token);
        token.ThrowIfCancellationRequested();
        counter.Spend(Header);
        foreach (var name in names)
        {
            counter.Spend(Slot + ((long)name.Length * sizeof(char)));
            counter.Value(row[name], 1);
        }

        return remaining - counter._remaining;
    }

    /// <summary>Measures the logical payload of a retained SQL value, including nested fields.</summary>
    /// <param name="value">Retained input.</param>
    /// <returns>Logical payload bytes.</returns>
    internal static long MeasureValue(object? value)
    {
        var counter = new SqlRecursiveSize(long.MaxValue, CancellationToken.None);
        counter.Value(value, 1);
        return long.MaxValue - counter._remaining;
    }

    /// <summary>Computes the logical size of one scalar.</summary>
    /// <param name="value">Scalar payload.</param>
    /// <returns>Payload bytes.</returns>
    private static long Scalar(object? value) => value switch
    {
        null => 0,
        string text => (long)text.Length * sizeof(char),
        Blob blob => blob.Bytes.Length,
        BitString bits => bits.Bytes.Length,
        BigInteger integer => integer.GetByteCount(),
        ExactDecimal => Header + sizeof(int),
        _ => Header,
    };

    /// <summary>Accounts for a payload before descending further.</summary>
    /// <param name="bytes">Logical payload size.</param>
    /// <exception cref="InvalidOperationException">The remaining budget was exceeded.</exception>
    private void Spend(long bytes)
    {
        _remaining -= bytes;
        if (_remaining < 0)
        {
            throw new InvalidOperationException("Recursive query exceeded recursive_max_bytes.");
        }
    }

    /// <summary>Measures named fields and their slots.</summary>
    /// <param name="fields">Row or struct.</param>
    /// <param name="depth">Nesting depth.</param>
    private void Fields(IReadOnlyDictionary<string, object?> fields, int depth)
    {
        token.ThrowIfCancellationRequested();
        Spend(Header);
        foreach (var field in fields)
        {
            Spend(Slot + ((long)field.Key.Length * sizeof(char)));
            Value(field.Value, depth + 1);
        }
    }

    /// <summary>Charges a scalar or visits all elements in a composite.</summary>
    /// <param name="value">Field or element.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <exception cref="InvalidOperationException">The nesting limit was exceeded.</exception>
    private void Value(object? value, int depth)
    {
        const int maximumDepth = 32;
        token.ThrowIfCancellationRequested();
        if (depth > maximumDepth)
        {
            throw new InvalidOperationException("recursive_max_bytes cannot measure nested values deeper than 32 levels.");
        }

        // Common scalars skip the interface checks for composite values.
        if (value is null or string or long or int or double)
        {
            Spend(Scalar(value));
            return;
        }

        switch (value)
        {
            case IReadOnlyDictionary<string, object?> fields:
                {
                    Fields(fields, depth);
                    break;
                }

            case Variant variant:
                {
                    Spend(Header);
                    Value(variant.Value, depth + 1);
                    break;
                }

            case SqlUnion.Value union:
                {
                    Spend(Header + ((long)union.Label.Length * sizeof(char)));
                    Value(union.Member, depth + 1);
                    break;
                }

            default:
                {
                    Payload(value, depth);
                    break;
                }
        }
    }

    /// <summary>Visits collection elements or charges a scalar directly.</summary>
    /// <param name="value">Field payload.</param>
    /// <param name="depth">Current nesting depth.</param>
    private void Payload(object? value, int depth)
    {
        switch (value)
        {
            case SqlMap map:
                {
                    Spend(Header + ((long)map.Count * Header));
                    for (var index = 0; index < map.Count; index++)
                    {
                        var entry = map[index];
                        Value(entry.Key, depth + 1);
                        Value(entry.Value, depth + 1);
                    }

                    break;
                }

            case byte[] bytes:
                {
                    Spend(bytes.LongLength);
                    break;
                }

            case IReadOnlyList<object?> tuple:
                {
                    Spend(Header + ((long)tuple.Count * Slot));
                    for (var index = 0; index < tuple.Count; index++)
                    {
                        Value(tuple[index], depth + 1);
                    }

                    break;
                }

            case IList list:
                {
                    Spend(Header + ((long)list.Count * Slot));
                    for (var index = 0; index < list.Count; index++)
                    {
                        Value(list[index], depth + 1);
                    }

                    break;
                }

            default:
                {
                    Spend(Scalar(value));
                    break;
                }
        }
    }
}
