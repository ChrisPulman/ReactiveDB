// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Projects a child and allows an enclosing cast to consume the frozen value directly.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="root">Bound parent.</param>
/// <param name="selector">Bound member or position.</param>
internal sealed class SqlVariantExtraction<T>(Func<T, object?> root, Func<T, object?> selector)
{
    /// <summary>Preserves the difference between a missing child and an embedded null.</summary>
    /// <param name="row">Input row.</param>
    /// <returns>A wrapped node or SQL null.</returns>
    internal object? Read(T row) =>
        root(row) is { } value && selector(row) is { } field ? SqlVariantPath.Extract(Variant.Create(value).Value, field) : null;

    /// <summary>Returns the unwrapped scalar for direct conversion.</summary>
    /// <param name="row">Input row.</param>
    /// <returns>The selected payload or null.</returns>
    internal object? ReadValue(T row)
    {
        if (root(row) is not { } value || selector(row) is not { } field)
        {
            return null;
        }

        var parent = Variant.Create(value).Value;
        if (field is string key && parent is IReadOnlyDictionary<string, object?> fields)
        {
            return fields.TryGetValue(key, out var item) ? item : null;
        }

        return SqlVariantPath.Extract(parent, field)?.Value;
    }
}
