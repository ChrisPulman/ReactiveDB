// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Binds inspection and containment functions over immutable variant nodes.</summary>
internal static class SqlVariantFunctions
{
    /// <summary>Two operands.</summary>
    private const int Pair = 2;

    /// <summary>Returns the canonical frozen tree.</summary>
    private const string Normalize = "VARIANT_NORMALIZE";

    /// <summary>Produces an order-preserving binary key.</summary>
    private const string Comparator = "VARIANT_COMPARATOR";

    /// <summary>Detailed type inspection.</summary>
    private const string Detail = "VARIANT_TYPEOF";

    /// <summary>Direct member extraction.</summary>
    private const string Extract = "VARIANT_EXTRACT";

    /// <summary>Structural containment.</summary>
    private const string Contains = "VARIANT_CONTAINS";

    /// <summary>Existence predicate.</summary>
    private const string Exists = "VARIANT_EXISTS";

    /// <summary>Text extraction.</summary>
    private const string Text = "VARIANT_EXTRACT_STRING";

    /// <summary>Array length.</summary>
    private const string Length = "VARIANT_ARRAY_LENGTH";

    /// <summary>Object keys.</summary>
    private const string Keys = "VARIANT_KEYS";

    /// <summary>Binds a scalar operation or defers to other registries.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound inputs.</param>
    /// <returns>Value reader.</returns>
    /// <exception cref="FormatException">Incorrect argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        var valid = Arity(name, args.Count);
        if (valid is null)
        {
            return null;
        }

        if (!valid.Value)
        {
            throw new FormatException($"Invalid arguments to {name}.");
        }

        var root = args[0];
        if (args.Count == 1)
        {
            if (name == Normalize)
            {
                return SqlDeclaredReader<T>.Bind(row => root(row) is { } value ? Variant.Create(value) : null, "VARIANT");
            }

            if (name == Comparator)
            {
                return SqlDeclaredReader<T>.Bind(row => root(row) is { } value ? SqlVariantKey.Create(Variant.Create(value).Value) : null, "BLOB");
            }

            return row => root(row) is { } value ? Inspect(name, Variant.Create(value).Value) : null;
        }

        var path = args[1];
        if (name == Extract)
        {
            return new SqlVariantExtraction<T>(root, path).Read;
        }

        return row => root(row) is { } value && path(row) is { } selector ? Evaluate(name, Variant.Create(value).Value, selector) : null;
    }

    /// <summary>Checks supported argument counts.</summary>
    /// <param name="name">Function.</param>
    /// <param name="count">Argument count.</param>
    /// <returns>Null for unrelated names.</returns>
    private static bool? Arity(string name, int count)
    {
        if (Unary(name))
        {
            return count == 1;
        }

        if (name == "VARIANT_TYPE" || name == Keys || name == Length)
        {
            return count is 1 or Pair;
        }

        return name == Extract || name == Text || name == Exists || name == Contains ? count == Pair : null;
    }

    /// <summary>Checks single argument operations.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether exactly one input is required.</returns>
    private static bool Unary(string name) => name is Detail or Normalize or Comparator;

    /// <summary>Evaluates direct extraction, containment and path lists.</summary>
    /// <param name="name">Function.</param>
    /// <param name="value">Payload.</param>
    /// <param name="selector">Second argument.</param>
    /// <returns>Result value.</returns>
    private static object? Evaluate(string name, object? value, object selector)
    {
        if (name == Contains)
        {
            return SqlVariantContains.Test(value, Variant.Create(selector).Value);
        }

        if (selector is not IList paths)
        {
            return Select(name, value, selector);
        }

        var results = new object?[paths.Count];
        for (var index = 0; index < results.Length; index++)
        {
            results[index] = paths[index] is { } path ? Select(name, value, path) : null;
        }

        return results;
    }

    /// <summary>Distinguishes a missing path from an embedded null.</summary>
    /// <param name="name">Function.</param>
    /// <param name="value">Root.</param>
    /// <param name="path">Path.</param>
    /// <returns>Path result.</returns>
    private static object? Select(string name, object? value, object path)
    {
        var exists = SqlVariantPath.TryGet(value, path, out var found);
        if (name == Exists)
        {
            return exists;
        }

        return exists ? Inspect(name, found) : null;
    }

    /// <summary>Evaluates an inspection function on a present node.</summary>
    /// <param name="name">Function.</param>
    /// <param name="value">Node.</param>
    /// <returns>Inspection result.</returns>
    private static object? Inspect(string name, object? value) => name switch
    {
        Detail => SqlVariantTypes.Detail(value),
        Keys => value is IReadOnlyDictionary<string, object?> fields ? new List<string>(fields.Keys).ToArray() : Array.Empty<string>(),
        Length => value is IReadOnlyList<object?> items ? (long)items.Count : 0L,
        Text => value is null ? null : SqlVariantText.Render(value),
        _ => SqlVariantTypes.Category(value),
    };
}
