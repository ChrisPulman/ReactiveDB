// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Rows whose column types were inferred from a bounded sample, for destinations that need a schema.</summary>
/// <param name="Names">Ordered column names.</param>
/// <param name="Types">Inferred nullable CLR type of each column.</param>
/// <param name="Rows">The complete stream, converted to those types.</param>
internal sealed record RowShape(string[] Names, Type[] Types, IAsyncEnumerable<object?[]> Rows) : IAsyncDisposable
{
    /// <summary>Rows inspected before types are fixed.</summary>
    internal const int SampleRows = 1024;

    /// <summary>Largest unscaled magnitude that a decimal can hold.</summary>
    private static readonly BigInteger MaximumDecimal = new(decimal.MaxValue);

    /// <summary>
    /// Gets a function that finds the number of a row in its file from its position in <see cref="Rows"/>, for rows that follow left out ones.
    /// It knows the last thousand rows that were read.
    /// </summary>
    internal Func<long, long> NumberOf { get; init; } = static position => position;

    /// <summary>Gets the opened source of a sampled stream, or null when the stream opens its source on its own.</summary>
    private IAsyncDisposable? Source { get; init; }

    /// <summary>Closes the source, also when no row was read after the sample. Files can only be replaced or deleted afterwards on Windows.</summary>
    /// <returns>Completion of closing.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => Source?.DisposeAsync() ?? ValueTask.CompletedTask;

    /// <summary>Samples a stream, fixes its schema and keeps the remainder lazy.</summary>
    /// <param name="source">Single-use source.</param>
    /// <param name="cancellationToken">Stops sampling and the returned stream.</param>
    /// <returns>The typed stream. Dispose it to close the source.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<RowShape> InferAsync(ResultSet source, CancellationToken cancellationToken) => InferAsync(source, false, cancellationToken);

    /// <summary>Samples a stream, fixes its schema and keeps the remainder lazy.</summary>
    /// <param name="source">Single-use source.</param>
    /// <param name="keepValues">Whether values stay as they are, because the destination converts them to types that were chosen by the user.</param>
    /// <param name="cancellationToken">Stops sampling and the returned stream.</param>
    /// <returns>The stream with its inferred types. Dispose it to close the source.</returns>
    internal static async Task<RowShape> InferAsync(ResultSet source, bool keepValues, CancellationToken cancellationToken)
    {
        var cursor = source.Rows.GetAsyncEnumerator(cancellationToken);
        var sample = new List<object?[]>();
        try
        {
            while (sample.Count < SampleRows && await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                sample.Add(cursor.Current);
            }
        }
        catch
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        var names = source.Columns.Current;
        var types = new Type[names.Length];
        for (var column = 0; column < types.Length; column++)
        {
            types[column] = Infer(sample, column);
        }

        return new(names, types, ReadAsync(sample, cursor, names, keepValues ? null : types, cancellationToken)) { Source = cursor };
    }

    /// <summary>Converts file format scalars to ordinary CLR values.</summary>
    /// <param name="value">Decoded value.</param>
    /// <returns>A value every destination understands, or the original value.</returns>
    internal static object? Normalize(object? value) => value switch
    {
        Blob blob => blob.Bytes.ToArray(),
        AvroDecimal number => Scale(number.UnscaledValue, number.Scale) is { } scaled ? scaled : value,
        OrcDecimal number => Scale(number.UnscaledValue, number.Scale) is { } scaled ? scaled : value,
        AvroUnion union => Normalize(union.Value),
        OrcUnion union => Normalize(union.Value),
        _ => value,
    };

    /// <summary>Selects and orders columns by name.</summary>
    /// <param name="names">Column names.</param>
    /// <returns>The stream with only these columns.</returns>
    /// <exception cref="ArgumentException">A column does not exist.</exception>
    internal RowShape Select(IReadOnlyList<string> names)
    {
        var ordinals = new int[names.Count];
        var types = new Type[names.Count];
        for (var index = 0; index < ordinals.Length; index++)
        {
            var ordinal = Array.FindIndex(Names, name => name.Equals(names[index], StringComparison.OrdinalIgnoreCase));
            ordinals[index] = ordinal < 0 ? throw new ArgumentException($"The source has no column '{names[index]}'.", nameof(names)) : ordinal;
            types[index] = Types[ordinal];
        }

        var rows = Rows.Select(row => Array.ConvertAll(ordinals, ordinal => ordinal < row.Length ? row[ordinal] : null));
        return new([.. names], types, rows) { Source = Source };
    }

    /// <summary>Replays the sample, then streams the remaining rows.</summary>
    /// <param name="sample">Buffered rows.</param>
    /// <param name="cursor">Open source cursor.</param>
    /// <param name="names">Column names used in errors.</param>
    /// <param name="types">Destination types, or null to keep the values.</param>
    /// <param name="cancellationToken">Stops enumeration.</param>
    /// <returns>Converted rows.</returns>
    private static async IAsyncEnumerable<object?[]> ReadAsync(
        List<object?[]> sample,
        IAsyncEnumerator<object?[]> cursor,
        string[] names,
        Type[]? types,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var owned = cursor.ConfigureAwait(false);
        long number = 0;
        foreach (var row in sample)
        {
            cancellationToken.ThrowIfCancellationRequested();
            number++;
            yield return Convert(row, names, types, number);
        }

        sample.Clear();
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            number++;
            yield return Convert(cursor.Current, names, types, number);
        }
    }

    /// <summary>Finds the narrowest type accepting every sampled value.</summary>
    /// <param name="sample">Sampled rows.</param>
    /// <param name="column">Column ordinal.</param>
    /// <returns>The common type, falling back to text.</returns>
    private static Type Infer(List<object?[]> sample, int column)
    {
        Type? result = null;
        foreach (var row in sample)
        {
            if (column >= row.Length || row[column] is null)
            {
                continue;
            }

            var type = Storage(Normalize(row[column])!);
            result = result is null || result == type ? type : Widen(result, type);
            if (result == typeof(string))
            {
                break;
            }
        }

        return result ?? typeof(string);
    }

    /// <summary>Selects the storage type of a value.</summary>
    /// <param name="value">Nonnull normalized value.</param>
    /// <returns>A portable scalar type.</returns>
    private static Type Storage(object value) => value switch
    {
        bool => typeof(bool),
        sbyte or byte or short or ushort or int => typeof(int),
        uint or long => typeof(long),
        Half or float or double => typeof(double),
        decimal => typeof(decimal),
        byte[] => typeof(byte[]),
        DateOnly => typeof(DateOnly),
        TimeOnly => typeof(TimeOnly),
        DateTime => typeof(DateTime),
        DateTimeOffset => typeof(DateTimeOffset),
        Guid => typeof(Guid),
        _ => typeof(string),
    };

    /// <summary>Combines two different types.</summary>
    /// <param name="left">Current type.</param>
    /// <param name="right">Observed type.</param>
    /// <returns>A numeric type holding both, or text.</returns>
    private static Type Widen(Type left, Type right)
    {
        var leftRank = Rank(left);
        var rightRank = Rank(right);
        if (leftRank == 0 || rightRank == 0)
        {
            return typeof(string);
        }

        return leftRank > rightRank ? left : right;
    }

    /// <summary>Orders numeric types by the values they accept.</summary>
    /// <param name="type">Candidate type.</param>
    /// <returns>A positive rank, or zero for other types.</returns>
    private static int Rank(Type type)
    {
        Type[] order = [typeof(int), typeof(long), typeof(decimal), typeof(double)];
        return Array.IndexOf(order, type) + 1;
    }

    /// <summary>Converts one row to the fixed schema.</summary>
    /// <param name="row">Source values.</param>
    /// <param name="names">Column names.</param>
    /// <param name="types">Destination types, or null to keep the values.</param>
    /// <param name="number">One-based row number.</param>
    /// <returns>Typed values.</returns>
    /// <exception cref="FormatException">A value does not fit the inferred type, or a column appeared after sampling.</exception>
    private static object?[] Convert(object?[] row, string[] names, Type[]? types, long number)
    {
        if (row.Length > names.Length)
        {
            throw new FormatException($"Row {number:N0} introduces a column that was absent from the first {SampleRows:N0} rows.");
        }

        if (types is null)
        {
            return Array.ConvertAll(row, Normalize);
        }

        var result = new object?[types.Length];
        for (var column = 0; column < row.Length; column++)
        {
            try
            {
                result[column] = Convert(Normalize(row[column]), types[column]);
            }
            catch (Exception error) when (error is InvalidCastException or FormatException or OverflowException)
            {
                throw new FormatException(
                    $"Row {number:N0}, column '{names[column]}': '{CellText.Preview(row[column])}' does not fit {types[column].Name}, inferred from the first {SampleRows:N0} rows.",
                    error);
            }
        }

        return result;
    }

    /// <summary>Converts one value to its column type.</summary>
    /// <param name="value">Normalized value.</param>
    /// <param name="type">Destination type.</param>
    /// <returns>The typed value.</returns>
    /// <exception cref="InvalidCastException">The types are incompatible.</exception>
    private static object? Convert(object? value, Type type)
    {
        if (value is null || value.GetType() == type)
        {
            return value;
        }

        if (type == typeof(string))
        {
            return CellText.Format(value);
        }

        if (Rank(type) == 0 || value is not IConvertible number || Rank(Storage(value)) == 0)
        {
            throw new InvalidCastException();
        }

        return number.ToType(type, CultureInfo.InvariantCulture);
    }

    /// <summary>Applies a decimal scale when the result fits exactly.</summary>
    /// <param name="value">Unscaled integer.</param>
    /// <param name="scale">Digits after the point.</param>
    /// <returns>The boxed decimal, or null when it is out of range.</returns>
    private static decimal? Scale(BigInteger value, int scale)
    {
        const int maximumScale = 28;
        if (scale is < 0 or > maximumScale || BigInteger.Abs(value) > MaximumDecimal)
        {
            return null;
        }

        var bits = decimal.GetBits((decimal)BigInteger.Abs(value));
        return new decimal(bits[0], bits[1], bits[2], value.Sign < 0, (byte)scale);
    }
}
