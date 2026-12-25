// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Data.SqlTypes;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Data;

/// <summary>Formats stored values for display, clipboard text and interchange.</summary>
internal static class CellText
{
    /// <summary>Characters shown in one grid cell.</summary>
    internal const int DisplayLength = 200;

    /// <summary>Bytes shown before a binary value is abbreviated.</summary>
    private const int DisplayBytes = 16;

    /// <summary>Mark that text was shortened.</summary>
    private const char Ellipsis = '…';

    /// <summary>Characters that would break a single-line cell.</summary>
    private const string Breaks = "\r\n\t\v\f\0\u0085\u2028\u2029";

    /// <summary>Line break characters replaced in a single-line cell.</summary>
    private static readonly SearchValues<char> LineBreaks = SearchValues.Create(Breaks);

    /// <summary>Types aligned to the right.</summary>
    private static readonly HashSet<Type> Numeric =
    [
        typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(float), typeof(short), typeof(byte), typeof(sbyte), typeof(ushort), typeof(uint),
        typeof(ulong), typeof(Half), typeof(Int128), typeof(UInt128), typeof(System.Numerics.BigInteger), typeof(ExactDecimal), typeof(AvroDecimal),
        typeof(OrcDecimal), typeof(SqlDecimal), typeof(SqlMoney),
    ];

    /// <summary>Formats a bounded single-line preview. Only the visible part of a long value is formatted.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Text for a grid cell.</returns>
    internal static string Preview(object? value)
    {
        var text = value switch
        {
            byte[] { Length: > DisplayBytes } bytes => Abbreviate(bytes),
            Blob { Bytes.Length: > DisplayBytes } blob => Abbreviate(blob.Bytes),
            decimal number => CellNumber.Display(number),
            _ => Format(value, DisplayLength),
        };
        return text.AsSpan().ContainsAny(LineBreaks) ? Flatten(text) : text;
    }

    /// <summary>Formats a complete value using invariant culture.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Lossless text for scalar values and JSON-like text for collections.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Format(object? value) => Format(value, int.MaxValue);

    /// <summary>Formats the beginning of a value using invariant culture.</summary>
    /// <param name="value">Stored value.</param>
    /// <param name="limit">Characters to format before the text ends with an ellipsis.</param>
    /// <returns>The text, which has at most one character more than the limit.</returns>
    internal static string Format(object? value, int limit)
    {
        if (value is null)
        {
            return string.Empty;
        }

        if (CellScalar.Text(value) is { } text)
        {
            return Shorten(text, limit);
        }

        var printer = new CellPrinter(limit);
        printer.Append(value, 0);
        return Shorten(printer.ToString(), limit);
    }

    /// <summary>Reports whether a value reads better aligned to the right.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Whether the value is numeric.</returns>
    internal static bool IsNumeric(object? value) => value is StoredText stored ? stored.IsNumeric : value is not null && Numeric.Contains(value.GetType());

    /// <summary>Cuts text without splitting a character that needs two code units.</summary>
    /// <param name="text">Complete text.</param>
    /// <param name="limit">Characters to keep.</param>
    /// <returns>The text, ending with an ellipsis when it was cut.</returns>
    private static string Shorten(string text, int limit)
    {
        if (text.Length <= limit)
        {
            return text;
        }

        var length = limit > 0 && char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit;
        return string.Create(length + 1, text, static (target, source) =>
        {
            source.AsSpan(0, target.Length - 1).CopyTo(target);
            target[^1] = Ellipsis;
        });
    }

    /// <summary>Shows the first bytes and the size of a binary value.</summary>
    /// <param name="bytes">Binary value.</param>
    /// <returns>Short text.</returns>
    private static string Abbreviate(ReadOnlySpan<byte> bytes) => $"0x{Convert.ToHexString(bytes[..DisplayBytes])}{Ellipsis} ({bytes.Length:N0} bytes)";

    /// <summary>Replaces characters that would start another line.</summary>
    /// <param name="text">Text with line breaks.</param>
    /// <returns>Text for one line.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Flatten(string text) => string.Create(text.Length, text, static (target, source) =>
    {
        source.CopyTo(target);
        target.ReplaceAny(LineBreaks, ' ');
    });
}
