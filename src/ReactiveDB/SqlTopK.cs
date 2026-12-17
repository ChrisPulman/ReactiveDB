// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Applies SQL key semantics and argument validation to frequency estimates.</summary>
internal sealed class SqlTopK : IEqualityComparer<TopK<object>.Key>
{
    /// <summary>SQL function name.</summary>
    internal const string Name = "APPROX_TOP_K";

    /// <summary>Exclusive upper bound for requested result counts.</summary>
    internal const int Limit = 1_000_000;

    /// <summary>Shared SQL key comparer.</summary>
    private static readonly SqlTopK Comparer = new();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Equals(TopK<object>.Key x, TopK<object>.Key y) => SqlJoinKeys.Equal(x.Value, y.Value);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int GetHashCode(TopK<object>.Key obj) => SqlJoinKeys.Hash(obj.Value);

    /// <summary>Creates an empty monitor for a group or list.</summary>
    /// <param name="size">Requested result count.</param>
    /// <returns>Monitor with SQL key equality.</returns>
    /// <exception cref="FormatException">Invalid result count.</exception>
    internal static TopK<object> Create(object? size)
    {
        if (!SqlComparison.IsNumber(size) || SqlWideMath.ToDouble(size) is not (>= 1 and < Limit))
        {
            throw new FormatException("Expected a positive top-k limit below one million.");
        }

        var number = SqlWideMath.ToDecimal(size);
        return decimal.IsInteger(number) ? new((int)number, Comparer) : throw new FormatException("Expected an integer top-k limit.");
    }

    /// <summary>Evaluates a named or direct list aggregate.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="args">Argument expressions.</param>
    /// <param name="row">Current row.</param>
    /// <param name="arity">Expected argument count.</param>
    /// <returns>Ranked list or null.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static object? Reduce<T>(List<Func<T, object?>> args, T row, int arity)
    {
        if (args.Count != arity)
        {
            throw new FormatException("Expected one top-k limit.");
        }

        var monitor = Create(args[^1](row));
        if (args[0](row) is not { } value)
        {
            return null;
        }

        var cells = SqlList.List(value);
        for (var index = 0; index < cells.Count; index++)
        {
            if (cells[index] is { } cell)
            {
                monitor.Add(cell);
            }
        }

        return monitor.Result();
    }
}
