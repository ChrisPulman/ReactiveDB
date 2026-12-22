// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Shares SQL slice evaluation between function calls and bracket expressions.</summary>
internal static class SqlSlice
{
    /// <summary>Preserves source metadata and distinguishes omitted readers from SQL nulls.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="source">Collection or text.</param>
    /// <param name="begin">Optional first position.</param>
    /// <param name="end">Optional last position.</param>
    /// <param name="step">Optional stride.</param>
    /// <returns>Bound range reader.</returns>
    internal static Func<T, object?> Bind<T>(Func<T, object?> source, Func<T, object?>? begin, Func<T, object?>? end, Func<T, object?>? step)
    {
        var type = SqlTypeInspection.Declaration(source) == "VARCHAR" ? "VARCHAR" : SqlCollectionDeclaration.List(source);
        Func<T, object?> reader = row =>
        {
            var value = source(row);
            var first = begin?.Invoke(row);
            var last = end?.Invoke(row);
            var stride = step?.Invoke(row);
            return value is null || (begin is not null && first is null) || (end is not null && last is null) || (step is not null && stride is null)
                ? null
                : Slice(value, Bound(first), Bound(last), Bound(stride) ?? 1L);
        };
        return SqlDeclaredReader<T>.Bind(reader, type);
    }

    /// <summary>Converts an explicit endpoint using the sequence functions' integer convention.</summary>
    /// <param name="value">Evaluated endpoint or an omitted argument.</param>
    /// <returns>Signed index.</returns>
    /// <exception cref="FormatException">The value is not a representable index.</exception>
    private static long? Bound(object? value)
    {
        try
        {
            return value is null ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }
        catch (Exception error) when (error is InvalidCastException or OverflowException)
        {
            throw new FormatException("Expected a signed integer slice bound.", error);
        }
    }

    /// <summary>Materializes only the selected elements in traversal order.</summary>
    /// <param name="source">Text or list.</param>
    /// <param name="begin">First endpoint.</param>
    /// <param name="end">Last endpoint.</param>
    /// <param name="step">Stride.</param>
    /// <returns>String or detached read-only list.</returns>
    private static object Slice(object source, long? begin, long? end, long step)
    {
        if (source is string text)
        {
            return SqlTextSlice.Slice(text, begin, end, step);
        }

        var list = SqlList.List(source);
        var range = SqlSliceRange.Create(list.Count, begin, end, step);
        var values = new object?[range.Count];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = list[(int)(range.Start + (index * step))];
        }

        return Array.AsReadOnly(values);
    }
}
