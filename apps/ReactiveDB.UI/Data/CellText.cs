// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data;

/// <summary>Formats stored values for display, clipboard text and interchange.</summary>
internal static class CellText
{
    /// <summary>Characters shown in one grid cell.</summary>
    internal const int DisplayLength = 200;

    /// <summary>Largest nesting level rendered from a collection.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Bytes shown before a binary value is abbreviated.</summary>
    private const int DisplayBytes = 64;

    /// <summary>Line break characters replaced in a single-line cell.</summary>
    private static readonly SearchValues<char> LineBreaks = SearchValues.Create("\r\n\t");

    /// <summary>Types aligned to the right.</summary>
    private static readonly HashSet<Type> Numeric =
    [
        typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(float), typeof(short), typeof(byte), typeof(sbyte), typeof(ushort), typeof(uint),
        typeof(ulong), typeof(Half), typeof(Int128), typeof(UInt128), typeof(System.Numerics.BigInteger), typeof(ExactDecimal), typeof(AvroDecimal),
        typeof(OrcDecimal),
    ];

    /// <summary>Formats a bounded single-line preview.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Text for a grid cell.</returns>
    internal static string Preview(object? value)
    {
        var text = value switch
        {
            string stored => stored,
            byte[] bytes when bytes.Length > DisplayBytes => $"{Hex(bytes.AsSpan(0, DisplayBytes))}… ({bytes.Length:N0} bytes)",
            Blob blob when blob.Bytes.Length > DisplayBytes => $"{Hex(blob.Bytes[..DisplayBytes])}… ({blob.Bytes.Length:N0} bytes)",
            _ => Format(value),
        };
        var shortened = text.Length > DisplayLength ? string.Concat(text.AsSpan(0, DisplayLength), "…") : text;
        return shortened.AsSpan().ContainsAny(LineBreaks)
            ? shortened.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
            : shortened;
    }

    /// <summary>Formats a complete value using invariant culture.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Lossless text for scalar values and JSON-like text for collections.</returns>
    internal static string Format(object? value) => value switch
    {
        null => string.Empty,
        string text => text,
        bool flag => flag ? "true" : "false",
        IFormattable formattable => formattable.ToString(Pattern(value), CultureInfo.InvariantCulture),
        _ => FormatSequence(value),
    };

    /// <summary>Reports whether a value reads better aligned to the right.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Whether the value is numeric.</returns>
    internal static bool IsNumeric(object? value) => value is not null && Numeric.Contains(value.GetType());

    /// <summary>Formats binary values and collections.</summary>
    /// <param name="value">Value without its own format.</param>
    /// <returns>Complete text.</returns>
    private static string FormatSequence(object value) => value switch
    {
        byte[] bytes => Hex(bytes),
        Blob blob => Hex(blob.Bytes),
        IEnumerable => Collection(value),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Selects a sortable format for temporal values.</summary>
    /// <param name="value">Formattable value.</param>
    /// <returns>The format, or null for the default.</returns>
    private static string? Pattern(object value) => value switch
    {
        DateTime time when TimeOnly.FromDateTime(time) == TimeOnly.MinValue => "yyyy-MM-dd",
        DateTime => "yyyy-MM-dd HH:mm:ss.FFFFFFF",
        DateTimeOffset => "yyyy-MM-dd HH:mm:ss.FFFFFFFzzz",
        DateOnly => "yyyy-MM-dd",
        TimeOnly => "HH:mm:ss.FFFFFFF",
        _ => null,
    };

    /// <summary>Formats bytes as SQL-style hexadecimal.</summary>
    /// <param name="bytes">Binary value.</param>
    /// <returns>Prefixed hexadecimal text.</returns>
    private static string Hex(ReadOnlySpan<byte> bytes) => $"0x{Convert.ToHexString(bytes)}";

    /// <summary>Formats a nested value.</summary>
    /// <param name="value">List or map.</param>
    /// <returns>JSON-like text.</returns>
    private static string Collection(object value)
    {
        var text = new StringBuilder();
        Append(text, value, 0);
        return text.ToString();
    }

    /// <summary>Appends a nested value, quoting text and bounding recursion.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="value">Current value.</param>
    /// <param name="depth">Current nesting.</param>
    private static void Append(StringBuilder text, object? value, int depth)
    {
        switch (value)
        {
            case null:
            {
                _ = text.Append("null");
                break;
            }

            case string or DateTime or DateTimeOffset or DateOnly or TimeOnly or Guid:
            {
                _ = text.Append('"').Append(Format(value)).Append('"');
                break;
            }

            case IEnumerable when depth == MaximumDepth:
            {
                _ = text.Append('…');
                break;
            }

            case IEnumerable<KeyValuePair<string, object?>> map:
            {
                AppendMap(text, map, depth);
                break;
            }

            case IEnumerable list:
            {
                AppendList(text, list, depth);
                break;
            }

            default:
            {
                _ = text.Append(Format(value));
                break;
            }
        }
    }

    /// <summary>Appends named fields.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="map">Fields.</param>
    /// <param name="depth">Current nesting.</param>
    private static void AppendMap(StringBuilder text, IEnumerable<KeyValuePair<string, object?>> map, int depth)
    {
        var separator = "{";
        foreach (var (name, item) in map)
        {
            _ = text.Append(separator).Append('"').Append(name).Append("\": ");
            Append(text, item, depth + 1);
            separator = ", ";
        }

        _ = text.Append(separator is "{" ? "{}" : "}");
    }

    /// <summary>Appends list elements.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="list">Elements.</param>
    /// <param name="depth">Current nesting.</param>
    private static void AppendList(StringBuilder text, IEnumerable list, int depth)
    {
        var separator = "[";
        foreach (var item in list)
        {
            _ = text.Append(separator);
            Append(text, item, depth + 1);
            separator = ", ";
        }

        _ = text.Append(separator is "[" ? "[]" : "]");
    }
}
