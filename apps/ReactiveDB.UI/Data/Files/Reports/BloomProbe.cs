// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Asks the Bloom filters of a Parquet file which row groups cannot contain a value.</summary>
internal static class BloomProbe
{
    /// <summary>Microseconds of one millisecond.</summary>
    private const long MicrosecondsPerMillisecond = 1000;

    /// <summary>Base of decimal digits.</summary>
    private const int Base = 10;

    /// <summary>Largest precision of a decimal number.</summary>
    private const int MaximumScale = 28;

    /// <summary>Lists the columns that hold values.</summary>
    /// <param name="chunks">Column chunks, whose paths are the ones that filters use.</param>
    /// <returns>Paths without duplicates.</returns>
    internal static List<IReadOnlyList<string>> Columns(IReadOnlyList<ParquetColumnMetadata> chunks)
    {
        var paths = new List<IReadOnlyList<string>>();
        foreach (var chunk in chunks)
        {
            if (chunk.RowGroupIndex != 0)
            {
                break;
            }

            paths.Add(chunk.Path);
        }

        return paths;
    }

    /// <summary>Tests a value.</summary>
    /// <param name="path">Full path of the file.</param>
    /// <param name="column">Names joined with dots.</param>
    /// <param name="text">Value as the user wrote it.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>For each row group whether it may contain the value, or null when it has no filter.</returns>
    /// <exception cref="InputException">The value does not fit the column.</exception>
    internal static async Task<IReadOnlyList<bool?>> TestAsync(string path, string column, string text, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        await foreach (var row in Parquet.QuerySchemaAsync(stream, "SELECT * FROM parquet_schema('input')", cancellationToken).ConfigureAwait(false))
        {
            var names = FileSchemas.Texts(row["field_path"]);
            if (string.Join('.', names) != column)
            {
                continue;
            }

            var value = Encode(row, text) ?? throw new InputException($"'{text}' is not a value of the type {row["sql_type"] ?? row["type"]}.");
            stream.Position = 0;
            return await Parquet.ProbeBloomFiltersAsync(stream, names, value, cancellationToken).ConfigureAwait(false);
        }

        throw new InputException($"The file has no column '{column}'.");
    }

    /// <summary>Writes a value the way the column stores it.</summary>
    /// <param name="column">Schema row.</param>
    /// <param name="text">Value as the user wrote it.</param>
    /// <returns>Bytes, or null when the value does not fit.</returns>
    private static byte[]? Encode(IReadOnlyDictionary<string, object?> column, string text)
    {
        var logical = $"{column["logical_type"]} {column["converted_type"]}";
        if (logical.Contains("decimal", StringComparison.OrdinalIgnoreCase))
        {
            return Decimal(column, text);
        }

        var number = Whole(text, logical);
        return column["type"] switch
        {
            "INT32" when number is >= int.MinValue and <= uint.MaxValue => Integer(number.Value, sizeof(int)),
            "INT64" when number is { } value => Integer(value, sizeof(long)),
            "FLOAT" when float.TryParse(text, CultureInfo.InvariantCulture, out var value) => Integer(BitConverter.SingleToInt32Bits(value), sizeof(int)),
            "DOUBLE" when double.TryParse(text, CultureInfo.InvariantCulture, out var value) => Integer(BitConverter.DoubleToInt64Bits(value), sizeof(long)),
            "BYTE_ARRAY" => Bytes(text) ?? Encoding.UTF8.GetBytes(text),
            "FIXED_LEN_BYTE_ARRAY" => Fixed(text, logical, column["type_length"] as long?),
            _ => null,
        };
    }

    /// <summary>Reads the whole number that stands for a value.</summary>
    /// <param name="text">Value as the user wrote it.</param>
    /// <param name="logical">Logical type.</param>
    /// <returns>The number, or null.</returns>
    private static long? Whole(string text, string logical) => logical switch
    {
        _ when logical.Contains("timestamp", StringComparison.OrdinalIgnoreCase) => Ticks(text, logical),
        _ when logical.Contains("time", StringComparison.OrdinalIgnoreCase) => TimeOfDay(text, logical),
        _ when logical.Contains("date", StringComparison.OrdinalIgnoreCase) => Day(text),
        _ => Number(text),
    };

    /// <summary>Writes a value with a fixed length.</summary>
    /// <param name="text">Identifier, or hexadecimal digits.</param>
    /// <param name="logical">Logical type.</param>
    /// <param name="length">Number of bytes.</param>
    /// <returns>Bytes, or null when the value does not fit.</returns>
    private static byte[]? Fixed(string text, string logical, long? length)
    {
        if (logical.Contains("uuid", StringComparison.OrdinalIgnoreCase))
        {
            return Guid.TryParse(text, out var id) ? id.ToByteArray(true) : null;
        }

        return Bytes(text) is { } bytes && bytes.Length == length ? bytes : null;
    }

    /// <summary>Writes a decimal number as an unscaled integer.</summary>
    /// <param name="column">Schema row.</param>
    /// <param name="text">Number.</param>
    /// <returns>Bytes, or null when the number does not fit.</returns>
    private static byte[]? Decimal(IReadOnlyDictionary<string, object?> column, string text)
    {
        var scale = column["scale"] as long? ?? 0;
        if (scale is < 0 or > MaximumScale || !decimal.TryParse(text, CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        if (Scale(number, scale) is not { } integer)
        {
            return null;
        }

        var width = column["type"] switch
        {
            "INT32" => sizeof(int),
            "INT64" => sizeof(long),
            "FIXED_LEN_BYTE_ARRAY" => (int)(column["type_length"] as long? ?? 0),
            _ => integer.GetByteCount(),
        };
        return integer.GetByteCount() > width ? null : Integer(integer, width, column["type"] is "BYTE_ARRAY" or "FIXED_LEN_BYTE_ARRAY");
    }

    /// <summary>Removes the fraction of a number.</summary>
    /// <param name="number">Number.</param>
    /// <param name="scale">Digits after the decimal point.</param>
    /// <returns>The unscaled integer, or null when the number has more digits.</returns>
    private static BigInteger? Scale(decimal number, long scale)
    {
        for (var digit = 0; digit < scale; digit++)
        {
            if (Math.Abs(number) > decimal.MaxValue / Base)
            {
                return null;
            }

            number *= Base;
        }

        return number == decimal.Truncate(number) ? new BigInteger(number) : null;
    }

    /// <summary>Writes an integer with a fixed width.</summary>
    /// <param name="value">Integer.</param>
    /// <param name="width">Number of bytes.</param>
    /// <param name="isBigEndian">Whether the most significant byte comes first.</param>
    /// <returns>Bytes.</returns>
    private static byte[] Integer(BigInteger value, int width, bool isBigEndian = false)
    {
        var bytes = new byte[width];
        bytes.AsSpan().Fill(value.Sign < 0 ? byte.MaxValue : (byte)0);
        var minimal = value.ToByteArray();
        minimal.AsSpan(0, Math.Min(minimal.Length, width)).CopyTo(bytes);
        if (isBigEndian)
        {
            Array.Reverse(bytes);
        }

        return bytes;
    }

    /// <summary>Reads a whole number.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The number, or null.</returns>
    private static long? Number(string text) => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Reads a date.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Days since 1970, or null.</returns>
    private static long? Day(string text) =>
        DateOnly.TryParse(text, CultureInfo.InvariantCulture, out var date) ? date.DayNumber - DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber : null;

    /// <summary>Reads a time of day.</summary>
    /// <param name="text">Text.</param>
    /// <param name="logical">Logical type, which names the unit.</param>
    /// <returns>Units since midnight, or null.</returns>
    private static long? TimeOfDay(string text, string logical) => TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var time) ? Unit(time.Ticks, logical) : null;

    /// <summary>Reads a date and time.</summary>
    /// <param name="text">Text. Without an offset it counts as UTC.</param>
    /// <param name="logical">Logical type, which names the unit.</param>
    /// <returns>Units since 1970, or null.</returns>
    private static long? Ticks(string text, string logical) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? Unit((time - DateTimeOffset.UnixEpoch).Ticks, logical) : null;

    /// <summary>Converts ticks to the unit of a column.</summary>
    /// <param name="ticks">Tenths of a microsecond.</param>
    /// <param name="logical">Logical type.</param>
    /// <returns>Units.</returns>
    private static long Unit(long ticks, string logical)
    {
        const int nanosecondsPerTick = 100;
        if (logical.Contains("nano", StringComparison.OrdinalIgnoreCase))
        {
            return ticks * nanosecondsPerTick;
        }

        var microseconds = ticks / TimeSpan.TicksPerMicrosecond;
        return logical.Contains("milli", StringComparison.OrdinalIgnoreCase) ? microseconds / MicrosecondsPerMillisecond : microseconds;
    }

    /// <summary>Reads bytes written as hexadecimal digits.</summary>
    /// <param name="text">Text such as <c>0x01FF</c>.</param>
    /// <returns>Bytes, or null for other text.</returns>
    private static byte[]? Bytes(string text)
    {
        const string prefix = "0x";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || text.Length % sizeof(char) != 0)
        {
            return null;
        }

        var bytes = new byte[(text.Length - prefix.Length) / sizeof(char)];
        return Convert.FromHexString(text.AsSpan(prefix.Length), bytes, out _, out _) is System.Buffers.OperationStatus.Done ? bytes : null;
    }
}
