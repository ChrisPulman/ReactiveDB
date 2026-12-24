// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Binds schema calls to trusted snapshot functions once per cursor.</summary>
/// <param name="Functions">Immutable application registrations.</param>
/// <param name="Token">Read cancellation.</param>
[System.Diagnostics.DebuggerDisplay("SQLite function scope")]
internal readonly record struct SqliteFunctionScope(ImmutableDictionary<(string Name, int Count), ApplicationScalarCallback>? Functions, CancellationToken Token)
{
    /// <summary>Expression budget including the call node itself.</summary>
    internal const int MaximumNodes = 64;

    /// <summary>Common small signatures use four reference slots.</summary>
    private const int ShortCapacity = 4;

    /// <summary>Isolates arguments across nested calls and concurrent readers.</summary>
    /// <param name="callback">Application implementation.</param>
    /// <param name="readers">Argument expressions.</param>
    /// <param name="row">Input record.</param>
    /// <param name="values">Invocation-local storage for the bound signature.</param>
    /// <param name="cancellation">Reader cancellation.</param>
    /// <returns>Detached SQLite value.</returns>
    /// <exception cref="InvalidOperationException">A callback returned an unsupported storage type.</exception>
    internal static object? Invoke(
        ApplicationScalarCallback callback,
        Func<SqliteLogicalRow, object?>[] readers,
        SqliteLogicalRow row,
        Span<object?> values,
        CancellationToken cancellation)
    {
        for (var i = 0; i < readers.Length; i++)
        {
            var value = readers[i](row);
            values[i] = value is byte[] bytes ? bytes.Clone() : value;
        }

        cancellation.ThrowIfCancellationRequested();
        var result = callback(values, cancellation);
        cancellation.ThrowIfCancellationRequested();
        return result switch
        {
            double real when double.IsNaN(real) => null,
            null or long or double or string => result,
            byte[] blob => blob.Clone(),
            _ => throw new InvalidOperationException("Unsupported SQLite function result type."),
        };
    }

    /// <summary>Resolves a fixed signature, variable signature or built-in function.</summary>
    /// <param name="name">Declared name.</param>
    /// <param name="arguments">Bound argument readers.</param>
    /// <returns>Row evaluator.</returns>
    internal Func<SqliteLogicalRow, object?> Bind(string name, Func<SqliteLogicalRow, object?>[] arguments)
    {
        if (Functions is { IsEmpty: false })
        {
            var key = SqliteGeneratedFunctions.AsciiCase(name, true);
            if (Functions.TryGetValue((key, arguments.Length), out var callback) || Functions.TryGetValue((key, -1), out callback))
            {
                var cancellation = Token;
                return arguments.Length <= ShortCapacity
                    ? row =>
                    {
                        ShortArguments values = default;
                        return Invoke(callback, arguments, row, values[..arguments.Length], cancellation);
                    }
                    : row =>
                    {
                        Arguments values = default;
                        return Invoke(callback, arguments, row, values[..arguments.Length], cancellation);
                    };
            }
        }

        return SqliteGeneratedFunctions.Bind(name, arguments);
    }

    /// <summary>Invocation-local storage for short signatures.</summary>
    [InlineArray(ShortCapacity)]
    private struct ShortArguments
    {
        /// <summary>First argument slot.</summary>
        private object? _first;
    }

    /// <summary>Invocation-local storage bounded by the expression parser.</summary>
    [InlineArray(MaximumNodes)]
    private struct Arguments
    {
        /// <summary>First argument slot.</summary>
        private object? _first;
    }
}
