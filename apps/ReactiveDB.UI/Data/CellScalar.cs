// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using NpgsqlTypes;
using ReactiveDB.UI.Data.Results;

namespace ReactiveDB.UI.Data;

/// <summary>Formats values that are not collections.</summary>
internal static class CellScalar
{
    /// <summary>Text before the member of a printed union value.</summary>
    private const string UnionMember = ", Member = ";

    /// <summary>Text after the member of a printed union value.</summary>
    private const string UnionEnd = " }";

    /// <summary>Text shown for a union member that has no readable form outside the engine.</summary>
    private const string NestedMember = "(nested value)";

    /// <summary>Formats one value using invariant culture.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Lossless text, or null for lists and maps.</returns>
    internal static string? Text(object value) => value switch
    {
        string text => text,
        StoredText stored => stored.Text,
        bool flag => flag ? "true" : "false",
        byte[] bytes => Hex(bytes),
        Blob blob => Hex(blob.Bytes),
        BitArray bits => Bits(bits),
        IFormattable or TimeWithOffset => Formatted(value),
        AvroUnion or OrcUnion or Variant => null,
        IEnumerable when value.GetType().Namespace is not nameof(NpgsqlTypes) => null,
        _ => Duration(value) ?? File(value) ?? Other(value),
    };

    /// <summary>Formats a value that accepts a culture, choosing sortable text for times.</summary>
    /// <param name="value">Number, date or time.</param>
    /// <returns>Text in invariant culture.</returns>
    private static string Formatted(object value) => value switch
    {
        TimeWithOffset time => CellTime.Text(time),
        TimeSpan time => CellTime.Text(time),
        DateTime or DateTimeOffset or DateOnly or TimeOnly => Moment(value),
        _ => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
    };

    /// <summary>Formats an interval or a precise timestamp.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Readable text, or null for other values.</returns>
    private static string? Duration(object value) => value switch
    {
        Interval interval => CellTime.Text(interval),
        NpgsqlInterval interval => CellTime.Text(interval),
        NanosecondTimestamp time => CellTime.Text(time),
        _ => null,
    };

    /// <summary>Formats a date or time so that text order matches time order.</summary>
    /// <param name="value">Date or time.</param>
    /// <returns>Sortable text.</returns>
    private static string Moment(object value) => value switch
    {
        DateTime time when TimeOnly.FromDateTime(time) == TimeOnly.MinValue => time.ToString(CellTime.Day, CultureInfo.InvariantCulture),
        DateTime time => time.ToString(CellTime.Moment, CultureInfo.InvariantCulture),
        DateTimeOffset time => time.ToString($"{CellTime.Moment}zzz", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString(CellTime.Day, CultureInfo.InvariantCulture),
        _ => ((TimeOnly)value).ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
    };

    /// <summary>Formats a scalar decoded from a data file.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Exact text, or null for other values.</returns>
    private static string? File(object value) => value switch
    {
        AvroDuration duration => CellTime.Text(duration),
        OrcTimestamp time => CellTime.Text(time),
        AvroDecimal number => CellNumber.Scaled(number.UnscaledValue, number.Scale),
        OrcDecimal number => CellNumber.Scaled(number.UnscaledValue, number.Scale),
        AvroNanoseconds time => time.Value.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>Formats bytes as SQL-style hexadecimal.</summary>
    /// <param name="bytes">Binary value.</param>
    /// <returns>Prefixed hexadecimal text.</returns>
    private static string Hex(ReadOnlySpan<byte> bytes) => $"0x{Convert.ToHexString(bytes)}";

    /// <summary>Formats a bit string.</summary>
    /// <param name="bits">Bits in display order.</param>
    /// <returns>Binary digits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Bits(BitArray bits) => string.Create(bits.Length, bits, static (target, source) =>
    {
        for (var index = 0; index < target.Length; index++)
        {
            target[index] = source[index] ? '1' : '0';
        }
    });

    /// <summary>Uses the text of a type that this application does not know.</summary>
    /// <param name="value">Provider or engine value.</param>
    /// <returns>Its text, independent of the regional settings.</returns>
    private static string Other(object value)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var text = value.ToString() ?? string.Empty;
            return value.GetType() is { Name: "Value", Namespace: nameof(ReactiveDB) } ? Union(text) : text;
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>Selects the member of an engine union, whose type is not public.</summary>
    /// <param name="text">Printed union.</param>
    /// <returns>Text of the member.</returns>
    private static string Union(string text)
    {
        var start = text.IndexOf(UnionMember, StringComparison.Ordinal);
        if (start < 0 || !text.EndsWith(UnionEnd, StringComparison.Ordinal))
        {
            return text;
        }

        var member = text[(start + UnionMember.Length)..^UnionEnd.Length];
        return member.StartsWith("System.", StringComparison.Ordinal) || member.StartsWith("ReactiveDB.", StringComparison.Ordinal) ? NestedMember : member;
    }
}
