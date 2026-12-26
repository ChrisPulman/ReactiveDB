// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Converts nested list elements to their declared leaf type before storage.</summary>
internal static class SqlListType
{
    /// <summary>Bounds nesting below the JSON reader limit, including journal envelopes.</summary>
    internal const int MaximumDepth = 32;

    /// <summary>Creates a converter for a scalar or list declaration.</summary>
    /// <param name="scalar">Conversion for non-null leaf values.</param>
    /// <param name="suffix">Bracketed dimensions in declaration order.</param>
    /// <param name="reportFailurePath">Whether to throw with the path of a failed conversion.</param>
    /// <param name="compositePath">Whether to preserve composite conversion paths.</param>
    /// <returns>Converter that owns a read-only copy of each list level.</returns>
    /// <exception cref="FormatException">Too many nested lists or a reported conversion failure.</exception>
    internal static Func<object, object?> Bind(Func<object, object?> scalar, ReadOnlySpan<char> suffix, bool reportFailurePath, bool compositePath = false)
    {
        if (suffix.IsWhiteSpace())
        {
            return scalar;
        }

        var shape = Parse(suffix);
        return value =>
        {
            string? path = null;
            var result = ConvertList(value, scalar, shape, reportFailurePath, compositePath, ref path);
            return result is null && reportFailurePath
                ? throw new FormatException($"Cannot convert list element at ${path}.")
                : result;
        };
    }

    /// <summary>Parses validated bracket pairs once, using zero for a variable length.</summary>
    /// <param name="suffix">Dimensions from the column or cast grammar.</param>
    /// <returns>Lengths in declaration order.</returns>
    /// <exception cref="FormatException">A dimension or the nesting depth exceeds supported bounds.</exception>
    private static int[] Parse(ReadOnlySpan<char> suffix)
    {
        Span<int> lengths = stackalloc int[MaximumDepth];
        var count = 0;
        while (!suffix.IsEmpty)
        {
            if (count == MaximumDepth)
            {
                throw new FormatException("List type exceeds the supported nesting depth.");
            }

            var end = suffix.IndexOf(']');
            var width = suffix[1..end].Trim();
            var size = 0;
            if (!width.IsEmpty && (!int.TryParse(width, NumberStyles.None, CultureInfo.InvariantCulture, out size) || size <= 0 || size > Array.MaxLength))
            {
                throw new FormatException("Expected a positive array length.");
            }

            lengths[count] = size;
            count++;
            suffix = suffix[(end + 1)..].TrimStart();
        }

        return lengths[..count].ToArray();
    }

    /// <summary>Copies elements in order without retaining caller-owned buffers.</summary>
    /// <param name="value">Input at this depth.</param>
    /// <param name="scalar">Bound leaf conversion.</param>
    /// <param name="shape">Remaining list levels.</param>
    /// <param name="reportFailurePath">Whether to record the path of a failed conversion.</param>
    /// <param name="compositePath">Whether to preserve composite conversion paths.</param>
    /// <param name="path">Path relative to this list on failure.</param>
    /// <returns>A list, or null if any conversion fails.</returns>
    private static System.Collections.ObjectModel.ReadOnlyCollection<object?>? ConvertList(
        object value,
        Func<object, object?> scalar,
        ReadOnlySpan<int> shape,
        bool reportFailurePath,
        bool compositePath,
        ref string? path)
    {
        if (value is not IList list || value is byte[])
        {
            return InvalidContainer(compositePath);
        }

        if (shape[^1] != 0 && list.Count != shape[^1])
        {
            return null;
        }

        var result = new object?[list.Count];
        for (var i = 0; i < result.Length; i++)
        {
            if (list[i] is not { } item)
            {
                continue;
            }

            try
            {
                result[i] = shape.Length == 1 ? ConvertLeaf(item, scalar) : ConvertList(item, scalar, shape[..^1], reportFailurePath, compositePath, ref path);
            }
            catch (FormatException error)
            {
                throw SqlConversionPath.Index(i, error);
            }

            if (result[i] is not null)
            {
                continue;
            }

            ReportFailure(i, compositePath, reportFailurePath, ref path);
            return null;
        }

        return Wrap(result, shape[^1]);

        static System.Collections.ObjectModel.ReadOnlyCollection<object?>? InvalidContainer(bool nested) =>
            nested ? throw SqlConversionPath.Shape("Expected a list or array.") : null;

        static System.Collections.ObjectModel.ReadOnlyCollection<object?> Wrap(object?[] items, int width) =>
            width == 0 ? Array.AsReadOnly(items) : new SqlFixedArray(items);
    }

    /// <summary>Identifies a failed element according to the bound target.</summary>
    /// <param name="index">Zero-based position.</param>
    /// <param name="compositePath">Whether a composite field encloses the element.</param>
    /// <param name="reportFailurePath">Whether to record a scalar list path.</param>
    /// <param name="path">Path relative to this list.</param>
    private static void ReportFailure(int index, bool compositePath, bool reportFailurePath, ref string? path)
    {
        if (compositePath)
        {
            throw SqlConversionPath.Index(index, new("Cannot convert list element."));
        }

        if (reportFailurePath)
        {
            path = string.Create(CultureInfo.InvariantCulture, $"[{index + 1}]{path}");
        }
    }

    /// <summary>Rejects a nested collection where a scalar other than a variant was declared.</summary>
    /// <param name="item">Source element.</param>
    /// <param name="scalar">Leaf converter.</param>
    /// <returns>Converted element or null on failure.</returns>
    private static object? ConvertLeaf(object item, Func<object, object?> scalar) =>
        item is IList and not byte[] && scalar.Target is not SqlTupleType && scalar != Variant.Create ? null : scalar(item);
}
