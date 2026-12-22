// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Creates statically rooted application scalar functions.</summary>
public sealed partial class ApplicationScalarFunction
{
    /// <summary>Creates a volatile function with no SQL arguments.</summary>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">Application SQL function name.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <returns>An immutable registration.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentException">The name or type is unsupported.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ApplicationScalarFunction Create<TResult>(string name, Func<TResult> implementation) =>
        Create(name, implementation, ScalarVolatility.Volatile);

    /// <summary>Creates a function with no SQL arguments.</summary>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">Application SQL function name.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <param name="volatility">How often the function may change.</param>
    /// <returns>An immutable registration.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentException">The name, type or volatility is unsupported.</exception>
    public static ApplicationScalarFunction Create<TResult>(string name, Func<TResult> implementation, ScalarVolatility volatility)
    {
        ArgumentNullException.ThrowIfNull(implementation);
        return Create(name, [], typeof(TResult), (_, _) => implementation(), ScalarNullHandling.Strict, volatility);
    }

    /// <summary>Creates a volatile, strictly null-propagating binary function.</summary>
    /// <typeparam name="TFirst">Exact non-null first argument CLR type.</typeparam>
    /// <typeparam name="TSecond">Exact non-null second argument CLR type.</typeparam>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">Application SQL function name.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <returns>An immutable registration.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentException">The name or type is unsupported.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ApplicationScalarFunction Create<TFirst, TSecond, TResult>(string name, Func<TFirst, TSecond, TResult> implementation) =>
        Create(name, implementation, ScalarVolatility.Volatile);

    /// <summary>Creates a strictly null-propagating binary function.</summary>
    /// <typeparam name="TFirst">Exact non-null first argument CLR type.</typeparam>
    /// <typeparam name="TSecond">Exact non-null second argument CLR type.</typeparam>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">Application SQL function name.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <param name="volatility">How often the function may change.</param>
    /// <returns>An immutable registration.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentException">The name, type or volatility is unsupported.</exception>
    public static ApplicationScalarFunction Create<TFirst, TSecond, TResult>(string name, Func<TFirst, TSecond, TResult> implementation, ScalarVolatility volatility)
    {
        ArgumentNullException.ThrowIfNull(implementation);
        return Create(name, [typeof(TFirst), typeof(TSecond)], typeof(TResult), (values, _) => implementation((TFirst)values[0]!, (TSecond)values[1]!), ScalarNullHandling.Strict, volatility);
    }

    /// <summary>Creates a volatile, strictly null-propagating ternary function.</summary>
    /// <typeparam name="TFirst">Exact non-null first argument CLR type.</typeparam>
    /// <typeparam name="TSecond">Exact non-null second argument CLR type.</typeparam>
    /// <typeparam name="TThird">Exact non-null third argument CLR type.</typeparam>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">Application SQL function name.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <returns>An immutable registration.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentException">The name or type is unsupported.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ApplicationScalarFunction Create<TFirst, TSecond, TThird, TResult>(string name, Func<TFirst, TSecond, TThird, TResult> implementation) =>
        Create(name, implementation, ScalarVolatility.Volatile);

    /// <summary>Creates a strictly null-propagating ternary function.</summary>
    /// <typeparam name="TFirst">Exact non-null first argument CLR type.</typeparam>
    /// <typeparam name="TSecond">Exact non-null second argument CLR type.</typeparam>
    /// <typeparam name="TThird">Exact non-null third argument CLR type.</typeparam>
    /// <typeparam name="TResult">Exact non-null SQL result CLR type.</typeparam>
    /// <param name="name">Application SQL function name.</param>
    /// <param name="implementation">Trusted synchronous callback.</param>
    /// <param name="volatility">How often the function may change.</param>
    /// <returns>An immutable registration.</returns>
    /// <exception cref="ArgumentNullException">The callback is null.</exception>
    /// <exception cref="ArgumentException">The name, type or volatility is unsupported.</exception>
    public static ApplicationScalarFunction Create<TFirst, TSecond, TThird, TResult>(
        string name,
        Func<TFirst, TSecond, TThird, TResult> implementation,
        ScalarVolatility volatility)
    {
        ArgumentNullException.ThrowIfNull(implementation);
        return Create(
            name,
            [typeof(TFirst), typeof(TSecond), typeof(TThird)],
            typeof(TResult),
            (values, _) => implementation((TFirst)values[0]!, (TSecond)values[1]!, (TThird)values[2]!),
            ScalarNullHandling.Strict,
            volatility);
    }
}
