// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads a bounded CSV schema sample and streams the remaining records.</summary>
internal static class SqlFileCsv
{
    /// <summary>Maximum number of data records used for inference.</summary>
    private const int SampleRows = 256;

    /// <summary>Text reader buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Largest magnitude at which every integer is exactly representable as a double.</summary>
    private const long ExactDoubleInteger = 9_007_199_254_740_992;

    /// <summary>Text type declaration.</summary>
    private const string Varchar = "VARCHAR";

    /// <summary>Integer type declaration.</summary>
    private const string Bigint = "BIGINT";

    /// <summary>Floating point type declaration.</summary>
    private const string Double = "DOUBLE";

    /// <summary>Strict UTF-8 decoder.</summary>
    private static readonly UTF8Encoding Utf8 = new(true, true);

    /// <summary>Opens a CSV source without taking ownership of its stream.</summary>
    /// <param name="stream">Caller-owned stream.</param>
    /// <param name="options">CSV options.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <param name="schemaOnly">Whether to dispose the parser after discovering the schema.</param>
    /// <returns>Names, types and a single-use row stream.</returns>
    internal static async ValueTask<SqlFileData> ReadAsync(Stream stream, SqlFileOptions options, CancellationToken token, bool schemaOnly = false)
    {
        var declared = Declared(options.Columns, out var declaredNames, out var declaredTypes);
        var reader = new StreamReader(stream, Utf8, false, BufferSize, leaveOpen: true);
        CsvOptions dialect = new(options.Delimiter, '"');
        var cursor = Csv.ReadAsync(reader, dialect, token).GetAsyncEnumerator(token);
        var transferred = false;
        try
        {
            if (!await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                return new(declaredNames, declaredTypes, Empty());
            }

            var first = cursor.Current;
            var names = declared is null ? Names(first, options.Header) : declaredNames;
            CheckWidth(first, names.Length);
            var sample = await Sample(cursor, first, names.Length, options, declared is null, token).ConfigureAwait(false);
            var types = declared is null ? Infer(sample, names.Length, options.AllVarchar) : declaredTypes;
            if (schemaOnly)
            {
                return new(names, types, Empty());
            }

            transferred = true;
            return new(names, types, Rows(reader, cursor, sample, types, declared, token));
        }
        finally
        {
            if (!transferred)
            {
                await cursor.DisposeAsync().ConfigureAwait(false);
                reader.Dispose();
            }
        }
    }

    /// <summary>Buffers data rows only when needed for type inference.</summary>
    /// <param name="cursor">Parser positioned at the first record.</param>
    /// <param name="first">First record.</param>
    /// <param name="width">Expected width.</param>
    /// <param name="options">CSV options.</param>
    /// <param name="infer">Whether declarations are absent.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Buffered data records.</returns>
    private static async ValueTask<List<string?[]>> Sample(IAsyncEnumerator<string?[]> cursor, string?[] first, int width, SqlFileOptions options, bool infer, CancellationToken token)
    {
        var sample = new List<string?[]>();
        if (!options.Header)
        {
            sample.Add(first);
        }

        if (infer && !options.AllVarchar)
        {
            while (sample.Count < SampleRows && await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                CheckWidth(cursor.Current, width);
                sample.Add(cursor.Current);
            }
        }

        return sample;
    }

    /// <summary>Binds explicit column declarations through the standard SQL converter.</summary>
    /// <param name="columns">Optional named types.</param>
    /// <param name="names">Ordered column names.</param>
    /// <param name="types">Ordered type declarations.</param>
    /// <returns>Converters, or null when inference is required.</returns>
    /// <exception cref="FormatException">A declaration is invalid.</exception>
    private static SqlColumn[]? Declared(Dictionary<string, string>? columns, out string[] names, out string?[] types)
    {
        names = new string[columns?.Count ?? 0];
        types = new string?[names.Length];
        if (columns is null)
        {
            return null;
        }

        var result = new SqlColumn[columns.Count];
        var index = 0;
        foreach (var (name, type) in columns)
        {
            var column = new SqlColumn($"value {type}", [], []);
            if (!column.TypeName.Trim().Equals(type.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("CSV column declarations must contain only a SQL type.");
            }

            names[index] = name;
            types[index] = type;
            result[index] = column;
            index++;
        }

        return result;
    }

    /// <summary>Creates unique column names from the first record.</summary>
    /// <param name="first">First record.</param>
    /// <param name="header">Whether it contains names.</param>
    /// <returns>Ordered names.</returns>
    private static string[] Names(string?[] first, bool header)
    {
        var names = new string[first.Length];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var name = header ? first[index] : null;
            if (string.IsNullOrWhiteSpace(name) || used.Contains(name))
            {
                name = $"column{index}";
            }

            var stem = name;
            var suffixLength = 0;
            while (!used.Add(name))
            {
                suffixLength++;
                name = stem.PadRight(stem.Length + suffixLength, '_');
            }

            names[index] = name;
        }

        return names;
    }

    /// <summary>Infers scalar types from the buffered records.</summary>
    /// <param name="sample">Sampled rows.</param>
    /// <param name="width">Column count.</param>
    /// <param name="allVarchar">Whether every column is text.</param>
    /// <returns>SQL declarations.</returns>
    private static string?[] Infer(List<string?[]> sample, int width, bool allVarchar)
    {
        var types = new string?[width];
        for (var index = 0; index < width; index++)
        {
            types[index] = allVarchar ? Varchar : InferColumn(sample, index);
        }

        return types;
    }

    /// <summary>Preserves mixed numeric values that cannot safely widen to double.</summary>
    /// <param name="sample">Row prefix.</param>
    /// <param name="index">Column ordinal.</param>
    /// <returns>Common type.</returns>
    private static string InferColumn(List<string?[]> sample, int index)
    {
        string? type = null;
        var wide = false;
        foreach (var row in sample)
        {
            if (row[index] is not { } text)
            {
                continue;
            }

            type = Merge(type, Kind(text, ref wide));
            if (type == Double && wide)
            {
                return Varchar;
            }
        }

        return type ?? Varchar;
    }

    /// <summary>Identifies an invariant scalar representation.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="wide">Whether an integer outside the safe range was observed.</param>
    /// <returns>SQL declaration.</returns>
    private static string Kind(string text, ref bool wide)
    {
        if (bool.TryParse(text, out _))
        {
            return "BOOLEAN";
        }

        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            wide |= integer is > ExactDoubleInteger or < -ExactDoubleInteger;
            return Bigint;
        }

        if (IsInteger(text))
        {
            return Varchar;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number))
        {
            return Double;
        }

        if (Time(text, out _))
        {
            return "TIME";
        }

        return Timestamp(text, out _) ? "TIMESTAMP" : Varchar;
    }

    /// <summary>Combines sampled types without changing text values.</summary>
    /// <param name="left">Existing type.</param>
    /// <param name="right">New type.</param>
    /// <returns>Common type.</returns>
    private static string Merge(string? left, string right)
    {
        if (left is null || left == right)
        {
            return right;
        }

        return left is Bigint or Double && right is Bigint or Double ? Double : Varchar;
    }

    /// <summary>Converts buffered rows, then resumes the existing CSV parser.</summary>
    /// <param name="reader">Owned reader leaving its stream open.</param>
    /// <param name="cursor">Parser positioned after the sample.</param>
    /// <param name="sample">Buffered rows.</param>
    /// <param name="types">Inferred types.</param>
    /// <param name="declared">Explicit converters, if supplied.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Converted rows.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(
        StreamReader reader,
        IAsyncEnumerator<string?[]> cursor,
        List<string?[]> sample,
        string?[] types,
        SqlColumn[]? declared,
        [EnumeratorCancellation] CancellationToken token)
    {
        using (reader)
        {
            await using (cursor.ConfigureAwait(false))
            {
                foreach (var row in sample)
                {
                    token.ThrowIfCancellationRequested();
                    yield return ConvertRow(row, types, declared);
                }

                while (await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    yield return ConvertRow(cursor.Current, types, declared);
                }
            }
        }
    }

    /// <summary>Converts one row to the sampled schema.</summary>
    /// <param name="row">CSV fields.</param>
    /// <param name="types">Bound declarations.</param>
    /// <param name="declared">Explicit converters, if supplied.</param>
    /// <returns>Converted fields.</returns>
    /// <exception cref="FormatException">The row does not fit the schema.</exception>
    private static object?[] ConvertRow(string?[] row, string?[] types, SqlColumn[]? declared)
    {
        CheckWidth(row, types.Length);
        var values = new object?[row.Length];
        for (var index = 0; index < row.Length; index++)
        {
            if (row[index] is not { } text)
            {
                continue;
            }

            if (declared is not null)
            {
                values[index] = declared[index].ConvertValue(text);
                continue;
            }

            values[index] = types[index] switch
            {
                "BOOLEAN" => bool.TryParse(text, out var boolean) ? boolean : throw new FormatException("Expected a Boolean."),
                Bigint => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer) ? integer : throw new FormatException("Expected an integer."),
                Double => TryDouble(text, out var number) ? number : throw new FormatException("Expected a finite representable number."),
                "TIME" => Time(text, out var time) ? time : throw new FormatException("Expected a time."),
                "TIMESTAMP" => Timestamp(text, out var timestamp) ? timestamp : throw new FormatException("Expected a timestamp."),
                _ => text,
            };
        }

        return values;
    }

    /// <summary>Recognizes integer literals without losing values outside the 64-bit domain.</summary>
    /// <param name="text">Field text.</param>
    /// <returns>Whether the field has integer syntax.</returns>
    private static bool IsInteger(string text)
    {
        var span = text.AsSpan().Trim();
        if (!span.IsEmpty && span[0] is '+' or '-')
        {
            span = span[1..];
        }

        if (span.IsEmpty)
        {
            return false;
        }

        foreach (var character in span)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Converts a finite double without rounding an integer-shaped field.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns>Whether conversion is safe.</returns>
    private static bool TryDouble(string text, out double value)
    {
        if (IsInteger(text)
            && (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)
                || integer > ExactDoubleInteger || integer < -ExactDoubleInteger))
        {
            value = default;
            return false;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    /// <summary>Parses the supported invariant time formats.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns>Whether parsing succeeded.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Time(string text, out TimeOnly value) =>
        TimeOnly.TryParseExact(text, ["HH:mm:ss", "HH:mm:ss.FFFFFFF"], CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    /// <summary>Parses the supported invariant timestamp formats.</summary>
    /// <param name="text">Field text.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns>Whether parsing succeeded.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Timestamp(string text, out DateTime value) =>
        DateTime.TryParseExact(text, ["yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    /// <summary>Rejects rows that differ in width from the first record.</summary>
    /// <param name="row">Parsed fields.</param>
    /// <param name="width">Expected field count.</param>
    /// <exception cref="FormatException">The record width differs.</exception>
    private static void CheckWidth(string?[] row, int width)
    {
        if (row.Length != width)
        {
            throw new FormatException("CSV width differs from the bound schema.");
        }
    }

    /// <summary>Returns an empty source for empty files.</summary>
    /// <returns>No rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<object?[]> Empty() => Array.Empty<object?[]>().ToAsyncEnumerable();
}
