// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Fields = System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<object>>;

namespace ReactiveDB;

/// <summary>Decodes optional file statistics in physical schema order.</summary>
public static partial class OrcFile
{
    /// <summary>Reads file statistics only for columns with supplied entries.</summary>
    /// <param name="footer">File footer.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Statistics indexed by physical column.</returns>
    private static ReadOnlyCollection<OrcColumnStatistics> FileStatistics(Fields footer, CancellationToken token)
    {
        if (!footer.TryGetValue(SeventhField, out var entries))
        {
            return ReadOnlyCollection<OrcColumnStatistics>.Empty;
        }

        var result = new OrcColumnStatistics[entries.Count];
        for (var index = 0; index < result.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            result[index] = ColumnStatistics(Parse(Bytes(entries[index])));
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Decodes the statistics for a single column.</summary>
    /// <param name="fields">Column statistics fields.</param>
    /// <returns>Typed statistics.</returns>
    private static OrcColumnStatistics ColumnStatistics(Fields fields)
    {
        const int nullField = 10;
        return new()
        {
            NumberOfValues = OptionalNumber(fields, 1),
            HasNull = OptionalNumber(fields, nullField) is { } flag ? flag != 0 : null,
            BytesOnDisk = OptionalNumber(fields, EleventhField),
            Integer = Statistic<OrcRangeStatistics<long?>>(fields, SecondField, static f => new(SignedStat(f, 1), SignedStat(f, SecondField), SignedStat(f, ThirdField))),
            FloatingPoint = Statistic<OrcRangeStatistics<double?>>(fields, ThirdField, static f => new(DoubleStat(f, 1), DoubleStat(f, SecondField), DoubleStat(f, ThirdField))),
            Text = Statistic<OrcStringStatistics>(fields, FourthField, static f =>
                new(OptionalText(f, 1), OptionalText(f, SecondField), SignedStat(f, ThirdField), OptionalText(f, FourthField), OptionalText(f, FifthField))),
            TrueCount = Statistic(fields, FifthField, BucketCount),
            Decimal = Statistic<OrcRangeStatistics<string?>>(fields, SixthField, static f => new(OptionalText(f, 1), OptionalText(f, SecondField), OptionalText(f, ThirdField))),
            Date = Statistic<OrcDateStatistics>(fields, SeventhField, static f => new(DateStat(f, 1), DateStat(f, SecondField))),
            BinarySum = Statistic(fields, EighthField, static f => SignedStat(f, 1)),
            Timestamp = Statistic(fields, NinthField, TimestampStat),
            Collection = Statistic<OrcRangeStatistics<ulong?>>(fields, TwelfthField, static f => new(OptionalNumber(f, 1), OptionalNumber(f, SecondField), OptionalNumber(f, ThirdField))),
        };
    }

    /// <summary>Reads one optional statistics submessage.</summary>
    /// <typeparam name="T">Decoded type.</typeparam>
    /// <param name="fields">Column message.</param>
    /// <param name="field">Submessage number.</param>
    /// <param name="read">Typed decoder.</param>
    /// <returns>The decoded statistic or its absent value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T? Statistic<T>(Fields fields, int field, Func<Fields, T> read) =>
        fields.TryGetValue(field, out var values) ? read(Parse(Bytes(values[^1]))) : default;

    /// <summary>Reads signed integer statistics.</summary>
    /// <param name="fields">Statistics.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Decoded signed value or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long? SignedStat(Fields fields, int field) =>
        OptionalNumber(fields, field) is { } raw ? Zigzag(raw) : null;

    /// <summary>Reads a date bound without rebasing its calendar.</summary>
    /// <param name="fields">Statistics.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Signed day or null.</returns>
    /// <exception cref="FormatException">The day does not fit the wire type.</exception>
    private static int? DateStat(Fields fields, int field)
    {
        var value = SignedStat(fields, field);
        return value is < int.MinValue or > int.MaxValue ? throw new FormatException("ORC date statistic overflow.") : (int?)value;
    }

    /// <summary>Reads exact IEEE-754 statistics.</summary>
    /// <param name="fields">Statistics.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Encoded double or null.</returns>
    /// <exception cref="FormatException">Expected a fixed-width value.</exception>
    private static double? DoubleStat(Fields fields, int field)
    {
        if (!fields.TryGetValue(field, out var values))
        {
            return null;
        }

        return values[^1] is double value ? value : throw new FormatException("Expected ORC double statistic.");
    }

    /// <summary>Reads local and UTC timestamp ranges and encoded nanosecond components.</summary>
    /// <param name="fields">Timestamp statistics.</param>
    /// <returns>Timestamp bounds.</returns>
    private static OrcTimestampStatistics TimestampStat(Fields fields) =>
        new(
            SignedStat(fields, 1),
            SignedStat(fields, SecondField),
            SignedStat(fields, ThirdField),
            SignedStat(fields, FourthField),
            OptionalUInt32(fields, FifthField),
            OptionalUInt32(fields, SixthField));

    /// <summary>Reads the first count from unpacked or packed Boolean buckets.</summary>
    /// <param name="fields">Bucket statistics.</param>
    /// <returns>Number of true values or null.</returns>
    private static ulong? BucketCount(Fields fields)
    {
        foreach (var item in Values(fields, 1))
        {
            if (item is ulong value)
            {
                return value;
            }

            var bytes = Bytes(item);
            if (bytes.Length == 0)
            {
                continue;
            }

            var offset = 0;
            return Varint(bytes, ref offset);
        }

        return null;
    }
}
