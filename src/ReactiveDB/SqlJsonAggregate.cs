// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Finalizes JSON aggregate text.</summary>
internal static class SqlJsonAggregate
{
    /// <summary>Wraps JSON aggregate content.</summary>
    /// <param name="expression">Aggregate expression.</param>
    /// <param name="read">Content reader.</param>
    /// <returns>Final reader.</returns>
    internal static Func<object?[], object?> Wrap(string expression, Func<object?[], object?> read)
    {
        if (!expression.StartsWith("JSON_GROUP_", StringComparison.OrdinalIgnoreCase))
        {
            return read;
        }

        var array = expression.StartsWith("JSON_GROUP_ARRAY", StringComparison.OrdinalIgnoreCase);
        var open = array ? "[" : "{";
        var close = array ? "]" : "}";
        return values => read(values) is string text ? $"{open}{text}{close}" : null;
    }
}
