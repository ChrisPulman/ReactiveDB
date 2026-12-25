// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>
/// Adds up the memory of one object and of everything that it refers to. The garbage collector only knows the memory of the whole process, which
/// contains what other tests left behind.
/// </summary>
internal static class ObjectSize
{
    /// <summary>Bytes that every object has besides its fields.</summary>
    private const int Header = 16;

    /// <summary>Bytes of the length of a text or an array.</summary>
    private const int Length = 8;

    /// <summary>Adds up the memory of an object. Whatever it reaches in several ways counts once.</summary>
    /// <param name="root">Object, which nothing changes meanwhile.</param>
    /// <returns>The number of bytes, apart from the padding of the objects.</returns>
    internal static long Of(object root)
    {
        long bytes = 0;
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var open = new Stack<object>();
        open.Push(root);
        while (open.TryPop(out var item))
        {
            if (item is not MemberInfo && seen.Add(item))
            {
                bytes += Header + Read(item, open);
            }
        }

        return bytes;
    }

    /// <summary>Reads the contents of one object.</summary>
    /// <param name="item">Object.</param>
    /// <param name="open">Receives the objects that it refers to.</param>
    /// <returns>Its bytes without the header.</returns>
    private static long Read(object item, Stack<object> open)
    {
        if (item is string text)
        {
            return Length + ((long)text.Length * sizeof(char));
        }

        if (item is not Array array)
        {
            return ReadFields(item, open);
        }

        var element = array.GetType().GetElementType()!;
        if (!element.IsPrimitive)
        {
            foreach (var value in array)
            {
                Follow(element, value, open);
            }
        }

        return Length + (array.LongLength * RuntimeHelpers.SizeOf(element.TypeHandle));
    }

    /// <summary>Reads the fields of an object or of a value.</summary>
    /// <param name="item">Object or value.</param>
    /// <param name="open">Receives the objects that the fields refer to.</param>
    /// <returns>The bytes of the fields.</returns>
    private static long ReadFields(object item, Stack<object> open)
    {
        long bytes = 0;
        for (var type = item.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var field in type.GetTypeInfo().DeclaredFields)
            {
                if (field.IsStatic)
                {
                    continue;
                }

                bytes += RuntimeHelpers.SizeOf(field.FieldType.TypeHandle);
                if (field.FieldType is { IsPrimitive: false, IsPointer: false })
                {
                    Follow(field.FieldType, field.GetValue(item), open);
                }
            }
        }

        return bytes;
    }

    /// <summary>Goes on to what a field or an element holds. A value lies in the memory of its owner, so only its references count.</summary>
    /// <param name="type">Type of the field or element.</param>
    /// <param name="value">Contents, or null.</param>
    /// <param name="open">Receives the objects.</param>
    private static void Follow(Type type, object? value, Stack<object> open)
    {
        if (value is null)
        {
            return;
        }

        if (type.IsValueType)
        {
            _ = ReadFields(value, open);
            return;
        }

        open.Push(value);
    }
}
