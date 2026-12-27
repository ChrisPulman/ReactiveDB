// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads typed initial defaults from their JSON form.</summary>
internal static class IcebergDefault
{
    /// <summary>Length of a timestamp without a fraction.</summary>
    private const int WholeSecondLength = 19;

    /// <summary>Hexadecimal digits of one byte.</summary>
    private const int HexDigits = 2;

    /// <summary>Largest number of fractional digits.</summary>
    private const int MaximumFraction = 9;

    /// <summary>Readers that return null for a value of another type.</summary>
    private static readonly FrozenDictionary<IcebergTypeKind, Func<JsonElement, IcebergType, object?>> Readers = new Dictionary<IcebergTypeKind, Func<JsonElement, IcebergType, object?>>
    {
        [IcebergTypeKind.Boolean] = static (value, _) => value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null,
        [IcebergTypeKind.Int] = static (value, _) => IsNumber(value) && value.TryGetInt32(out var number) ? number : null,
        [IcebergTypeKind.Long] = static (value, _) => IsNumber(value) && value.TryGetInt64(out var number) ? number : null,
        [IcebergTypeKind.Float] = static (value, _) => IsNumber(value) ? value.GetSingle() : null,
        [IcebergTypeKind.Double] = static (value, _) => IsNumber(value) ? value.GetDouble() : null,
        [IcebergTypeKind.Decimal] = static (value, type) => ExactDecimal.TryParse(Text(value), out var number) && number.Scale == type.Scale && number.Precision <= type.Size
            ? IcebergValue.Narrow(number, type.Size)
            : null,
        [IcebergTypeKind.Date] = static (value, _) => DateOnly.TryParseExact(Text(value), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
        [IcebergTypeKind.Time] = static (value, _) => Time(Text(value)),
        [IcebergTypeKind.Timestamp] = static (value, _) => Timestamp(Text(value), string.Empty),
        [IcebergTypeKind.TimestampUtc] = static (value, _) => Timestamp(Text(value), "+00:00"),
        [IcebergTypeKind.Text] = static (value, _) => Text(value),
        [IcebergTypeKind.Uuid] = static (value, _) => Guid.TryParseExact(Text(value), "D", out var identifier) ? identifier : null,
        [IcebergTypeKind.Fixed] = static (value, type) => Bytes(Text(value)) is { } bytes && bytes.Length == type.Size ? bytes : null,
        [IcebergTypeKind.Binary] = static (value, _) => Bytes(Text(value)),
        [IcebergTypeKind.Record] = static (value, _) => value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().MoveNext() ? true : null,
    }.ToFrozenDictionary();

    /// <summary>Reads one non-null default.</summary>
    /// <param name="value">JSON value.</param>
    /// <param name="name">Field name used in errors.</param>
    /// <param name="type">Logical type.</param>
    /// <returns>The typed value. A record has a marker because its fields supply the values.</returns>
    /// <exception cref="FormatException">The value does not match the type.</exception>
    /// <exception cref="NotSupportedException">The type cannot have a non-null default.</exception>
    internal static object Parse(JsonElement value, string name, IcebergType type) =>
        Readers.TryGetValue(type.Kind, out var reader)
            ? reader(value, type) ?? throw new FormatException($"The initial-default of the Iceberg field '{name}' does not match its type.")
            : throw new NotSupportedException($"A non-null initial-default is unsupported for the {type.Kind} Iceberg field '{name}'.");

    /// <summary>Checks for a JSON number.</summary>
    /// <param name="value">JSON value.</param>
    /// <returns>Whether the value is a number.</returns>
    private static bool IsNumber(JsonElement value) => value.ValueKind == JsonValueKind.Number;

    /// <summary>Reads text.</summary>
    /// <param name="value">JSON value.</param>
    /// <returns>The text, or null for another type.</returns>
    private static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Reads hexadecimal bytes.</summary>
    /// <param name="text">Hexadecimal text.</param>
    /// <returns>The bytes, or null for malformed text.</returns>
    private static byte[]? Bytes(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var bytes = new byte[text.Length / HexDigits];
        return Convert.FromHexString(text, bytes, out _, out var written) == System.Buffers.OperationStatus.Done && written == bytes.Length ? bytes : null;
    }

    /// <summary>Reads a time. Some runtimes parse the end of the day as midnight, but the format does not allow it.</summary>
    /// <param name="text">Time text.</param>
    /// <returns>The time, or null for malformed text.</returns>
    private static TimeOnly? Time(string? text) =>
        text is not null
        && !text.StartsWith("24", StringComparison.Ordinal)
        && TimeOnly.TryParseExact(text, "HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    /// <summary>Reads a timestamp with at most nanosecond precision.</summary>
    /// <param name="text">Timestamp text.</param>
    /// <param name="offset">Required offset suffix, or empty for a timestamp without a time zone.</param>
    /// <returns>The timestamp, or null for malformed text.</returns>
    private static object? Timestamp(string? text, string offset)
    {
        if (text is null || !text.EndsWith(offset, StringComparison.Ordinal) || text.Contains("T24", StringComparison.Ordinal))
        {
            return null;
        }

        var clock = text[..^offset.Length];
        var whole = clock.Length < WholeSecondLength ? clock : clock[..WholeSecondLength];
        var fraction = clock[whole.Length..];
        if (!DateTime.TryParseExact(whole, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var seconds)
            || (fraction.Length != 0 && (fraction[0] != '.' || fraction.Length > MaximumFraction + 1)))
        {
            return null;
        }

        return int.TryParse(fraction[Math.Min(1, fraction.Length)..].PadRight(MaximumFraction, '0'), NumberStyles.None, CultureInfo.InvariantCulture, out var nanoseconds)
            ? IcebergValue.Timestamp(((Int128)(seconds.Ticks - DateTime.UnixEpoch.Ticks) * TimeSpan.NanosecondsPerTick) + nanoseconds, offset.Length != 0)
            : null;
    }
}
