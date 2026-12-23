// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Formats supported worksheet cell values.</summary>
internal static class ExcelCells
{
    /// <summary>Appends a cell without a coordinate attribute.</summary>
    /// <param name="buffer">Destination XML buffer.</param>
    /// <param name="value">Supported scalar value or null.</param>
    /// <param name="typed">Write native temporal cells.</param>
    /// <exception cref="ArgumentException">The value is unsupported or nonfinite.</exception>
    internal static void Append(StringBuilder buffer, object? value, bool typed) =>
        _ = value switch
        {
            null => buffer.Append("<c/>"),
            bool boolean => buffer.Append(boolean ? "<c t=\"b\"><v>1</v></c>" : "<c t=\"b\"><v>0</v></c>"),
            string text => AppendText(buffer, text),
            DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan when typed => AppendTemporal(buffer, value),
            DateTime or DateTimeOffset or DateOnly or TimeOnly => AppendText(buffer, ((IFormattable)value).ToString("O", CultureInfo.InvariantCulture)),
            _ => AppendNumericCell(buffer, value),
        };

    /// <summary>Writes a styled serial without intermediate cell text.</summary>
    /// <param name="buffer">Destination buffer.</param>
    /// <param name="value">Temporal value.</param>
    /// <returns>The updated buffer.</returns>
    private static StringBuilder AppendTemporal(StringBuilder buffer, object value)
    {
        var (style, number) = ExcelSerial.Encode(value);
        return buffer.Append(CultureInfo.InvariantCulture, $"<c s=\"{style}\"><v>{number}</v></c>");
    }

    /// <summary>Validates numeric cells before formatting.</summary>
    /// <param name="buffer">Destination XML buffer.</param>
    /// <param name="value">Candidate number.</param>
    /// <returns>The updated buffer.</returns>
    /// <exception cref="ArgumentException">Unsupported value or nonfinite number.</exception>
    private static StringBuilder AppendNumericCell(StringBuilder buffer, object value) =>
        value switch
        {
            float number when float.IsFinite(number) => AppendNumber(buffer, value),
            double number when double.IsFinite(number) => AppendNumber(buffer, value),
            byte or sbyte or short or ushort or int or uint or long or ulong or decimal => AppendNumber(buffer, value),
            _ => throw new ArgumentException("The cell value must be a supported scalar and numbers must be finite.", nameof(value)),
        };

    /// <summary>Appends an invariant numeric value.</summary>
    /// <param name="buffer">Destination XML buffer.</param>
    /// <param name="value">Numeric value.</param>
    /// <returns>The updated buffer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static StringBuilder AppendNumber(StringBuilder buffer, object value) =>
        buffer.Append(CultureInfo.InvariantCulture, $"<c><v>{value}</v></c>");

    /// <summary>Appends a whitespace-preserving inline string.</summary>
    /// <param name="buffer">Destination XML buffer.</param>
    /// <param name="text">Unescaped cell text.</param>
    /// <returns>The updated buffer.</returns>
    private static StringBuilder AppendText(StringBuilder buffer, string text)
    {
        _ = buffer.Append("<c t=\"inlineStr\"><is><t xml:space=\"preserve\">");
        ExcelText.Append(buffer, text);
        return buffer.Append("</t></is></c>");
    }
}
