// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Evaluates bounded slices and integer sequences.</summary>
internal static class SqlListSlices
{
    /// <summary>Inclusive sequence function.</summary>
    private const string GenerateSeries = "GENERATE_SERIES";

    /// <summary>Three argument count.</summary>
    private const int Three = 3;

    /// <summary>Two argument count.</summary>
    private const int Two = 2;

    /// <summary>Primitive numeric declarations accepted by integral series conversion.</summary>
    private static readonly FrozenSet<string> NumericTypes = new[]
    {
        "TINYINT", "SMALLINT", "INTEGER", "BIGINT", "HUGEINT", "UTINYINT", "USMALLINT",
        "UINTEGER", "UBIGINT", "UHUGEINT", "FLOAT", "DOUBLE",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Recognizes functions.</summary>
    /// <param name="name">Function.</param>
    /// <returns>Support.</returns>
    internal static bool Supports(string name) => name is "LIST_SLICE" or "ARRAY_SLICE" or "RANGE" or GenerateSeries;

    /// <summary>Binds a slice or sequence.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        var slice = IsSlice(name);
        const int four = 4;
        if (args.Count < (slice ? Three : 1) || args.Count > (slice ? four : Three))
        {
            throw new FormatException($"Invalid arguments for {name}.");
        }

        Func<T, object?> read = row =>
        {
            var values = new object?[args.Count];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = args[i](row);
            }

            return Evaluate(name, values);
        };
        return SqlDeclaredReader<T>.Bind(read, Declaration(slice, args));
    }

    /// <summary>Determines collection metadata without evaluating argument readers.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="slice">Whether this is a slice.</param>
    /// <param name="args">Bound argument readers.</param>
    /// <returns>A variable list declaration, or null for dynamic inputs.</returns>
    private static string? Declaration<T>(bool slice, List<Func<T, object?>> args)
    {
        if (slice)
        {
            return SqlCollectionDeclaration.List(args[0]);
        }

        if (args.Count == Three && SqlTypeInspection.Declaration(args[Two]) == "INTERVAL")
        {
            return TemporalDeclaration(SqlTypeInspection.Declaration(args[0]), SqlTypeInspection.Declaration(args[1]));
        }

        foreach (var argument in args)
        {
            if (SqlTypeInspection.Declaration(argument) is not { } type || !NumericTypes.Contains(type))
            {
                return null;
            }
        }

        return "BIGINT[]";
    }

    /// <summary>Retains compatible calendar endpoint declarations after date promotion.</summary>
    /// <param name="first">Start declaration.</param>
    /// <param name="last">Stop declaration.</param>
    /// <returns>Timestamp list metadata, or null for unknown or incompatible endpoints.</returns>
    private static string? TemporalDeclaration(string? first, string? last)
    {
        if (first is "DATE" or "TIMESTAMP" && last is "DATE" or "TIMESTAMP")
        {
            return "TIMESTAMP[]";
        }

        return first is "TIMESTAMPTZ" or "TIMESTAMP WITH TIME ZONE" && last is "TIMESTAMPTZ" or "TIMESTAMP WITH TIME ZONE"
            ? "TIMESTAMP WITH TIME ZONE[]"
            : null;
    }

    /// <summary>Recognizes slicing names.</summary>
    /// <param name="name">Function.</param>
    /// <returns>Slice flag.</returns>
    private static bool IsSlice(string name) => name is "LIST_SLICE" or "ARRAY_SLICE";

    /// <summary>Evaluates validated arguments.</summary>
    /// <param name="name">Function.</param>
    /// <param name="args">Values.</param>
    /// <returns>Read-only result.</returns>
    /// <exception cref="FormatException">Zero step.</exception>
    private static ReadOnlyCollection<object?>? Evaluate(string name, object?[] args)
    {
        if (Array.IndexOf(args, null) >= 0)
        {
            return null;
        }

        var slice = IsSlice(name);
        if (IsTemporal(slice, args[0]))
        {
            return SqlTemporalSeries.Materialize(args, name == GenerateSeries);
        }

        var stepIndex = slice ? Three : Two;
        var step = args.Length > stepIndex ? Convert.ToInt64(args[stepIndex], CultureInfo.InvariantCulture) : 1L;
        if (step == 0)
        {
            throw new FormatException("Step must not be zero.");
        }

        if (slice)
        {
            return Slice(args, step);
        }

        var first = args.Length == 1 ? 0L : Convert.ToInt64(args[0], CultureInfo.InvariantCulture);
        var last = Convert.ToInt64(args[args.Length == 1 ? 0 : 1], CultureInfo.InvariantCulture);
        return Materialize(first, last, step, name == GenerateSeries, null);
    }

    /// <summary>Identifies scalar temporal sequences.</summary>
    /// <param name="slice">Slice flag.</param>
    /// <param name="value">First endpoint.</param>
    /// <returns>Whether temporal binding applies.</returns>
    private static bool IsTemporal(bool slice, object? value) => !slice && value is DateOnly or DateTime or DateTimeOffset or SqlExtendedTemporal;

    /// <summary>Normalizes slice bounds.</summary>
    /// <param name="args">Values.</param>
    /// <param name="step">Stride.</param>
    /// <returns>Copy.</returns>
    private static ReadOnlyCollection<object?> Slice(object?[] args, long step)
    {
        var list = SqlList.List(args[0]!);
        if (list.Count == 0)
        {
            return Array.AsReadOnly(Array.Empty<object?>());
        }

        var start = Index(args[1]!, list.Count);
        var end = Index(args[Two]!, list.Count);
        start = Math.Clamp(start, step > 0 ? 1 : 0, list.Count + (step > 0 ? 1L : 0L));
        end = Math.Clamp(end, step > 0 ? 0 : 1, list.Count);
        return Materialize(start, end, step, true, list);
    }

    /// <summary>Copies values until the endpoint or integer boundary.</summary>
    /// <param name="start">First.</param>
    /// <param name="end">Last.</param>
    /// <param name="step">Stride.</param>
    /// <param name="inclusive">Include endpoint.</param>
    /// <param name="list">Optional source.</param>
    /// <returns>Result.</returns>
    private static ReadOnlyCollection<object?> Materialize(long start, long end, long step, bool inclusive, IList? list)
    {
        var result = new List<object?>(Length(start, end, step, inclusive));
        for (var value = (Int128)start; Within(value, end, step, inclusive); value += step)
        {
            result.Add(list is null ? (long)value : list[(int)value - 1]);
        }

        return result.AsReadOnly();
    }

    /// <summary>Checks the materialized result size before allocation.</summary>
    /// <param name="start">First.</param>
    /// <param name="end">Endpoint.</param>
    /// <param name="step">Stride.</param>
    /// <param name="inclusive">Include endpoint.</param>
    /// <returns>Capacity.</returns>
    /// <exception cref="FormatException">Result exceeds array limits.</exception>
    private static int Length(long start, long end, long step, bool inclusive)
    {
        var distance = step > 0 ? (Int128)end - start : (Int128)start - end;
        if (distance < 0 || (!inclusive && distance == 0))
        {
            return 0;
        }

        var stride = Int128.Abs(step);
        var count = inclusive ? (distance / stride) + 1 : ((distance - 1) / stride) + 1;
        if (count > Array.MaxLength)
        {
            throw new FormatException("Sequence is too large to materialize.");
        }

        return (int)count;
    }

    /// <summary>Checks sequence bounds.</summary>
    /// <param name="value">Candidate.</param>
    /// <param name="end">Endpoint.</param>
    /// <param name="step">Stride.</param>
    /// <param name="inclusive">Include endpoint.</param>
    /// <returns>Whether to continue.</returns>
    private static bool Within(Int128 value, long end, long step, bool inclusive)
    {
        if (value > long.MaxValue || value < long.MinValue)
        {
            return false;
        }

        if (inclusive && value == end)
        {
            return true;
        }

        return step > 0 ? value < end : value > end;
    }

    /// <summary>Resolves a negative index.</summary>
    /// <param name="value">Index.</param>
    /// <param name="count">Length.</param>
    /// <returns>One-based index.</returns>
    private static long Index(object value, int count)
    {
        var index = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        return index < 0 ? count + index + 1 : index;
    }
}
