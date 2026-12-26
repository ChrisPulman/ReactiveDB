// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>One output computed from a sorted partition.</summary>
/// <typeparam name="T">Input row.</typeparam>
/// <param name="Name">Output name.</param>
/// <param name="Evaluate">Bound evaluator.</param>
internal readonly record struct SqlWindowCall<T>(string Name, Func<SqlWindowCall<T>.Frame, object?> Evaluate)
{
    /// <summary>Gets the exact known result declaration, or null for inferred output.</summary>
    internal string? Declaration { get; init; }

    /// <summary>Resolves arguments and validates function arity.</summary>
    /// <param name="name">Output alias.</param>
    /// <param name="function">Function identifier.</param>
    /// <param name="arguments">Argument text.</param>
    /// <param name="columns">Source accessors.</param>
    /// <param name="outer">Enclosing lexical scope.</param>
    /// <returns>Bound projection.</returns>
    /// <exception cref="FormatException">Invalid call.</exception>
    internal static SqlWindowCall<T> Bind(string name, string function, string arguments, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        var args = arguments.Length == 0 ? [] : SqlGrammar.Split(arguments);
        var kind = SqlWindowOperations.Find(function);
        if (args.Length == 0)
        {
            return new(name, kind switch
            {
                SqlWindowOperation.RowNumber => static f => (long)(f.Position - f.Start + 1),
                SqlWindowOperation.Rank => static f => (long)(f.First - f.Start + 1),
                SqlWindowOperation.DenseRank => static f => f.Dense,
                SqlWindowOperation.PercentRank => static f => f.End - f.Start == 1 ? 0D : (double)(f.First - f.Start) / (f.End - f.Start - 1),
                SqlWindowOperation.CumulativeDistribution => static f => (double)(f.After - f.Start) / (f.End - f.Start),
                _ => throw new FormatException("Expected a ranking function without arguments."),
            }) { Declaration = kind is SqlWindowOperation.PercentRank or SqlWindowOperation.CumulativeDistribution ? "DOUBLE" : "BIGINT" };
        }

        if (kind == SqlWindowOperation.Tile && args.Length == 1)
        {
            var buckets = SqlWindowOrdinal.Bind(args[0], columns, outer);
            return new(name, f => f.Tile(buckets(f.At(f.Position)))) { Declaration = "BIGINT" };
        }

        return BindValue(name, kind, args, columns, outer);
    }

    /// <summary>Retains a result declaration only when its optional default agrees.</summary>
    /// <param name="declaration">Value reader declaration.</param>
    /// <param name="fallback">Optional default reader.</param>
    /// <returns>The safe declaration, or null for inference.</returns>
    internal static string? CompatibleDeclaration(string? declaration, Func<T, object?>? fallback) =>
        fallback is null || string.Equals(declaration, SqlCastReader<T>.TypeOf(fallback.Target), StringComparison.OrdinalIgnoreCase) ? declaration : null;

    /// <summary>Resolves value and offset expressions.</summary>
    /// <param name="name">Alias.</param>
    /// <param name="kind">Normalized identifier.</param>
    /// <param name="args">Arguments.</param>
    /// <param name="columns">Source accessors.</param>
    /// <param name="outer">Enclosing lexical scope.</param>
    /// <returns>Bound value function.</returns>
    /// <exception cref="FormatException">Invalid value function.</exception>
    private static SqlWindowCall<T> BindValue(string name, SqlWindowOperation kind, string[] args, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        const int maxArguments = 3;
        var read = new SqlExpression<T>(args[0], columns) { Outer = outer }.Bind();
        var declaration = SqlCastReader<T>.TypeOf(read.Target);
        if (kind is SqlWindowOperation.Lag or SqlWindowOperation.Lead && args.Length <= maxArguments)
        {
            var offset = args.Length == 1 ? null : new SqlExpression<T>(args[1], columns) { Outer = outer }.Bind();
            var direction = kind == SqlWindowOperation.Lag ? -1 : 1;
            var fallback = args.Length == maxArguments ? new SqlExpression<T>(args[^1], columns) { Outer = outer }.Bind() : null;
            return new(name, f =>
            {
                var distance = offset is null ? 1 : SqlWindowOffset.Read(offset(f.At(f.Position)));
                var target = (long)f.Position + ((long)direction * distance);
                return target >= f.Start && target < f.End ? read(f.At((int)target)) : fallback?.Invoke(f.At(f.Position));
            }) { Declaration = CompatibleDeclaration(declaration, fallback) };
        }

        if (kind == SqlWindowOperation.NthValue && args.Length == 2)
        {
            var ordinal = SqlWindowOrdinal.Bind(args[1], columns, outer);
            return new(name, f =>
            {
                var position = ordinal(f.At(f.Position));
                return position <= f.Length ? read(f.At(f.Gap.Map(f.Lower + (position - 1)))) : null;
            }) { Declaration = declaration };
        }

        return new(name, (kind, args.Length) switch
        {
            (SqlWindowOperation.FirstValue, 1) => f => f.Length == 0 ? null : read(f.At(f.Gap.Map(f.Lower))),
            (SqlWindowOperation.LastValue, 1) => f => f.Length == 0 ? null : read(f.At(f.Gap.Map(f.Lower + f.Length - 1))),
            _ => throw new FormatException("Invalid window function or argument count."),
        }) { Declaration = declaration };
    }

    /// <summary>Position, partition bounds and peer bounds with exclusive ends.</summary>
    /// <param name="Rows">Filtered source.</param>
    /// <param name="Indices">Sorted row indices.</param>
    /// <param name="Start">Partition start.</param>
    /// <param name="End">Partition end.</param>
    /// <param name="First">Peer start.</param>
    /// <param name="After">Peer end.</param>
    /// <param name="Position">Current position.</param>
    /// <param name="Dense">One-based peer number.</param>
    /// <param name="Lower">Frame start.</param>
    /// <param name="Upper">Exclusive frame end.</param>
    /// <param name="Gap">Excluded rows.</param>
    internal readonly record struct Frame(List<T> Rows, int[] Indices, int Start, int End, int First, int After, int Position, long Dense, int Lower, int Upper, SqlFrameGap Gap)
    {
        /// <summary>Gets the number of remaining positions.</summary>
        internal int Length => Upper - Lower - Gap.Count;

        /// <summary>Distributes ordered positions among buckets of nearly equal size.</summary>
        /// <param name="count">Bucket count.</param>
        /// <param name="length">Number of rows in scope.</param>
        /// <param name="index">Zero-based position in scope.</param>
        /// <returns>One-based bucket number.</returns>
        internal static long Tile(int count, int length, int index)
        {
            var size = length / count;
            return index < (length % count) * (size + 1L) ? 1 + (index / (size + 1L)) : 1 + ((index - (length % count)) / size);
        }

        /// <summary>Reads a source row by sorted index.</summary>
        /// <param name="index">Sorted position.</param>
        /// <returns>Original row.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal T At(int index) => Rows[Indices[index]];

        /// <summary>Distributes the remainder among the first buckets.</summary>
        /// <param name="count">Requested bucket count.</param>
        /// <returns>Bucket number.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal long Tile(int count) => Tile(count, End - Start, Position - Start);
    }
}
