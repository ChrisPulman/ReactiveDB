// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Combines list and scalar values without changing source lists.</summary>
internal static class SqlListConcat
{
    /// <summary>Identifies the list concatenation aliases.</summary>
    /// <param name="name">Uppercase SQL name.</param>
    /// <returns>Whether the name binds to list concatenation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string name) => name is "LIST_CONCAT" or "LIST_CAT" or "ARRAY_CONCAT" or "ARRAY_CAT";

    /// <summary>Preserves a known element type when all non-null inputs agree.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Bound list operands.</param>
    /// <returns>Variable-length list declaration, or null when inference requires values.</returns>
    internal static string? Declaration<T>(List<Func<T, object?>> args)
    {
        string? element = null;
        foreach (var read in args)
        {
            if (SqlTypeInspection.Declaration(read) == "NULL")
            {
                continue;
            }

            var current = SqlCollectionDeclaration.Element(read);
            if (current is null)
            {
                return null;
            }

            if (current.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (element is not null && !element.Equals(current, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            element = current;
        }

        return element is null ? null : $"{element}[]";
    }

    /// <summary>Rejects mixing scalar and list values.</summary>
    /// <param name="mixed">Whether the previous kind differs.</param>
    /// <exception cref="FormatException">Kinds cannot be combined.</exception>
    internal static void Validate(bool mixed)
    {
        if (mixed)
        {
            throw new FormatException("Cannot concatenate lists and scalar values.");
        }
    }

    /// <summary>Concatenates two values using SQL operator semantics.</summary>
    /// <param name="left">First non-null value.</param>
    /// <param name="right">Second non-null value.</param>
    /// <returns>Combined list or text.</returns>
    internal static object Operator(object left, object right)
    {
        if (left is IList and not byte[] || right is IList and not byte[])
        {
            var a = SqlList.List(left);
            var b = SqlList.List(right);
            var result = new object?[checked(a.Count + b.Count)];
            a.CopyTo(result, 0);
            b.CopyTo(result, a.Count);
            return Array.AsReadOnly(result);
        }

        if (left is Blob or byte[] || right is Blob or byte[])
        {
            var prefix = SqlBlob.Bytes(left);
            var suffix = SqlBlob.Bytes(right);
            var bytes = new byte[checked(prefix.Length + suffix.Length)];
            prefix.CopyTo(bytes);
            suffix.CopyTo(bytes.AsSpan(prefix.Length));
            return new Blob(bytes);
        }

        return string.Concat(SqlMath.Text(left), SqlMath.Text(right));
    }

    /// <summary>Appends list elements to a mutable result.</summary>
    /// <param name="result">Destination.</param>
    /// <param name="source">Source list.</param>
    internal static void Append(List<object?> result, IList source)
    {
        for (var index = 0; index < source.Count; index++)
        {
            result.Add(source[index]);
        }
    }
}
