// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text;
using System.Text.Json;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Data;

/// <summary>Writes rows to formats that store the type of every column.</summary>
internal static class TypedExport
{
    /// <summary>Records in an Avro block.</summary>
    private const int AvroBlock = 1000;

    /// <summary>Rows in an ORC stripe.</summary>
    private const int OrcStripe = 10_000;

    /// <summary>Most columns of an ORC file.</summary>
    private const int OrcColumns = 1024;

    /// <summary>Nanoseconds in a tick.</summary>
    private const int TickNanoseconds = 100;

    /// <summary>Bits of a Bloom filter for each value, with which about one of a hundred missing values is not recognized.</summary>
    private const int FilterBits = 10;

    /// <summary>Bytes of a block, of which a Bloom filter needs a whole number.</summary>
    private const int FilterBlock = 32;

    /// <summary>Values that every Bloom filter has room for, because the number of rows can be an estimate.</summary>
    private const int FilterValues = 1000;

    /// <summary>Start of the ORC calendar.</summary>
    private static readonly DateTime OrcEpoch = new(2015, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Writes a Parquet file.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> ParquetAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var rows = tables[0];
        var formats = StoredRows.Formats(rows, options);
        var fields = new ParquetField[formats.Length];
        for (var index = 0; index < fields.Length; index++)
        {
            fields[index] = Field(rows.Columns[index].Name, formats[index]);
        }

        var settings = new ParquetWriteOptions
        {
            Compression = options.ParquetCodec,
            RowGroupSize = options.GroupRows,
            DictionaryEncoding = true,
            WritePageChecksums = options.HasChecksums,
            BloomFilterBytes = options.HasFilters ? FilterBytes(rows.Count ?? options.GroupRows, options.GroupRows) : 0,
        };
        _ = await Parquet.WriteFieldsAsync(StoredRows.NamedAsync(rows, formats, ParquetValue, cancellationToken), fields, stream, settings, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Writes an Arrow IPC file. The format has no identifiers, which become text.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> ArrowAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var rows = tables[0];
        var formats = StoredRows.Formats(rows, options, ValueKind.Identifier);
        var schema = new OrderedDictionary<string, Type>(formats.Length, StringComparer.Ordinal);
        var numbers = new Dictionary<string, ArrowDecimalType>(StringComparer.Ordinal);
        for (var index = 0; index < formats.Length; index++)
        {
            var (name, format) = (rows.Columns[index].Name, formats[index]);
            schema.Add(name, format.Kind is ValueKind.Number ? typeof(ArrowDecimalValue) : format.Storage);
            if (format.Kind is ValueKind.Number)
            {
                numbers.Add(name, new(format.Precision, format.Scale));
            }
        }

        var records = StoredRows.NamedAsync(rows, formats, ArrowValue, cancellationToken);
        _ = options.ArrowCodec switch
        {
            ArrowIpcCompression.Lz4 => await ArrowIpc.WriteLz4FileAsync(records, schema, numbers, stream, cancellationToken).ConfigureAwait(false),
            ArrowIpcCompression.Zstandard => await ArrowIpc.WriteZstdFileAsync(records, schema, numbers, stream, cancellationToken).ConfigureAwait(false),
            _ => await ArrowIpc.WriteFileAsync(records, schema, numbers, stream, cancellationToken).ConfigureAwait(false),
        };
        return null;
    }

    /// <summary>Writes an Avro container whose fields can all be missing.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> AvroAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var formats = StoredRows.Formats(tables[0], options);
        var names = SqlName.SimpleAll(tables[0].Names);
        var schema = new StringBuilder("""{"type":"record","name":"Row","fields":[""");
        for (var index = 0; index < names.Length; index++)
        {
            _ = schema.Append(index == 0 ? string.Empty : ",").Append("""{"name":""").Append('"').Append(JsonEncodedText.Encode(names[index])).Append('"')
                .Append(""","type":["null",""").Append(AvroType(formats[index])).Append("]}");
        }

        // The restart after a row that does not fit finds its column by position, so the names can differ from the source.
        var columns = new TransferColumn[names.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = tables[0].Columns[index] with { Name = names[index] };
        }

        var records = StoredRows.NamedAsync(tables[0] with { Columns = columns }, formats, AvroValue, cancellationToken);
        await AvroFile.WriteLogicalAsync(stream, schema.Append("]}").ToString(), records, options.AvroCodec, AvroBlock, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Writes an ORC file. Times and identifiers become text, because the format has no such types.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>No remark.</returns>
    /// <exception cref="InvalidOperationException">The rows have too many columns.</exception>
    internal static async Task<string?> OrcAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var rows = tables[0];
        var formats = StoredRows.Formats(rows, options, ValueKind.Time, ValueKind.Identifier);
        if (formats.Length > OrcColumns)
        {
            throw new InvalidOperationException($"'{rows.Name}' has {formats.Length:N0} columns, but an ORC file holds at most {OrcColumns:N0}. Choose fewer columns or another format.");
        }

        var columns = new OrcColumn[formats.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            var format = formats[index];
            columns[index] = format.Kind is ValueKind.Number
                ? new(rows.Columns[index].Name, OrcColumnKind.Decimal) { Precision = format.Precision, Scale = format.Scale }
                : new(rows.Columns[index].Name, OrcKind(format));
        }

        var settings = new OrcWriteOptions { Compression = options.OrcCodec, StripeRows = OrcStripe };
        await OrcFile.WriteAsync(stream, columns, StoredRows.ReadAsync(rows, formats, OrcValue, cancellationToken), settings, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Declares a Parquet field.</summary>
    /// <param name="name">Name.</param>
    /// <param name="format">Form.</param>
    /// <returns>Field that can be missing.</returns>
    private static ParquetField Field(string name, ColumnFormat format) => format.Kind switch
    {
        ValueKind.Number => ParquetField.Decimal(name, format.Precision, format.Scale),
        ValueKind.Time => ParquetField.Time(name, ParquetTimeUnit.Microseconds),
        ValueKind.Timestamp => ParquetField.Timestamp(name, ParquetTimeUnit.Microseconds, false),
        ValueKind.Instant => ParquetField.Timestamp(name, ParquetTimeUnit.Microseconds, true),
        _ => ParquetField.Scalar(name, format.Storage),
    };

    /// <summary>Shortens times to microseconds, which are the most that files store.</summary>
    /// <param name="value">Converted value.</param>
    /// <param name="format">Form.</param>
    /// <returns>Value for Parquet.</returns>
    private static object ParquetValue(object value, ColumnFormat format) => value switch
    {
        DateTime time => new DateTime(Microseconds(time.Ticks), DateTimeKind.Unspecified),
        DateTimeOffset instant => new DateTimeOffset(Microseconds(instant.UtcTicks), TimeSpan.Zero),
        TimeOnly time => new TimeOnly(Microseconds(time.Ticks)),
        string text when format.Kind is ValueKind.Number => ExactDecimal.Parse(text),
        _ => value,
    };

    /// <summary>Creates the values that the Arrow writer expects.</summary>
    /// <param name="value">Converted value.</param>
    /// <param name="format">Form.</param>
    /// <returns>Value.</returns>
    private static object ArrowValue(object value, ColumnFormat format) => format.Kind is ValueKind.Number
        ? new ArrowDecimalValue(Unscaled(value, format.Scale), format.Scale)
        : ParquetValue(value, format);

    /// <summary>Removes the digits below a microsecond.</summary>
    /// <param name="ticks">Ticks.</param>
    /// <returns>Ticks of whole microseconds.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Microseconds(long ticks) => ticks - (ticks % TimeSpan.TicksPerMicrosecond);

    /// <summary>Writes an Avro type.</summary>
    /// <param name="format">Form.</param>
    /// <returns>JSON.</returns>
    private static string AvroType(ColumnFormat format) => format.Kind switch
    {
        ValueKind.Boolean => "\"boolean\"",
        ValueKind.Integer => format.Storage == typeof(int) ? "\"int\"" : "\"long\"",
        ValueKind.Real => "\"double\"",
        ValueKind.Binary => "\"bytes\"",
        ValueKind.Number => $$"""{"type":"bytes","logicalType":"decimal","precision":{{format.Precision}},"scale":{{format.Scale}}}""",
        ValueKind.Identifier => """{"type":"string","logicalType":"uuid"}""",
        ValueKind.Date => """{"type":"int","logicalType":"date"}""",
        ValueKind.Time => """{"type":"long","logicalType":"time-micros"}""",
        ValueKind.Timestamp => """{"type":"long","logicalType":"local-timestamp-micros"}""",
        ValueKind.Instant => """{"type":"long","logicalType":"timestamp-micros"}""",
        _ => "\"string\"",
    };

    /// <summary>Creates the values that the Avro writer expects.</summary>
    /// <param name="value">Converted value.</param>
    /// <param name="format">Form.</param>
    /// <returns>Value.</returns>
    private static object AvroValue(object value, ColumnFormat format) => value switch
    {
        _ when format.Kind is ValueKind.Number => new AvroDecimal(Unscaled(value, format.Scale), format.Scale),
        DateTimeOffset instant => new DateTime(Microseconds(instant.UtcTicks), DateTimeKind.Utc),
        _ => ParquetValue(value, format),
    };

    /// <summary>Selects the size of a Bloom filter.</summary>
    /// <param name="rows">Expected rows.</param>
    /// <param name="group">Most rows in a row group.</param>
    /// <returns>Bytes for one column of a row group.</returns>
    private static int FilterBytes(long rows, int group)
    {
        const int bitsOfByte = 8;
        var values = Math.Clamp(rows, Math.Min(FilterValues, group), group);
        return (int)((((values * FilterBits / bitsOfByte) - 1) / FilterBlock) + 1) * FilterBlock;
    }

    /// <summary>Selects the ORC type of a form.</summary>
    /// <param name="format">Form.</param>
    /// <returns>Type.</returns>
    private static OrcColumnKind OrcKind(ColumnFormat format) => format.Kind switch
    {
        ValueKind.Boolean => OrcColumnKind.Boolean,
        ValueKind.Integer => format.Storage == typeof(int) ? OrcColumnKind.Int : OrcColumnKind.Long,
        ValueKind.Real => OrcColumnKind.Double,
        ValueKind.Binary => OrcColumnKind.Binary,
        ValueKind.Date => OrcColumnKind.Date,
        ValueKind.Timestamp => OrcColumnKind.Timestamp,
        ValueKind.Instant => OrcColumnKind.TimestampInstant,
        _ => OrcColumnKind.String,
    };

    /// <summary>Creates the values that the ORC writer expects.</summary>
    /// <param name="value">Converted value.</param>
    /// <param name="format">Form.</param>
    /// <returns>Value.</returns>
    private static object OrcValue(object value, ColumnFormat format) => value switch
    {
        _ when format.Kind is ValueKind.Number => new OrcDecimal(Unscaled(value, format.Scale), format.Scale),
        DateTime time => OrcTime(time.Ticks, false),
        DateTimeOffset instant => OrcTime(instant.UtcTicks, true),
        _ => value,
    };

    /// <summary>Creates an ORC time.</summary>
    /// <param name="ticks">Ticks.</param>
    /// <param name="isInstant">Whether the value is a point in time.</param>
    /// <returns>Time.</returns>
    private static OrcTimestamp OrcTime(long ticks, bool isInstant)
    {
        var (seconds, rest) = Math.DivRem(ticks - OrcEpoch.Ticks, TimeSpan.TicksPerSecond);
        if (rest < 0)
        {
            seconds--;
            rest += TimeSpan.TicksPerSecond;
        }

        return new(seconds, (int)rest * TickNanoseconds, isInstant, isInstant ? null : "UTC");
    }

    /// <summary>Gets an exact number without its decimal point.</summary>
    /// <param name="value">Number, or its text when it has more digits than a decimal.</param>
    /// <param name="scale">Digits after the decimal point.</param>
    /// <returns>The number multiplied by a power of ten.</returns>
    private static BigInteger Unscaled(object value, int scale)
    {
        const int ten = 10;
        var number = value is decimal exact ? ExactDecimal.FromDecimal(exact) : ExactDecimal.Parse((string)value);
        var coefficient = (BigInteger)number.Coefficient;
        return number.Scale > scale
            ? BigInteger.Divide(coefficient, BigInteger.Pow(ten, number.Scale - scale))
            : coefficient * BigInteger.Pow(ten, scale - number.Scale);
    }
}
